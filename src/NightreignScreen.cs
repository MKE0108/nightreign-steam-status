using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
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

    public static bool LooksLikeBanner(Bitmap source)
    {
        const int width = 160;
        int height = Math.Max(1, (int)Math.Round(source.Height * width / (double)source.Width));
        using (var image = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            using (var graphics = Graphics.FromImage(image))
                graphics.DrawImage(source, new Rectangle(0, 0, width, height));

            var bounds = new Rectangle(0, 0, width, height);
            var data = image.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int textRows = 0, brightPixels = 0;
                var row = new byte[width * 3];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    int first = width, last = -1, groups = 0, count = 0;
                    bool previous = false;
                    for (int x = 0; x < width; x++)
                    {
                        int p = x * 3;
                        bool light = row[p] >= 180 && row[p + 1] >= 180 && row[p + 2] >= 180;
                        if (light)
                        {
                            if (!previous) groups++;
                            if (first == width) first = x;
                            last = x;
                            count++;
                        }
                        previous = light;
                    }
                    brightPixels += count;
                    if (groups >= 3 && last - first >= width / 5 && count <= width / 2) textRows++;
                }
                return textRows >= Math.Max(3, height / 9) &&
                    brightPixels >= width * height / 100 && brightPixels <= width * height / 2;
            }
            finally { image.UnlockBits(data); }
        }
    }

    public static Bitmap PrepareBanner(Bitmap source, int height, int threshold)
    {
        int width = Math.Max(1, (int)Math.Round(source.Width * height / (double)source.Height));
        var output = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(output))
            graphics.DrawImage(source, new Rectangle(0, 0, width, height));
        if (threshold == 0) return output;

        var bounds = new Rectangle(0, 0, width, height);
        var data = output.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[width * 3];
            for (int y = 0; y < height; y++)
            {
                IntPtr address = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(address, row, 0, row.Length);
                for (int i = 0; i < row.Length; i += 3)
                {
                    byte value = row[i] >= threshold && row[i + 1] >= threshold &&
                        row[i + 2] >= threshold ? (byte)255 : (byte)0;
                    row[i] = row[i + 1] = row[i + 2] = value;
                }
                Marshal.Copy(row, 0, address, row.Length);
            }
        }
        finally { output.UnlockBits(data); }
        return output;
    }
    public static Bitmap Capture(bool title)
    {
        return CaptureRegion(title ? .36 : .39, title ? .74 : .47,
            title ? .28 : .22, title ? .12 : .14, title);
    }

    internal static Bitmap CaptureLobbyHud()
    {
        return CaptureRegion(.868, .917, .036, .049, false);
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
