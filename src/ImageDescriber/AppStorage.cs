using System.IO;
using System.Text.Json;

namespace ImageDescriber;

/// <summary>
/// Where the app keeps its files: %LOCALAPPDATA%\ImageDescriberData. Not %LOCALAPPDATA%\ImageDescriber,
/// because that is the folder Velopack installs the app into, and Setup and Uninstall manage it.
/// </summary>
public static class AppPaths
{
    private static readonly string LocalAppData =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string Root { get; } = Path.Combine(LocalAppData, "ImageDescriberData");

    /// <summary>Where versions before 0.0.2 kept their files (now the install folder).</summary>
    private static string OldRoot { get; } = Path.Combine(LocalAppData, "ImageDescriber");

    private static readonly string[] DataItems = ["models", "models.json", "settings.json", "last-run.log"];

    /// <summary>
    /// Moves models and settings from the old folder to <see cref="Root"/> once. Both are on the same drive,
    /// so this is a rename and takes no time, however large the models are. Anything that cannot be moved
    /// stays where it is.
    /// </summary>
    public static void MoveOldData()
    {
        try
        {
            Directory.CreateDirectory(Root);
            foreach (var name in DataItems)
            {
                var from = Path.Combine(OldRoot, name);
                var to = Path.Combine(Root, name);
                if (Directory.Exists(from) && !Directory.Exists(to))
                    Directory.Move(from, to);
                else if (File.Exists(from) && !File.Exists(to))
                    File.Move(from, to);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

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
