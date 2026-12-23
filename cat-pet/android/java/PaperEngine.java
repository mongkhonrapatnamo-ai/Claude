package app.mewander.cat;

import android.service.wallpaper.WallpaperService;

/**
 * What draws a live wallpaper is, for Android, an inner class of its service. The build cannot write such a class for C# code (it leaves it
 * out of the package, and the wallpaper stops with ClassNotFoundException), but it can write one that extends this.
 */
public abstract class PaperEngine extends WallpaperService.Engine {
    public PaperEngine(WallpaperService service) {
        service.super();
    }
}
