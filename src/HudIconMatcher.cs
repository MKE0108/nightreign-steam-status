using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class HudIconMatcher
{
    private const int Columns = 6;
    private const int Rows = 5;
    private const int AlignmentMargin = 2;
    private static readonly double[] Blur = { .037657, .239936, .444814, .239936, .037657 };

    // Each reference is a normalized, signed contrast summary of the same 6-by-5 grid.
    internal static readonly HudIconMatcher ExpeditionRune = new HudIconMatcher(
        new Rectangle(1664, 44, 76, 46), new Size(38, 23), new Rectangle(5, 3, 18, 17), .70,
        new[] {
              37, -38, -62,  -49,   -5,   82,
             -83,  64, 340,  128,   -2, -104,
            -347, 347, -29, -162,  530, -354,
            -108, -41, 278,   -3,   90, -153,
             -28,-116, -48,   -2, -124,  -40
        });

    internal static readonly HudIconMatcher RoundtableCurrency = new HudIconMatcher(
        new Rectangle(1666, 990, 69, 53), new Size(69, 53), new Rectangle(13, 11, 25, 26), .75,
        new[] {
             -38, -229,  129, -219,  293,  -14,
            -128,  443, -149,  251, -113, -171,
             295,  -74, -111,  -41,    3, -152,
             229, -371,   77,  -40,  -13,  142,
            -113,  -63,  210,  145, -159,  -17
        });

    internal readonly Rectangle RegionAt1080p;
    internal readonly double MinimumSimilarity;
    private readonly Size sampleSize;
    private readonly Rectangle symbol;
    private readonly double[] reference;

    private HudIconMatcher(Rectangle regionAt1080p, Size sampleSize, Rectangle symbol,
        double minimumSimilarity, int[] fingerprint)
    {
        RegionAt1080p = regionAt1080p;
        this.sampleSize = sampleSize;
        this.symbol = symbol;
        MinimumSimilarity = minimumSimilarity;
        reference = Normalize(fingerprint);
    }

    internal bool IsVisible(Bitmap capture)
    {
        return Similarity(capture) >= MinimumSimilarity;
    }

    internal double Similarity(Bitmap capture)
    {
        if (capture == null) return 0;
        var contrast = LocalContrast(capture);

        double best = 0;
        for (int dy = -AlignmentMargin; dy <= AlignmentMargin; dy++)
        for (int dx = -AlignmentMargin; dx <= AlignmentMargin; dx++)
            best = Math.Max(best, Compare(contrast, symbol.Left + dx, symbol.Top + dy));
        return Math.Min(best, 1);
    }

    private static double[] Normalize(int[] values)
    {
        double mean = 0;
        foreach (int value in values) mean += value;
        mean /= values.Length;

        double energy = 0;
        foreach (int value in values) energy += (value - mean) * (value - mean);
        double length = Math.Sqrt(energy);

        var normalized = new double[values.Length];
        for (int i = 0; i < values.Length; i++) normalized[i] = (values[i] - mean) / length;
        return normalized;
    }

    private double[] LocalContrast(Bitmap capture)
    {
        int width = sampleSize.Width;
        int height = sampleSize.Height;
        var gray = new double[width * height];
        using (var scaled = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            var bounds = new Rectangle(Point.Empty, sampleSize);
            using (var graphics = Graphics.FromImage(scaled))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(capture, bounds);
            }
            var data = scaled.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var line = new byte[width * 3];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, line.Length);
                    for (int x = 0; x < width; x++)
                    {
                        int pixel = x * 3;
                        gray[y * width + x] = .114 * line[pixel] + .587 * line[pixel + 1] + .299 * line[pixel + 2];
                    }
                }
            }
            finally { scaled.UnlockBits(data); }
        }

        var horizontal = new double[gray.Length];
        var contrast = new double[gray.Length];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            for (int offset = -2; offset <= 2; offset++)
                horizontal[y * width + x] += gray[y * width + Reflect(x + offset, width)] * Blur[offset + 2];

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int index = y * width + x;
            contrast[index] = gray[index];
            for (int offset = -2; offset <= 2; offset++)
                contrast[index] -= horizontal[Reflect(y + offset, height) * width + x] * Blur[offset + 2];
        }
        return contrast;
    }

    private static int Reflect(int index, int size)
    {
        if (index < 0) return -index;
        return index >= size ? size * 2 - index - 2 : index;
    }

    private double Compare(double[] contrast, int left, int top)
    {
        double sum = 0, squares = 0, dot = 0;
        for (int row = 0; row < Rows; row++)
        for (int column = 0; column < Columns; column++)
        {
            int yStart = row * symbol.Height;
            int yEnd = yStart + symbol.Height;
            int xStart = column * symbol.Width;
            int xEnd = xStart + symbol.Width;
            double cell = 0;
            // Fractional grid boundaries keep differently sized symbols on the same descriptor grid.
            for (int y = yStart / Rows; y < (yEnd + Rows - 1) / Rows; y++)
            for (int x = xStart / Columns; x < (xEnd + Columns - 1) / Columns; x++)
            {
                int yWeight = Math.Min(yEnd, (y + 1) * Rows) - Math.Max(yStart, y * Rows);
                int xWeight = Math.Min(xEnd, (x + 1) * Columns) - Math.Max(xStart, x * Columns);
                cell += contrast[(top + y) * sampleSize.Width + left + x] * yWeight * xWeight;
            }
            cell /= symbol.Width * symbol.Height;
            sum += cell;
            squares += cell * cell;
            dot += cell * reference[row * Columns + column];
        }
        double energy = squares - sum * sum / reference.Length;
        return energy < 1 ? 0 : dot / Math.Sqrt(energy);
    }
}
