using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ImageDescriber;

/// <summary>Lets the user add a model from the suggestions or from any Hugging Face GGUF repository.</summary>
public partial class AddModelWindow : Window
{
    private sealed record FileChoice(string Path, long Size)
    {
        public string Label => $"{Path}   ({Size / 1_000_000_000.0:0.00} GB)";
    }

    private readonly IReadOnlyCollection<string> _existingIds;
    private ModelOption? _suggestion;     // set while the fields show an unchanged suggestion
    private bool _filling;                // true while code (not the user) fills the fields
    private CancellationTokenSource? _lookupCts;

    /// <summary>The model to add, once the window closes with OK.</summary>
    public ModelOption? Result { get; private set; }

    public AddModelWindow(IReadOnlyCollection<ModelOption> existing)
    {
        InitializeComponent();
        _existingIds = existing.Select(m => m.Id).ToList();

        var suggestions = ModelCatalog.Defaults.Where(d => !_existingIds.Contains(d.Id)).ToList();
        SuggestionCombo.ItemsSource = suggestions;
        if (suggestions.Count == 0)
        {
            SuggestionCombo.Visibility = Visibility.Collapsed;
            NoSuggestionsText.Visibility = Visibility.Visible;
        }

        FormatCombo.ItemsSource = PromptFormats.All;
        FormatCombo.SelectedItem = PromptFormats.ChatMl;
        Closed += (_, _) => _lookupCts?.Cancel();
        UpdateSize();
    }

    // ---------------------------------------------------------------- suggestions

    private void SuggestionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SuggestionCombo.SelectedItem is not ModelOption s)
            return;

        _filling = true;
        RepoBox.Text = s.Model.Repo;
        SetFiles([new FileChoice(s.Model.FileName, s.Model.ApproxBytes)],
                 [new FileChoice(s.MmProj.FileName, s.MmProj.ApproxBytes)]);
        NameBox.Text = s.DisplayName;
        var format = PromptFormats.All.FirstOrDefault(f => f.Template == s.PromptTemplate) ?? PromptFormats.Custom;
        FormatCombo.SelectedItem = format;
        TemplateBox.Text = Escape(s.PromptTemplate);
        StopBox.Text = string.Join("|", s.AntiPrompts);
        ContextBox.Text = s.ContextSize.ToString();
        LookupStatus.Text = "Press Look up to choose other files from this repository.";
        _filling = false;
        _suggestion = s;
        UpdateSize();
    }

    // ---------------------------------------------------------------- repository lookup

    private void RepoBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            LookupButton_Click(sender, e);
        }
    }

    private async void LookupButton_Click(object sender, RoutedEventArgs e)
    {
        var repo = NormalizeRepo(RepoBox.Text);
        if (repo is null)
        {
            LookupStatus.Text = "Type the repository as owner/name, for example ggml-org/gemma-3-4b-it-GGUF.";
            return;
        }

        RepoBox.Text = repo;
        _lookupCts?.Cancel();
        _lookupCts = new CancellationTokenSource();
        LookupButton.IsEnabled = false;
        LookupStatus.Text = "Looking up files…";
        try
        {
            var files = await ModelDownloader.ListGgufFilesAsync(repo, _lookupCts.Token);
            var projectors = files.Where(f => IsProjector(f.Path)).Select(f => new FileChoice(f.Path, f.Size)).ToList();
            var models = files.Where(f => !IsProjector(f.Path)).Select(f => new FileChoice(f.Path, f.Size)).ToList();

            if (models.Count == 0 || projectors.Count == 0)
            {
                SetFiles(models, projectors);
                LookupStatus.Text = projectors.Count == 0
                    ? "This repository has no mmproj (vision projector) file, so it cannot describe images. Look for a repository that has one."
                    : "This repository has no language model GGUF file.";
                return;
            }

            _filling = true;
            SetFiles(models, projectors);
            ModelFileCombo.SelectedItem = PickPreferred(models, ["Q4_K_M", "Q8_0", "Q4_0"]);
            MmProjFileCombo.SelectedItem = PickPreferred(projectors, ["Q8_0", "f16", "F16", "BF16"]);
            if (_suggestion is null || _suggestion.Model.Repo != repo)
            {
                NameBox.Text = NameFromRepo(repo);
                FormatCombo.SelectedItem = PromptFormats.Guess(repo);
                ContextBox.Text = "4096";
            }
            _filling = false;

            LookupStatus.Text = $"Found {models.Count} model file(s) and {projectors.Count} projector file(s).";
            OnUserEdit();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LookupStatus.Text = ex is InvalidOperationException
                ? ex.Message
                : $"Could not reach Hugging Face: {ex.Message}";
        }
        finally
        {
            _filling = false;
            LookupButton.IsEnabled = true;
        }
    }

    private void SetFiles(List<FileChoice> models, List<FileChoice> projectors)
    {
        ModelFileCombo.ItemsSource = models;
        MmProjFileCombo.ItemsSource = projectors;
        ModelFileCombo.SelectedIndex = models.Count > 0 ? 0 : -1;
        MmProjFileCombo.SelectedIndex = projectors.Count > 0 ? 0 : -1;
    }

    private static bool IsProjector(string path) =>
        System.IO.Path.GetFileName(path).Contains("mmproj", StringComparison.OrdinalIgnoreCase);

    private static FileChoice PickPreferred(List<FileChoice> files, string[] preferred)
    {
        foreach (var tag in preferred)
        {
            var match = files.FirstOrDefault(f => f.Path.Contains(tag, StringComparison.Ordinal));
            if (match is not null)
                return match;
        }
        return files.OrderBy(f => f.Size).First();
    }

    /// <summary>Accepts "owner/name" or a huggingface.co link and returns "owner/name".</summary>
    private static string? NormalizeRepo(string text)
    {
        var t = text.Trim().Trim('"');
        var m = Regex.Match(t, @"^(?:https?://)?(?:www\.)?(?:huggingface\.co|hf\.co)/([^/\s]+/[^/\s?#]+)", RegexOptions.IgnoreCase);
        if (m.Success)
            t = m.Groups[1].Value;
        return Regex.IsMatch(t, @"^[\w.\-]+/[\w.\-]+$") ? t : null;
    }

    private static string NameFromRepo(string repo)
    {
        var name = repo[(repo.IndexOf('/') + 1)..];
        name = Regex.Replace(name, "[-_]GGUF$", "", RegexOptions.IgnoreCase);
        return name.Replace('-', ' ').Replace('_', ' ');
    }

    // ---------------------------------------------------------------- format and fields

    private void FormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FormatCombo.SelectedItem is not PromptFormat format || format == PromptFormats.Custom)
            return;
        bool wasFilling = _filling;
        _filling = true;
        TemplateBox.Text = Escape(format.Template);
        StopBox.Text = string.Join("|", format.AntiPrompts);
        _filling = wasFilling;
        OnUserEdit();
    }

    private void TemplateBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_filling)
            return;
        // Typing in the template means it is no longer one of the presets.
        if (FormatCombo.SelectedItem is PromptFormat f && f != PromptFormats.Custom && Escape(f.Template) != TemplateBox.Text)
        {
            _filling = true;
            FormatCombo.SelectedItem = PromptFormats.Custom;
            _filling = false;
        }
        OnUserEdit();
    }

    private void FileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => OnUserEdit();

    /// <summary>Any change made by the user means the fields no longer show an untouched suggestion.</summary>
    private void OnUserEdit()
    {
        if (!_filling && _suggestion is not null && !MatchesSuggestion(_suggestion))
            _suggestion = null;
        UpdateSize();
    }

    private bool MatchesSuggestion(ModelOption s) =>
        RepoBox.Text.Trim() == s.Model.Repo
        && (ModelFileCombo.SelectedItem as FileChoice)?.Path == s.Model.FileName
        && (MmProjFileCombo.SelectedItem as FileChoice)?.Path == s.MmProj.FileName
        && Unescape(TemplateBox.Text) == s.PromptTemplate;

    private void UpdateSize()
    {
        if (ModelFileCombo.SelectedItem is FileChoice m && MmProjFileCombo.SelectedItem is FileChoice p)
            SizeText.Text = $"Download size: about {(m.Size + p.Size) / 1_000_000_000.0:0.0} GB. " +
                            "Nothing is downloaded until you press Download model in the main window.";
        else
            SizeText.Text = "";
    }

    private static string Escape(string template) => template.Replace("\n", "\\n");
    private static string Unescape(string text) => text.Replace("\\n", "\n");

    // ---------------------------------------------------------------- add

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var repo = NormalizeRepo(RepoBox.Text);
        string? problem =
            repo is null ? "Enter the Hugging Face repository as owner/name." :
            ModelFileCombo.SelectedItem is not FileChoice ? "Press Look up and choose the language model file." :
            MmProjFileCombo.SelectedItem is not FileChoice ? "Choose the vision projector (mmproj) file." :
            string.IsNullOrWhiteSpace(NameBox.Text) ? "Give the model a name." :
            !TemplateBox.Text.Contains("{media}") || !TemplateBox.Text.Contains("{prompt}")
                ? "The template must contain both {media} and {prompt}." :
            !uint.TryParse(ContextBox.Text, out uint ctx) || ctx < 1024 || ctx > 131072
                ? "Context size must be a whole number between 1024 and 131072." :
            null;

        if (problem is not null)
        {
            MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var modelFile = (FileChoice)ModelFileCombo.SelectedItem;
        var projFile = (FileChoice)MmProjFileCombo.SelectedItem;
        var template = Unescape(TemplateBox.Text);
        var stops = StopBox.Text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var preset = FormatCombo.SelectedItem as PromptFormat;

        // An untouched suggestion keeps its built-in id, so files that are already on disk are reused.
        string id = _suggestion is not null && MatchesSuggestion(_suggestion)
            ? _suggestion.Id
            : UniqueId(repo!, modelFile.Path);

        Result = new ModelOption(
            id,
            NameBox.Text.Trim(),
            new ModelFile(repo!, modelFile.Path, modelFile.Size),
            new ModelFile(repo!, projFile.Path, projFile.Size),
            template,
            stops,
            uint.Parse(ContextBox.Text),
            preset is not null && preset.Template == template ? preset.Fallback : null);

        DialogResult = true;
    }

    private string UniqueId(string repo, string modelFile)
    {
        var raw = $"{repo[(repo.IndexOf('/') + 1)..]}-{System.IO.Path.GetFileNameWithoutExtension(modelFile)}";
        var slug = Regex.Replace(raw.ToLowerInvariant(), "[^a-z0-9.]+", "-").Trim('-');
        if (slug.Length > 60)
            slug = slug[..60].TrimEnd('-');
        var id = slug;
        for (int n = 2; _existingIds.Contains(id); n++)
            id = $"{slug}-{n}";
        return id;
    }
}
