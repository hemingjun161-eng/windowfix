using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

internal static class WinShot
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int L, T, R, B; }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    private static void Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch (Exception) { }

        if (args.Length < 2)
        {
            Console.WriteLine("usage: WinShot.exe <hwnd> <out.png>");
            return;
        }
        IntPtr h = new IntPtr(long.Parse(args[0]));
        string outPath = args[1];

        SetForegroundWindow(h);
        Thread.Sleep(300);

        RECT r;
        if (!GetWindowRect(h, out r))
        {
            Console.WriteLine("GetWindowRect failed");
            return;
        }
        int w = r.R - r.L;
        int ht = r.B - r.T;
        if (w <= 0 || ht <= 0)
        {
            Console.WriteLine("bad size");
            return;
        }

        using (Bitmap bmp = new Bitmap(w, ht))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                PrintWindow(h, hdc, 2); // PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            bmp.Save(outPath, ImageFormat.Png);
        }
        Console.WriteLine("saved " + outPath + " " + w + "x" + ht);
    }
}
