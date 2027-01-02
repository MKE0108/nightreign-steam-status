using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

public static class NightreignScreen
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint id);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window,ref Point point);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    internal static Bitmap CaptureHud(HudIconMatcher matcher)
    {
        var region = matcher.RegionAt1080p;
        return CaptureRegion(region.Left / 1920.0, region.Top / 1080.0,
            region.Width / 1920.0, region.Height / 1080.0, false);
    }

    internal static Bitmap CaptureTitle()
    {
        return CaptureRegion(.36, .74, .28, .12, true);
    }

    public static Bitmap CaptureSummary()
    {
        return CaptureRegion(.025, .018, .38, .16, false);
    }

    private static Bitmap CaptureRegion(double left, double top, double horizontal, double vertical, bool doubleSize)
    {
        IntPtr window = GetForegroundWindow();
        uint id;
        GetWindowThreadProcessId(window,out id);
        if (id == 0) return null;
        try {
            using (var process = Process.GetProcessById((int)id))
                if (!process.ProcessName.Equals("nightreign",StringComparison.OrdinalIgnoreCase)) return null;
        } catch (ArgumentException) { return null; }

        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            Rect client;
            var origin = new Point();
            if (!GetClientRect(window,out client) || !ClientToScreen(window,ref origin)) return null;
            int width = Math.Min(client.Right,client.Bottom * 16 / 9);
            int height = Math.Min(client.Bottom,client.Right * 9 / 16);
            if (width < 640 || height < 360) return null;
            int x = origin.X + (client.Right-width)/2 + (int)(width*left);
            int y = origin.Y + (client.Bottom-height)/2 + (int)(height*top);
            int w = (int)(width*horizontal);
            int h = (int)(height*vertical);
            using (var crop = new Bitmap(w,h))
            {
                using (var graphics = Graphics.FromImage(crop))
                    graphics.CopyFromScreen(x,y,0,0,crop.Size);
                return doubleSize ? new Bitmap(crop,w*2,h*2) : new Bitmap(crop);
            }
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
}
