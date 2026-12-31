using System.Drawing;
using System.Drawing.Drawing2D;

internal static class LobbyHud
{
    private const int Width = 69;
    private const int Height = 53;
    private const int Stride = Width + 1;

    internal static bool IsVisible(Bitmap capture)
    {
        if (capture == null) return false;
        using (var image = new Bitmap(Width, Height))
        {
            using (var graphics = Graphics.FromImage(image))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(capture, new Rectangle(0, 0, Width, Height));
            }

            var bright = new int[Stride * (Height + 1)];
            for (int y = 0; y < Height; y++)
            {
                int previousRow = y * Stride;
                int row = previousRow + Stride;
                int run = 0;
                for (int x = 0; x < Width; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    if (pixel.R >= 105 && pixel.G >= 105 && pixel.B >= 105) run++;
                    bright[row + x + 1] = bright[previousRow + x + 1] + run;
                }
            }

            // The lobby symbol has a bright crescent at left and bottom, with sparse flecks above right.
            // Check the arc, the opening, and the dark space around the icon; the amount is outside the crop.
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int total = Count(bright, 9 + dx, 8 + dy, 40 + dx, 40 + dy);
                if (total < 38 || total > 140) continue;
                if (Count(bright, 12 + dx, 16 + dy, 20 + dx, 32 + dy) < 24) continue;
                if (Count(bright, 16 + dx, 14 + dy, 25 + dx, 23 + dy) < 12) continue;
                if (Count(bright, 18 + dx, 30 + dy, 32 + dx, 37 + dy) < 8) continue;
                int flecks = Count(bright, 25 + dx, 10 + dy, 38 + dx, 23 + dy);
                if (flecks == 0 || flecks > 21) continue;
                if (Count(bright, 21 + dx, 23 + dy, 31 + dx, 32 + dy) > 10) continue;
                if (Count(bright, 30 + dx, 25 + dy, 40 + dx, 39 + dy) > 12) continue;
                if (Count(bright, 3 + dx, 12 + dy, 10 + dx, 37 + dy) > 8) continue;
                if (Count(bright, 40 + dx, 10 + dy, 47 + dx, 40 + dy) > 8) continue;
                return true;
            }
            return false;
        }
    }

    private static int Count(int[] sum, int left, int top, int right, int bottom)
    {
        return sum[bottom * Stride + right] - sum[bottom * Stride + left]
            - sum[top * Stride + right] + sum[top * Stride + left];
    }
}
