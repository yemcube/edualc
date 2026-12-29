// Edualc: starts Claude desktop with a second data folder and gives its windows
// their own taskbar identity (name, icon, group). The Claude app is not modified.
//   Edualc.exe                          start Claude and look after its windows
//   Edualc.exe --attach                 only look after a Claude that already runs
//   Edualc.exe --tag <shortcut.lnk>     write the taskbar id into a shortcut
//   Edualc.exe --check                  write the ids of the live windows to check.txt
//   Edualc.exe --make-icon <claude.exe> draw Edualc.ico and preview.png
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class Program
{
    const string AppId = "Edualc.Desktop";
    const string Name = "Edualc";
    static readonly string Here = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Ico = Path.Combine(Here, "Edualc.ico");
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude-Account2");
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnthropicClaude");

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct Key { public Guid Fmt; public uint Pid; public Key(uint p) { Fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); Pid = p; } }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Vt; public ushort R1, R2, R3; public IntPtr P; public IntPtr P2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint n);
        void GetAt(uint i, out Key k);
        void GetValue(ref Key k, out PropVariant v);
        void SetValue(ref Key k, ref PropVariant v);
        void Commit();
    }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr inst, string name, uint type, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr res);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string f, int i, int w, int h, IntPtr[] icons, uint[] ids, uint n, uint flags);
    [DllImport("shell32.dll", PreserveSig = false)] static extern void SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHGetPropertyStoreFromParsingName(string p, IntPtr bc, uint flags, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);

    static IntPtr big, small;
    static Guid Iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    static void Set(IPropertyStore s, uint pid, string text)
    {
        var k = new Key(pid);
        var v = new PropVariant { Vt = 31, P = Marshal.StringToCoTaskMemUni(text) };
        try { s.SetValue(ref k, ref v); } finally { Marshal.FreeCoTaskMem(v.P); }
    }

    static string GetId(IPropertyStore s)
    {
        var k = new Key(5); PropVariant v; s.GetValue(ref k, out v);
        return v.Vt == 31 ? Marshal.PtrToStringUni(v.P) : "(none)";
    }

    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length == 2 && a[0] == "--make-icon") { MakeIcon(a[1]); return 0; }
        if (a.Length == 2 && a[0] == "--tag")
        {
            IPropertyStore s; SHGetPropertyStoreFromParsingName(a[1], IntPtr.Zero, 2, ref Iid, out s);
            Set(s, 5, AppId); s.Commit(); Marshal.ReleaseComObject(s); return 0;
        }
        if (a.Length == 1 && a[0] == "--check")
        {
            var sb = new StringBuilder(); uint pid = FindApp(); sb.AppendLine("pid " + pid);
            foreach (var h in Windows(pid))
            {
                var t = new StringBuilder(200); GetWindowText(h, t, 200);
                IPropertyStore s; SHGetPropertyStoreForWindow(h, ref Iid, out s);
                IntPtr icon; SendMessageTimeout(h, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 1000, out icon);
                sb.AppendLine(string.Format("{0} visible={1} title='{2}' id={3} icon={4}", h, IsWindowVisible(h), t, GetId(s), icon));
                Marshal.ReleaseComObject(s);
            }
            File.WriteAllText(Path.Combine(Here, "check.txt"), sb.ToString()); return 0;
        }

        SetProcessDpiAwarenessContext((IntPtr)(-4));
        if (!File.Exists(Path.Combine(Root, "claude.exe")))
        {
            System.Windows.Forms.MessageBox.Show("Claude desktop was not found in " + Root + ".\n\nEdualc needs the classic version of the app.", Name);
            return 1;
        }
        // Claude's single-instance lock turns a repeat start into "show the open window".
        if (!(a.Length == 1 && a[0] == "--attach")) Process.Start(new ProcessStartInfo(Path.Combine(Root, "claude.exe"), "--user-data-dir=\"" + Data + "\"") { UseShellExecute = false, WorkingDirectory = Root });

        bool first;
        using (var m = new Mutex(true, "Local\\Edualc.Helper", out first))
        {
            if (!first) return 0;
            System.Windows.Forms.Application.Run(new Watcher());
        }
        return 0;
    }

    internal static bool Brand(IntPtr h)
    {
        if (big == IntPtr.Zero) { big = LoadImage(IntPtr.Zero, Ico, 1, 48, 48, 0x10); small = LoadImage(IntPtr.Zero, Ico, 1, 16, 16, 0x10); }
        try
        {
            IPropertyStore s; SHGetPropertyStoreForWindow(h, ref Iid, out s);
            Set(s, 2, "\"" + Path.Combine(Here, "Edualc.exe") + "\"");
            Set(s, 4, Name);
            Set(s, 3, Ico + ",0");
            Set(s, 5, AppId);
            s.Commit(); Marshal.ReleaseComObject(s);
            IntPtr r;
            SendMessageTimeout(h, 0x80, (IntPtr)1, big, 2, 1000, out r);
            SendMessageTimeout(h, 0x80, IntPtr.Zero, small, 2, 1000, out r);
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static uint FindApp()
    {
        using (var q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine, ExecutablePath FROM Win32_Process WHERE Name='claude.exe'"))
            foreach (ManagementObject o in q.Get())
            {
                string c = o["CommandLine"] as string ?? "", e = o["ExecutablePath"] as string ?? "";
                if (e.StartsWith(Root + "\\app-", StringComparison.OrdinalIgnoreCase) && c.Contains("--user-data-dir") && c.Contains(Data) && !c.Contains("--type=")) return (uint)o["ProcessId"];
            }
        return 0;
    }

    internal static List<IntPtr> Windows(uint pid)
    {
        var l = new List<IntPtr>();
        if (pid != 0) EnumWindows((h, x) =>
        {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid) { var c = new StringBuilder(64); GetClassName(h, c, 64); if (c.ToString().StartsWith("Chrome_WidgetWin")) l.Add(h); }
            return true;
        }, IntPtr.Zero);
        return l;
    }

    // Claude's own icon, mirrored (the name is Claude backwards) and recoloured blue.
    static void MakeIcon(string exe)
    {
        var hs = new IntPtr[1]; PrivateExtractIcons(exe, 0, 256, 256, hs, new uint[1], 1, 0);
        Bitmap src; using (var i = Icon.FromHandle(hs[0])) src = i.ToBitmap();
        var b = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
        for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
        {
            Color c = src.GetPixel(255 - x, y);
            b.SetPixel(x, y, Color.FromArgb(c.A, c.B, (c.R + c.G) / 2 > c.G + 30 ? c.G : c.G, c.R));
        }
        b.Save(Path.Combine(Here, "preview.png"), ImageFormat.Png);
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var pngs = new List<byte[]>();
        foreach (int n in sizes)
            using (var t = new Bitmap(n, n, PixelFormat.Format32bppArgb)) using (var g = Graphics.FromImage(t)) using (var ms = new MemoryStream())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(b, new Rectangle(0, 0, n, n)); t.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray());
            }
        using (var w = new BinaryWriter(File.Create(Ico)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(off); off += pngs[i].Length;
            }
            foreach (var p in pngs) w.Write(p);
        }
    }
}
