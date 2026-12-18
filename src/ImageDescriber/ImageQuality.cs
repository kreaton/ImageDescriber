using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImageDescriber;

/// <summary>Simple, local, non-AI checks for blur, exposure and damaged files.</summary>
public sealed record QualityReport(
    double Sharpness,
    double MeanBrightness,
    double Contrast,
    double DarkFraction,
    double BrightFraction,
    IReadOnlyList<string> DecoderWarnings)
{
    // Thresholds, measured on the image after it is shrunk to at most 896 px.
    // Set strict on purpose: it is better to flag a photo you then judge fine than to miss a bad one.
    // Tweak these if they feel too strict or too lenient for your photos.
    public const double BlurryBelow = 200;
    public const double SoftBelow = 400;
    public const double DarkBelow = 60;       // mean brightness, 0-255
    public const double BrightAbove = 195;
    public const double LowContrastBelow = 25;
    public const double BlankContrastBelow = 8;

    public IReadOnlyList<string> Problems
    {
        get
        {
            var list = new List<string>();

            if (DecoderWarnings.Count > 0)
                list.Add("File may be damaged or truncated (" + string.Join("; ", DecoderWarnings.Distinct().Take(2)) + ")");

            if (Contrast < BlankContrastBelow || DarkFraction > 0.97 || BrightFraction > 0.97)
                list.Add("Almost blank: nearly a single flat tone, possibly a failed capture or corrupted file");
            else
            {
                if (MeanBrightness < DarkBelow) list.Add("Very dark (underexposed)");
                else if (MeanBrightness > BrightAbove) list.Add("Very bright (overexposed)");

                if (Contrast < LowContrastBelow) list.Add("Low contrast (flat, hazy or washed out)");

                if (Sharpness < BlurryBelow) list.Add("Looks blurry");
                else if (Sharpness < SoftBelow) list.Add("Slightly soft");
            }

            return list;
        }
    }

    public string Measurements =>
        $"(sharpness {Sharpness:0}, brightness {MeanBrightness:0}/255, contrast {Contrast:0})";
}

public static class ImageQuality
{
    public static QualityReport Analyze(BitmapSource source, IReadOnlyList<string> decoderWarnings)
    {
        var gray = new FormatConvertedBitmap(source, PixelFormats.Gray8, null, 0);
        int w = gray.PixelWidth, h = gray.PixelHeight;
        var px = new byte[w * h];
        gray.CopyPixels(px, w, 0); // Gray8: one byte per pixel, so stride == width

        // Brightness statistics.
        double sum = 0, sumSq = 0;
        long dark = 0, bright = 0;
        foreach (byte v in px)
        {
            sum += v;
            sumSq += (double)v * v;
            if (v < 16) dark++;
            else if (v > 240) bright++;
        }
        double n = px.Length;
        double mean = sum / n;
        double contrast = Math.Sqrt(Math.Max(0, sumSq / n - mean * mean));

        // Sharpness = variance of the Laplacian (edges). Blurry images have weak edges, so low variance.
        double lapSum = 0, lapSumSq = 0;
        long count = 0;
        for (int y = 1; y < h - 1; y++)
        {
            int row = y * w;
            for (int x = 1; x < w - 1; x++)
            {
                int i = row + x;
                double lap = 4.0 * px[i] - px[i - 1] - px[i + 1] - px[i - w] - px[i + w];
                lapSum += lap;
                lapSumSq += lap * lap;
                count++;
            }
        }
        double lapMean = count > 0 ? lapSum / count : 0;
        double sharpness = count > 0 ? lapSumSq / count - lapMean * lapMean : 0;

        return new QualityReport(sharpness, mean, contrast, dark / n, bright / n, decoderWarnings);
    }
}
