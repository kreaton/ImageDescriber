using System.IO;
using System.Text.Json;

namespace ImageDescriber;

/// <summary>Where the app keeps its files: %LOCALAPPDATA%\ImageDescriber.</summary>
public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ImageDescriber");

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Writes to a temporary file first, so a crash never leaves a half-written file behind.</summary>
    internal static void WriteAtomically(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>
/// The user's model list, stored in models.json. Created from <see cref="ModelCatalog.Defaults"/> on first run.
/// </summary>
public static class ModelStore
{
    public static string FilePath { get; } = Path.Combine(AppPaths.Root, "models.json");

    public static List<ModelOption> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var models = JsonSerializer.Deserialize<List<ModelOption>>(File.ReadAllText(FilePath), AppPaths.Json);
                if (models is not null)
                    return models;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged file: keep a copy for inspection and start again from the defaults.
            try { File.Copy(FilePath, FilePath + ".broken", overwrite: true); } catch (IOException) { }
        }

        var defaults = ModelCatalog.Defaults.ToList();
        Save(defaults);
        return defaults;
    }

    public static void Save(IEnumerable<ModelOption> models) =>
        AppPaths.WriteAtomically(FilePath, JsonSerializer.Serialize(models.ToList(), AppPaths.Json));
}

/// <summary>Small user settings, stored in settings.json.</summary>
public sealed class AppSettings
{
    public const int MaxRecentPrompts = 10;

    public List<string> RecentPrompts { get; set; } = [];
    public string? SelectedModelId { get; set; }
    public bool UseGpu { get; set; } = true;
    public bool AutoDescribe { get; set; }

    public static string FilePath { get; } = Path.Combine(AppPaths.Root, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), AppPaths.Json) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new();
    }

    public void Save()
    {
        try
        {
            AppPaths.WriteAtomically(FilePath, JsonSerializer.Serialize(this, AppPaths.Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Puts the prompt at the top of the list (moving it if already there) and keeps the newest ten.</summary>
    public void Remember(string prompt)
    {
        prompt = prompt.Trim();
        if (prompt.Length == 0)
            return;
        RecentPrompts.RemoveAll(p => string.Equals(p, prompt, StringComparison.Ordinal));
        RecentPrompts.Insert(0, prompt);
        if (RecentPrompts.Count > MaxRecentPrompts)
            RecentPrompts.RemoveRange(MaxRecentPrompts, RecentPrompts.Count - MaxRecentPrompts);
    }
}
