using System.IO;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace ImageDescriber;

/// <summary>The image as upright, downsized JPEG bytes, plus any decoder warnings.</summary>
public sealed record LoadedImage(byte[] Jpeg, IReadOnlyList<string> Warnings);

public static class ImageLoader
{
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".heic", ".heif"];

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a JPG or HEIC file, applies the EXIF rotation, shrinks it so the longest side is at most
    /// <paramref name="maxSide"/> pixels (plenty for captioning, and much faster on CPU) and returns it as JPEG bytes.
    /// </summary>
    public static LoadedImage Load(string path, uint maxSide = 896)
    {
        // Decoder warnings (for example "premature end of JPEG file") usually mean a damaged or truncated file.
        var warnings = new List<string>();

        using var image = new MagickImage();
        image.Warning += (_, e) => warnings.Add(e.Message);
        image.Read(path);

        image.AutoOrient();

        if (image.Width > maxSide || image.Height > maxSide)
            image.Resize(new MagickGeometry(maxSide, maxSide)); // keeps aspect ratio, fits inside the box

        image.Format = MagickFormat.Jpeg;
        image.Quality = 92;
        return new LoadedImage(image.ToByteArray(), warnings);
    }

    /// <summary>Turns JPEG bytes into something WPF can display (WPF cannot show HEIC itself).</summary>
    public static BitmapImage ToBitmapImage(byte[] jpeg)
    {
        var bitmap = new BitmapImage();
        using var stream = new MemoryStream(jpeg);
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
