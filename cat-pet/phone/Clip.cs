using System.Runtime.Versioning;
using Android.Content;
using Android.Graphics;
using Android.Hardware;
using Android.Media;
using Android.Opengl;
using Android.OS;
using Android.Views;
using CatPet.Engine;
using Java.Nio;
using Paint = Android.Graphics.Paint;
using Surface = Android.Views.Surface;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// Plays a clip over and over, without sound, into pictures that can be drawn on the canvas of a wallpaper: the phone's own video decoder
/// writes them, the graphics chip cuts out the part that is to be seen, and nothing is copied on the way. All of it runs on a thread of its own.
/// </summary>
[SupportedOSPlatform("android29.0")]
sealed class Clip : IDisposable
{
    /// <summary>So many of the last pictures stay valid while the graphics chip may still be drawing them.</summary>
    const int Keep = 3;
    readonly HandlerThread _thread = new("clip", -2);
    readonly Handler _do;
    readonly Context _ctx;
    readonly Uri _from;
    readonly Shot _shot;
    readonly int _width, _height;
    readonly Queue<(Image Image, HardwareBuffer Buffer, Bitmap Pic)> _kept = new();
    readonly float[] _turned = new float[16];
    readonly int[] _name = new int[1];
    MediaPlayer? _player;
    SurfaceTexture? _texture;
    Surface? _surface;
    ImageReader? _reader;
    EGLDisplay? _display;
    EGLContext? _context;
    EGLSurface? _window;
    int _program, _outWidth, _outHeight;
    long _drawn;
    bool _wanted, _ready, _closed;
    volatile bool _fresh, _failed;
    Bitmap? _frame;

    /// <summary>There is a new picture. Raised on the clip's own thread.</summary>
    public event Action? Arrived;
    /// <summary>It cannot be played on this phone.</summary>
    public bool Failed => _failed;
    /// <summary>There is something to be drawn.</summary>
    public bool Ready { get { lock (_kept) return _frame is not null; } }

    /// <param name="width">The size on the screen (pixels).</param>
    public Clip(Context c, Uri from, Shot shot, int width, int height)
    {
        (_ctx, _from, _shot, _width, _height) = (c, from, shot, width, height);
        _thread.Start();
        _do = new Handler(_thread.Looper!);
        _do.Post(() => Try(Open));
    }

    /// <summary>True once for each new picture.</summary>
    public bool Fresh() { if (!_fresh) return false; _fresh = false; return true; }

    public void Play(bool on)
    {
        if (_wanted == on) return;
        _wanted = on;
        _do.Post(() => Try(() => { if (_player is null || !_ready) return; if (on) _player.Start(); else if (_player.IsPlaying) _player.Pause(); }));
    }

    /// <summary>Only on a canvas of the graphics chip.</summary>
    public void Draw(Canvas c, RectF to, Paint p) { lock (_kept) if (_frame is { } f) c.DrawBitmap(f, null, to, p); }

    void Try(Action what)
    {
        if (_failed) return;
        try { what(); }
        catch (Exception e) when (e is Java.Lang.Throwable or System.IO.IOException or InvalidOperationException) { Fail(e.Message); }
    }

    void Fail(string? why) { Android.Util.Log.Warn("Mewander", "clip: " + why); _failed = true; Arrived?.Invoke(); }

    void Open()
    {
        if (_closed) return;
        var player = _player = new MediaPlayer();
        using (var file = Family.Open(_ctx, _from))
            if (file is not null) player.SetDataSource(file.FileDescriptor!); else player.SetDataSource(_ctx, _from);
        player.SetVolume(0, 0);
        player.Looping = true;
        player.Error += (_, e) => { e.Handled = true; Fail($"{e.What} {e.Extra}"); };
        player.Prepared += (_, _) => Try(() =>
        {
            if (_closed || player.VideoWidth < 1) { if (!_closed) Fail("no pictures"); return; }
            Glass(player.VideoWidth, player.VideoHeight);
            player.SetSurface(_surface);
            _ready = true;
            if (_wanted) player.Start();
        });
        player.PrepareAsync();
    }

    /// <summary>Sets the graphics chip up: the decoder writes into a texture, and the part that is to be seen is drawn from it.</summary>
    void Glass(int wide, int high)
    {
        var part = Album.Part(wide, high, _width, _height, _shot.X, _shot.Y, _shot.Zoom);
        // No larger than the part is in the clip: the screen enlarges it as well, for nothing.
        double k = Math.Min(1, part.Width / _width);
        (_outWidth, _outHeight) = (Math.Max(16, (int)Math.Round(_width * k)), Math.Max(16, (int)Math.Round(_height * k)));
        _reader = ImageReader.NewInstance(_outWidth, _outHeight, (ImageFormatType)Format.Rgba8888, Keep + 2, (long)(HardwareBuffer.UsageGpuSampledImage | HardwareBuffer.UsageGpuColorOutput));
        _reader.SetOnImageAvailableListener(new Pictured(this), _do);

        _display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
        if (!EGL14.EglInitialize(_display, null, 0, null, 0)) throw new InvalidOperationException("no display");
        var configs = new EGLConfig[1]; var found = new int[1];
        int[] want = [EGL14.EglRenderableType, EGL14.EglOpenglEs2Bit, EGL14.EglSurfaceType, EGL14.EglWindowBit, EGL14.EglRedSize, 8, EGL14.EglGreenSize, 8, EGL14.EglBlueSize, 8, EGL14.EglAlphaSize, 8, EGL14.EglNone];
        if (!EGL14.EglChooseConfig(_display, want, 0, configs, 0, 1, found, 0) || found[0] == 0) throw new InvalidOperationException("no configuration");
        _context = EGL14.EglCreateContext(_display, configs[0], EGL14.EglNoContext, [EGL14.EglContextClientVersion, 2, EGL14.EglNone], 0);
        _window = EGL14.EglCreateWindowSurface(_display, configs[0], _reader.Surface!, [EGL14.EglNone], 0);
        if (_context is null || _window is null || !EGL14.EglMakeCurrent(_display, _window, _window, _context)) throw new InvalidOperationException("no context");

        _program = GLES20.GlCreateProgram();
        void Add(int kind, string text)
        {
            int s = GLES20.GlCreateShader(kind);
            GLES20.GlShaderSource(s, text); GLES20.GlCompileShader(s); GLES20.GlAttachShader(_program, s); GLES20.GlDeleteShader(s);
        }
        // The part is given from the left upper corner (0..1), the texture is turned and cut as the clip says.
        Add(GLES20.GlVertexShader, """
            attribute vec2 a; varying vec2 v; uniform mat4 t; uniform vec4 part;
            void main() { gl_Position = vec4(a * 2.0 - 1.0, 0.0, 1.0); v = (t * vec4(part.x + a.x * part.z, 1.0 - part.y - (1.0 - a.y) * part.w, 0.0, 1.0)).xy; }
            """);
        Add(GLES20.GlFragmentShader, """
            #extension GL_OES_EGL_image_external : require
            precision mediump float; varying vec2 v; uniform samplerExternalOES s;
            void main() { gl_FragColor = vec4(texture2D(s, v).rgb, 1.0); }
            """);
        GLES20.GlBindAttribLocation(_program, 0, "a");
        GLES20.GlLinkProgram(_program);
        var linked = new int[1]; GLES20.GlGetProgramiv(_program, GLES20.GlLinkStatus, linked, 0);
        if (linked[0] == 0) throw new InvalidOperationException(GLES20.GlGetProgramInfoLog(_program));
        GLES20.GlUseProgram(_program);
        GLES20.GlUniform4f(GLES20.GlGetUniformLocation(_program, "part"), (float)(part.X / wide), (float)(part.Y / high), (float)(part.Width / wide), (float)(part.Height / high));
        GLES20.GlViewport(0, 0, _outWidth, _outHeight);
        var corners = ByteBuffer.AllocateDirect(32)!.Order(ByteOrder.NativeOrder()!)!.AsFloatBuffer()!;
        corners.Put([0f, 0f, 1f, 0f, 0f, 1f, 1f, 1f]); corners.Position(0);
        GLES20.GlEnableVertexAttribArray(0);
        GLES20.GlVertexAttribPointer(0, 2, GLES20.GlFloat, false, 0, corners);

        GLES20.GlGenTextures(1, _name, 0);
        GLES20.GlBindTexture(GLES11Ext.GlTextureExternalOes, _name[0]);
        foreach (var (what, how) in new[] { (GLES20.GlTextureMinFilter, GLES20.GlLinear), (GLES20.GlTextureMagFilter, GLES20.GlLinear), (GLES20.GlTextureWrapS, GLES20.GlClampToEdge), (GLES20.GlTextureWrapT, GLES20.GlClampToEdge) })
            GLES20.GlTexParameteri(GLES11Ext.GlTextureExternalOes, what, how);
        _texture = new SurfaceTexture(_name[0]);
        _texture.SetOnFrameAvailableListener(new Decoded(this), _do);
        _surface = new Surface(_texture);
    }

    sealed class Decoded(Clip of) : Java.Lang.Object, SurfaceTexture.IOnFrameAvailableListener { public void OnFrameAvailable(SurfaceTexture? s) => of.Try(of.Take); }
    sealed class Pictured(Clip of) : Java.Lang.Object, ImageReader.IOnImageAvailableListener { public void OnImageAvailable(ImageReader? r) => of.Try(of.Give); }

    /// <summary>The decoder has written a picture.</summary>
    void Take()
    {
        if (_closed || _texture is null) return;
        _texture.UpdateTexImage();
        // Clips of 60 pictures a second are shown with half of them, like everything else in a wallpaper.
        long now = SystemClock.UptimeMillis();
        if (now - _drawn < 25) return;
        _drawn = now;
        _texture.GetTransformMatrix(_turned);
        GLES20.GlUniformMatrix4fv(GLES20.GlGetUniformLocation(_program, "t"), 1, false, _turned, 0);
        GLES20.GlDrawArrays(GLES20.GlTriangleStrip, 0, 4);
        EGL14.EglSwapBuffers(_display, _window);
    }

    /// <summary>It is there in the size of the screen.</summary>
    void Give()
    {
        if (_closed || _reader?.AcquireLatestImage() is not { } image) return;
        if (image.HardwareBuffer is not { } buffer || Bitmap.WrapHardwareBuffer(buffer, ColorSpace.Get(ColorSpace.Named.Srgb!)) is not { } pic) { image.Close(); Fail("not a picture"); return; }
        lock (_kept)
        {
            _kept.Enqueue((image, buffer, pic));
            _frame = pic;
            while (_kept.Count > Keep) Free(_kept.Dequeue());
        }
        _fresh = true;
        Arrived?.Invoke();
    }

    static void Free((Image Image, HardwareBuffer Buffer, Bitmap Pic) one)
    {
        one.Pic.Recycle(); one.Pic.Dispose();
        one.Buffer.Close(); one.Buffer.Dispose();
        one.Image.Close(); one.Image.Dispose();
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true; Arrived = null;
        lock (_kept) _frame = null;
        _do.Post(() =>
        {
            try
            {
                _player?.Release(); _player?.Dispose();
                _surface?.Release(); _texture?.Release();
                lock (_kept) while (_kept.Count > 0) Free(_kept.Dequeue());
                if (_display is not null)
                {
                    EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
                    if (_window is not null) EGL14.EglDestroySurface(_display, _window);
                    if (_context is not null) EGL14.EglDestroyContext(_display, _context);
                    EGL14.EglReleaseThread();
                }
                _reader?.Close();
            }
            catch (Java.Lang.Throwable e) { Android.Util.Log.Warn("Mewander", "clip: " + e.Message); }
            _thread.QuitSafely();
        });
    }
}
