using System.IO;

namespace ImageDescriber;

/// <summary>
/// Writes a small text log of the last "Describe" run (prompt, raw model output, errors) to
/// %LOCALAPPDATA%\ImageDescriber\last-run.log, so problems with a model can be diagnosed.
/// </summary>
public static class DiagnosticLog
{
    private static readonly object Gate = new();

    public static string FilePath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ImageDescriber", "last-run.log");

    public static void Begin(string header)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {header}{Environment.NewLine}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static void Write(string line)
    {
        lock (Gate)
        {
            try
            {
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Makes whitespace and control characters visible in the log.</summary>
    public static string Escape(string text, int maxLength = 1500)
    {
        var escaped = text.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        return escaped.Length <= maxLength ? escaped : escaped[..maxLength] + "…";
    }
}
