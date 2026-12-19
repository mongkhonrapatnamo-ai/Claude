namespace CatPet.Engine;

internal enum Eyes { Open, Closed, Half, Wide, Happy }

internal readonly record struct Leg(V2 J, V2 K, V2 P, bool Far, bool Back, bool Top);

internal readonly record struct Bone(V2 A, V2 B, double R);

/// <summary>One frame of the skeleton, in local units (y up, origin between the paws on the ground).</summary>
internal sealed class Pose
{
    public V2 Hip, Sh;
    public double Rb;
    public Leg[] Legs = [];
    public (V2 C, double R)? Haunch;
    public Bone[] Extra = [];
    public V2 Head;
    public double Tilt;
    public V2[] TailPts = [];
    public bool TailFront;
    public Eyes Eyes = Eyes.Open;
    public double Mouth;
    public bool Tongue;
    public double EarTw;
    public V2 Look = new(.4, 0);
}

/// <summary>Procedural poses: 2-bone IK legs and a wavy chain tail. <c>now</c> is the world clock in seconds.</summary>
internal static class Poses
{
    const double PI = Math.PI;

    static double PY(in Dims d) => d.PawY;

    static (V2 K, V2 P) Ik(V2 j, V2 p, double l1, double l2, double s)
    {
        double dx = p.X - j.X, dy = p.Y - j.Y;
        double d = M.Clamp(Math.Sqrt(dx * dx + dy * dy), Math.Abs(l1 - l2) + .01, l1 + l2 - .01);
        double th = Math.Atan2(dy, dx), a = Math.Acos(M.Clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1));
        var k = new V2(j.X + l1 * Math.Cos(th + s * a), j.Y + l1 * Math.Sin(th + s * a));
        double pa = Math.Atan2(p.Y - k.Y, p.X - k.X);
        return (k, new V2(k.X + l2 * Math.Cos(pa), k.Y + l2 * Math.Sin(pa)));
    }

    static Leg LIk(in Dims d, V2 j, V2 p, bool front, bool far, bool top = false)
    {
        var (l1, l2) = d.LegSegments;
        var r = Ik(j, p, l1, l2, front ? 1 : -1);
        return new Leg(j, r.K, r.P, far, !front, top);
    }

    static Leg LS(V2 j, V2 p, bool front, bool far, bool top = false) =>
        new(j, new V2((j.X + p.X) / 2, (j.Y + p.Y) / 2), p, far, !front, top);

    static V2[] Chain(V2 b, double a0, double curl, int n, double len, double t, double wave, double spd)
    {
        var pts = new V2[n + 1];
        pts[0] = b;
        double a = a0, x = b.X, y = b.Y, sg = len / n;
        for (int i = 0; i < n; i++)
        {
            a += curl + wave * Math.Sin(t * spd - i * .75) * (.4 + (double)i / n);
            x += Math.Cos(a) * sg; y += Math.Sin(a) * sg;
            pts[i + 1] = new V2(x, y);
        }
        return pts;
    }

    static V2[] ClampT(V2[] pts, in Dims d)
    {
        for (int i = 0; i < pts.Length; i++)
            if (pts[i].Y < d.Tr * .95) pts[i] = pts[i] with { Y = d.Tr * .95 };
        return pts;
    }

    public static Pose Stand(in Dims D, double now, double ph = 0, double amp = 0, double lift = 0, double bob = 0,
        double hipUp = 0, double shUp = 0, bool run = false, V2?[]? paws = null, int top = -1,
        double hx = 0, double hy = 0, double tilt = 0, double ta = 2.05, double tc = -.12, double tw = .12, double ts = 2.2)
    {
        double y = D.Ll + D.Rb * .55 + bob, jo = D.Rb * .45, py = PY(D);
        V2 hip = new(-D.Bl, y + hipUp), sh = new(D.Bl, y + shUp);
        double[] offs = run ? [0, PI, .4, PI + .4] : [PI, 0, 0, PI];
        var legs = new Leg[4];
        (V2 b, bool front, bool far)[] spec = [(hip, false, true), (sh, true, true), (hip, false, false), (sh, true, false)];
        for (int i = 0; i < 4; i++)
        {
            var (b, front, far) = spec[i];
            double jx = b.X + (front ? -D.Rb * .22 : D.Rb * .25) + (far ? 1.1 : 0);
            var j = new V2(jx, b.Y - jo);
            double s = Math.Sin(ph + offs[i]), cw = Math.Cos(ph + offs[i]);
            var p = paws is not null && paws[i] is V2 pp ? pp : new V2(jx + (front ? .5 : -.2) + amp * s, py + lift * Math.Max(0, cw));
            legs[i] = LIk(D, j, p, front, far, top == i);
        }
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb, Legs = legs,
            Head = new V2(sh.X + D.Rh * .5 + hx, sh.Y + D.Rh * .82 + hy), Tilt = tilt,
            TailPts = Chain(new V2(hip.X - D.Rb * .6, hip.Y + D.Rb * .2), ta, tc, 7, D.Tl, now, tw, ts),
        };
    }

    public static Pose Walk(in Dims D, double now) =>
        Stand(D, now, ph: now * 8.5, amp: 2.1, lift: 1.5, bob: -Math.Abs(Math.Sin(now * 8.5)) * .3, ta: 2.4, tc: -.07, tw: .1, ts: 4);

    public static Pose Run(in Dims D, double now) =>
        Stand(D, now, run: true, ph: now * 15, amp: 3.4, lift: 2.4, shUp: Math.Sin(now * 15) * .9, hipUp: -Math.Sin(now * 15 + .4) * .7,
            ta: 2.8, tc: -.02, tw: .08, ts: 12, hx: .6, hy: -.6);

    public static Pose Sit(in Dims D, double now, double tw = .05, V2? paw = null, double hx = 0, double hy = 0, double tilt = 0)
    {
        double py = PY(D);
        V2 hip = new(-D.Bl * .5, D.Rb), sh = new(D.Bl * .25, D.Rb + D.Bl * 1.05 + D.Ll * .22), fj = new(sh.X - D.Rb * .15, sh.Y - D.Rb * .55);
        Leg[] legs =
        [
            LS(new V2(fj.X + 1.1, fj.Y), new V2(fj.X + 1.5, py), true, true),
            paw is V2 pw ? LIk(D, fj, pw, true, false, true) : LS(fj, new V2(fj.X + .6, py), true, false),
        ];
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb, Legs = legs,
            Haunch = (new V2(hip.X + .5, D.Rb * .98), D.Rb * 1.05),
            Extra = [new Bone(new V2(hip.X + D.Rb * .55, py), new V2(hip.X + D.Rb * 1.5, py), D.Lr * 1.12)],
            Head = new V2(sh.X + D.Rh * .35 + hx, sh.Y + D.Rh * .85 + hy), Tilt = tilt,
            TailPts = ClampT(Chain(new V2(hip.X - D.Rb * .85, D.Rb * .6), PI * 1.3, .3, 7, D.Tl, now, tw, 1.6), D),
            TailFront = true,
        };
    }

    public static Pose Loaf(in Dims D, double now, double br = 0, double tw = .03, bool sleep = false)
    {
        double b = 1 + br * Math.Sin(now * 2.1), py = PY(D), y = D.Rb * .98;
        V2 hip = new(-D.Bl * .88, y), sh = new(D.Bl * .72, y + .2);
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb * b,
            Extra = [new Bone(new V2(sh.X + D.Rb * .2, py), new V2(sh.X + D.Rb * .95, py), D.Lr * 1.12)],
            Head = sleep ? new V2(sh.X + D.Rh * .62, D.Rh * .95) : new V2(sh.X + D.Rh * .55, y + D.Rh * .6),
            Tilt = sleep ? -.28 : 0,
            TailPts = ClampT(Chain(new V2(hip.X - D.Rb * .75, D.Rb * .5), PI * 1.22, .34, 7, D.Tl, now, tw, 1.2), D),
            TailFront = true,
            Eyes = sleep ? Eyes.Closed : Eyes.Half,
        };
    }

    public static Pose Crouch(in Dims D, double now, bool wig)
    {
        double py = PY(D), w = wig ? Math.Sin(now * 24) * .5 : 0, y = D.Ll * .38 + D.Rb * .62, jo = D.Rb * .45;
        V2 hip = new(-D.Bl + w, y + .8), sh = new(D.Bl * .95, y - .1);
        var legs = new List<Leg>(4);
        foreach (var far in new[] { true, false })
            foreach (var front in new[] { false, true })
            {
                var b = front ? sh : hip;
                double jx = b.X + (front ? -D.Rb * .22 : D.Rb * .3) + (far ? 1.1 : 0);
                legs.Add(LIk(D, new V2(jx, b.Y - jo), new V2(jx + (front ? 1.6 : 2.2), py), front, far));
            }
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb, Legs = [.. legs],
            Head = new V2(sh.X + D.Rh * .6, sh.Y + D.Rh * .45), Tilt = -.05,
            TailPts = ClampT(Chain(new V2(hip.X - D.Rb * .6, hip.Y), PI * 1.02, -.02, 7, D.Tl, now, wig ? .2 : .08, wig ? 9 : 3), D),
            Eyes = Eyes.Wide, EarTw = .4,
        };
    }

    public static Pose Air(in Dims D, double now, double up)
    {
        double y = D.Ll * .7 + D.Rb * .6, jo = D.Rb * .4, l1 = D.LegSegments.L1;
        V2 hip = new(-D.Bl * 1.05, y - up * .6), sh = new(D.Bl * 1.05, y + up);
        var legs = new List<Leg>(4);
        foreach (var far in new[] { true, false })
            foreach (var front in new[] { false, true })
            {
                var b = front ? sh : hip;
                double jx = b.X + (far ? 1 : 0);
                var j = new V2(jx, b.Y - jo);
                legs.Add(LIk(D, j, front ? new V2(jx + l1 * 1.3, j.Y - l1 * .9) : new V2(jx - l1 * 1.4, j.Y - l1 * .8), front, far));
            }
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb, Legs = [.. legs],
            Head = new V2(sh.X + D.Rh * .55, sh.Y + D.Rh * .7), Tilt = up * .15,
            TailPts = Chain(new V2(hip.X - D.Rb * .6, hip.Y + D.Rb * .1), PI * 1.04 + up * .1, .03, 7, D.Tl, now, .1, 7),
            Eyes = Eyes.Wide, EarTw = .5,
        };
    }

    public static Pose Dangle(in Dims D, double now)
    {
        double sw = Math.Sin(now * 3) * .6;
        var (l1, l2) = D.LegSegments;
        V2 hip = new(sw * .4, D.Ll * .75 + D.Rb * .6), sh = new(sw * .1, hip.Y + D.Bl * 1.7);
        var legs = new List<Leg>(4);
        foreach (var far in new[] { true, false })
            foreach (var front in new[] { false, true })
            {
                var b = front ? sh : hip;
                var j = new V2(b.X + (far ? 1 : 0) + (front ? .6 : -.4), b.Y - (front ? D.Rb * .2 : D.Rb * .5));
                legs.Add(LIk(D, j, new V2(j.X + (front ? .8 : -.6) + sw * (front ? 1 : -1), j.Y - (l1 + l2) * .97), front, far));
            }
        return new Pose
        {
            Hip = hip, Sh = sh, Rb = D.Rb * .92, Legs = [.. legs],
            Head = new V2(sh.X + D.Rh * .3, sh.Y + D.Rh * .95), Tilt = .05,
            TailPts = Chain(new V2(hip.X - .6, hip.Y - D.Rb * .5), -PI / 2 - .2, .04, 7, D.Tl, now, .2, 3.4),
            Eyes = Eyes.Wide, EarTw = 1,
        };
    }

    /// <summary>Front stretch then back stretch; k runs 0..1 over the whole move.</summary>
    public static Pose Stretch(in Dims D, double now, double k)
    {
        double py = PY(D), y0 = D.Ll + D.Rb * .55, jo = D.Rb * .45, l1 = D.LegSegments.L1;
        var legs = new List<Leg>(4);
        if (k < .55)
        {
            double e = Math.Sin(Math.Min(1, k / .22) * PI / 2) * (k > .45 ? 1 - (k - .45) / .1 : 1);
            V2 sh = new(D.Bl * .95, M.Lerp(y0, D.Rb * 1.05, e)), hip = new(-D.Bl, y0 + e * .5);
            foreach (var far in new[] { true, false })
            {
                double o = far ? 1.1 : 0;
                V2 bj = new(hip.X + D.Rb * .25 + o, hip.Y - jo), fj = new(sh.X - D.Rb * .22 + o, sh.Y - jo * (1 - e * .6));
                legs.Add(LIk(D, bj, new V2(bj.X - .2, py), false, far));
                legs.Add(LS(fj, new V2(fj.X + M.Lerp(.5, l1 * 2.1, e), py), true, far));
            }
            return new Pose
            {
                Hip = hip, Sh = sh, Rb = D.Rb, Legs = [.. legs],
                Head = new V2(sh.X + D.Rh * .7, sh.Y + D.Rh * M.Lerp(.82, .6, e)), Tilt = e * .3,
                TailPts = Chain(new V2(hip.X - D.Rb * .6, hip.Y + D.Rb * .2), M.Lerp(2.05, 1.75, e), -.08, 7, D.Tl, now, .05, 2),
                Eyes = e > .55 ? Eyes.Closed : Eyes.Open, Mouth = e > .6 ? (e - .6) * 2.4 : 0,
            };
        }
        {
            double e = Math.Sin(Math.Min(1, (k - .55) / .18) * PI / 2) * (k > .9 ? Math.Max(0, 1 - (k - .9) / .1) : 1);
            V2 sh = new(D.Bl, y0 + e * .3), hip = new(-D.Bl * (1 + e * .1), y0 - e * .6);
            foreach (var far in new[] { true, false })
            {
                double o = far ? 1.1 : 0;
                V2 bj = new(hip.X + D.Rb * .25 + o, hip.Y - jo), fj = new(sh.X - D.Rb * .22 + o, sh.Y - jo);
                legs.Add(LS(bj, new V2(bj.X - M.Lerp(.2, l1 * 1.9, e) * (far ? 1 : .85), py + (far ? 0 : e * 1.2)), false, far));
                legs.Add(LIk(D, fj, new V2(fj.X + .5, py), true, far));
            }
            return new Pose
            {
                Hip = hip, Sh = sh, Rb = D.Rb, Legs = [.. legs],
                Head = new V2(sh.X + D.Rh * .55, sh.Y + D.Rh * .9), Tilt = .12 * e,
                TailPts = Chain(new V2(hip.X - D.Rb * .6, hip.Y + D.Rb * .1), M.Lerp(2.05, 2.75, e), -.03, 7, D.Tl, now, .05, 2),
                Eyes = Eyes.Half,
            };
        }
    }

    public static Pose Groom(in Dims D, double now, double t)
    {
        var h = Sit(D, now).Head;
        if (t % 4.2 < 2.6)
        {
            var b = Sit(D, now, tw: .03, paw: new V2(h.X + D.Rh * .5, h.Y - D.Rh * .8 + Math.Sin(now * 11) * .35), hx: .3, hy: -.8);
            b.Tilt = -.3 + Math.Sin(now * 11) * .06; b.Tongue = Math.Sin(now * 11) > 0; b.Eyes = Eyes.Closed;
            return b;
        }
        var p = Sit(D, now, tw: .03, paw: new V2(h.X + D.Rh * .2 + Math.Sin(now * 8) * D.Rh * .32, h.Y + Math.Cos(now * 8) * D.Rh * .28));
        p.Tilt = .16; p.Eyes = Eyes.Closed;
        return p;
    }

    public static Pose Knead(in Dims D, double now)
    {
        var b = Stand(D, now, ta: 2.2, tc: -.1, tw: .06, ts: 1.2, hy: -.5, hx: .2);
        double py = PY(D);
        foreach (var i in new[] { 1, 3 })
        {
            var l = b.Legs[i];
            double lift = Math.Max(0, Math.Sin(now * 6.5 + (i == 1 ? PI : 0))) * 2;
            b.Legs[i] = LIk(D, l.J, new V2(l.J.X + .9, py + lift), true, i == 1);
        }
        b.Eyes = Eyes.Happy;
        return b;
    }

    public static Pose Eat(in Dims D, double now)
    {
        var b = Stand(D, now, ta: 2.2, tc: -.08, tw: .05);
        b.Head = new V2(b.Sh.X + D.Rh * .85, D.Rh * 1.02 + Math.Abs(Math.Sin(now * 8)) * .5);
        b.Tilt = -.35; b.Eyes = Eyes.Closed; b.Mouth = Math.Max(0, Math.Sin(now * 8)) * .35;
        return b;
    }

    /// <summary>Swat with the near front paw; k counts down from 0.3.</summary>
    public static Pose Bat(in Dims D, double now, double k)
    {
        double py = PY(D), lift = Math.Sin(M.Clamp(1 - k / .3, 0, 1) * PI);
        return Stand(D, now, paws: [null, null, null, new V2(D.Bl + D.Rh * .6 + lift * D.Rh * .8, py + lift * D.Ll * .8)], top: 3, hy: -.6, tilt: -.1);
    }

    public static Pose SitUp(in Dims D, double now)
    {
        var b = Sit(D, now, tw: .1);
        b.Tilt = .32;
        return b;
    }
}
