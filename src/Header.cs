// Draws the stardust band over the header of each Edualc window. The band is a
// separate see-through window: clicks go through it and Claude itself is untouched.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

sealed class Band : Form
{
    const int HeaderHeight = 130;  // pixels at 100% display scale; runs past the header so the fade has no edge
    const int MaxWidth = 8000;

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] struct BMI { public int Size, W, H; public short Planes, Bits; public int Comp, Img, Xp, Yp, Used, Imp, Pad; }

    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint f);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT sp, int key, ref BLEND b, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BMI b, uint use, out IntPtr bits, IntPtr s, uint o);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);

    readonly IntPtr target;
    int w, h; bool light, round, shown;

    public Band(IntPtr t) { target = t; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; Text = "Edualc header"; CreateHandle(); }

    // Layered, click-through, never focused, not in Alt+Tab.
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.Style = unchecked((int)0x80000000); c.ExStyle = 0x80000 | 0x20 | 0x80 | 0x8000000; return c; } }

    public bool Alive { get { return IsWindow(target); } }

    // The main window can be maximised; Claude's small pop-ups cannot.
    public static bool Wants(IntPtr t) { return IsWindowVisible(t) && (GetWindowLong(t, -16) & 0x10000) != 0 && (GetWindowLong(t, -20) & 0x80) == 0; }

    public void Sync()
    {
        int cloaked = 0; DwmGetWindowAttribute(target, 14, out cloaked, 4);
        RECT r;
        if (!IsWindowVisible(target) || IsIconic(target) || cloaked != 0 || DwmGetWindowAttribute(target, 9, out r, 16) != 0 || r.R - r.L < 200)
        {
            if (shown) { ShowWindow(Handle, 0); shown = false; }
            return;
        }
        int nw = Math.Min(r.R - r.L, MaxWidth), nh = (int)(HeaderHeight * GetDpiForWindow(target) / 96);
        bool nl = LightTheme(), nr = !IsZoomed(target);
        if (nw != w || nh != h || nl != light || nr != round) { w = nw; h = nh; light = nl; round = nr; Draw(r.L, r.T); }

        // Sit directly above Claude, so windows covering Claude cover the band too.
        IntPtr prev = GetWindow(target, 3); uint flags = 0x1 | 0x10 | 0x40 | 0x200;
        if (prev == Handle) flags |= 0x4;
        else if (prev != IntPtr.Zero && (GetWindowLong(prev, -20) & 0x8) != 0) prev = IntPtr.Zero;
        SetWindowPos(Handle, prev, r.L, r.T, 0, 0, flags); shown = true;
    }

    static bool LightTheme()
    {
        object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
        return v is int && (int)v == 1;
    }

    void Draw(int x, int y)
    {
        int[] px = Render(w, h, light, round);
        var bi = new BMI { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bits, bmp = CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
        Marshal.Copy(px, 0, bits, px.Length);
        IntPtr old = SelectObject(dc, bmp);
        var pos = new PT(x, y); var size = new PT(w, h); var zero = new PT(0, 0); var b = new BLEND { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, screen, ref pos, ref size, dc, ref zero, 0, ref b, 2);
        SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
    }

    // Dark theme: colour with zero alpha is ADDED to what is below, so white text stays white.
    // Light theme: adding does nothing on white, so lay a pale transparent blue instead.
    static int[] Render(int w, int h, bool light, bool round)
    {
        var R = new float[w * h]; var G = new float[w * h]; var B = new float[w * h];
        for (int y = 0; y < h; y++)
        {
            double t = y / (double)h, fade = Fade(t);
            for (int x = 0; x < w; x++)
            {
                double haze = 0.5 + 0.35 * Math.Sin(x * 0.0019 + t) + 0.15 * Math.Sin(x * 0.0047 - t + 1);
                int i = y * w + x;
                R[i] = (float)((1 + 4 * haze) * fade); G[i] = (float)((3 + 8 * haze) * fade); B[i] = (float)((17 + 19 * haze) * fade);
            }
        }
        // Same seed and fixed positions: stars stay put while the window is resized.
        var rnd = new Random(20);
        for (int n = 0; n < MaxWidth / 14; n++)
        {
            double sx = rnd.NextDouble() * MaxWidth, spread = (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble()) / 3 - 0.5, any = rnd.NextDouble(), pick = rnd.NextDouble(), lum = rnd.NextDouble(), kind = rnd.NextDouble();
            double sy = h * (pick < 0.6 ? 0.2 + 0.08 * Math.Sin(sx * 0.0045) + spread * 0.4 : any * 0.6);
            if (sx >= w || sy < 0) continue;
            double dim = 0.36 * Fade(sy / h) + 0.02;
            if (kind > 0.985) Star(R, G, B, w, h, sx, sy, 1.0, 150 * dim, 3);
            else if (kind > 0.90) Star(R, G, B, w, h, sx, sy, 0.95, (60 + 70 * lum) * dim, 0);
            else Star(R, G, B, w, h, sx, sy, 0.6, (25 + 75 * lum * lum) * dim, 0);
        }
        var px = new int[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; double c = 1;
            if (round && y < 8 && (x < 8 || x >= w - 8))
            {
                double dx = x < 8 ? 7.5 - x : x - (w - 8.5), dy = 7.5 - y;
                c = Math.Max(0, Math.Min(1, 8.5 - Math.Sqrt(dx * dx + dy * dy)));
            }
            if (light)
            {
                double a = Math.Min(0.5, B[i] / 300.0) * c;
                px[i] = Pack(a * 255, 65 * a, 105 * a, 225 * a);
            }
            else px[i] = Pack(0, R[i] * c, G[i] * c, B[i] * c);
        }
        return px;
    }

    // Full at the top, easing to nothing with no visible line.
    static double Fade(double t) { double k = Math.Max(0, 1 - t); return k * k * (3 - 2 * k); }

    static int Pack(double a, double r, double g, double b) { return (Clamp(a) << 24) | (Clamp(r) << 16) | (Clamp(g) << 8) | Clamp(b); }
    static int Clamp(double v) { return v < 0 ? 0 : v > 255 ? 255 : (int)v; }

    static void Star(float[] R, float[] G, float[] B, int w, int h, double sx, double sy, double size, double lum, int ray)
    {
        int reach = Math.Max(3, ray + 1);
        for (int y = Math.Max(0, (int)sy - reach); y <= Math.Min(h - 1, (int)sy + reach); y++)
            for (int x = Math.Max(0, (int)sx - reach); x <= Math.Min(w - 1, (int)sx + reach); x++)
            {
                double dx = x - sx, dy = y - sy, v = Math.Exp(-(dx * dx + dy * dy) / (2 * size * size));
                if (ray > 0) v += 0.6 * Math.Exp(-Math.Abs(dx) / 2.2 - dy * dy * 2.5) + 0.6 * Math.Exp(-Math.Abs(dy) / 2.2 - dx * dx * 2.5);
                v *= lum; int i = y * w + x;
                R[i] += (float)(v * 0.72); G[i] += (float)(v * 0.84); B[i] += (float)v;
            }
    }
}

// Finds the app, labels its windows and keeps a band on each main window.
sealed class Watcher : ApplicationContext
{
    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);

    readonly Timer timer = new Timer { Interval = 700 };
    readonly Dictionary<IntPtr, Band> bands = new Dictionary<IntPtr, Band>();
    readonly HashSet<IntPtr> branded = new HashSet<IntPtr>();
    readonly List<IntPtr> hooks = new List<IntPtr>();
    readonly WinEvent onEvent;   // kept in a field so it is not garbage collected
    System.Diagnostics.Process app; DateTime lastSeen = DateTime.UtcNow, nextLook;

    public Watcher() { onEvent = OnEvent; timer.Tick += delegate { Tick(); }; timer.Start(); Tick(); }

    void Tick()
    {
        if (app != null && app.HasExited) Drop();
        if (app == null)
        {
            // Give the app a minute to start, or to come back after an update.
            if ((DateTime.UtcNow - lastSeen).TotalSeconds > 60) { ExitThread(); return; }
            if (DateTime.UtcNow < nextLook) return;
            nextLook = DateTime.UtcNow.AddSeconds(1);
            uint pid = Program.FindApp(); if (pid == 0) return;
            try { app = System.Diagnostics.Process.GetProcessById((int)pid); if (app.HasExited) { app = null; return; } } catch (Exception) { app = null; return; }
            hooks.Add(SetWinEventHook(0x3, 0x3, IntPtr.Zero, onEvent, 0, 0, 0));
            hooks.Add(SetWinEventHook(0x16, 0x17, IntPtr.Zero, onEvent, pid, 0, 0));
            hooks.Add(SetWinEventHook(0x8001, 0x800B, IntPtr.Zero, onEvent, pid, 0, 0));
        }
        lastSeen = DateTime.UtcNow;
        foreach (var h in Program.Windows((uint)app.Id))
        {
            if (!branded.Contains(h) && Program.Brand(h)) branded.Add(h);
            if (!bands.ContainsKey(h) && Band.Wants(h)) bands[h] = new Band(h);
        }
        foreach (var h in new List<IntPtr>(bands.Keys)) if (!bands[h].Alive) { bands[h].Dispose(); bands.Remove(h); branded.Remove(h); }
        foreach (var b in bands.Values) b.Sync();
    }

    void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        Band b;
        if (ev == 0x3) foreach (var x in bands.Values) x.Sync();
        else if (obj == 0 && bands.TryGetValue(h, out b) && b.Alive) b.Sync();
    }

    void Drop()
    {
        foreach (var k in hooks) UnhookWinEvent(k); hooks.Clear();
        foreach (var b in bands.Values) b.Dispose(); bands.Clear(); branded.Clear();
        app.Dispose(); app = null; lastSeen = DateTime.UtcNow;
    }
}
