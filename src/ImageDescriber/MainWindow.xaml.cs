using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ImageDescriber;

public partial class MainWindow : Window
{
    private readonly Captioner _captioner = new();
    private readonly ObservableCollection<ModelOption> _models;
    private readonly AppSettings _settings = AppSettings.Load();
    private bool _restoring;
    private byte[]? _jpeg;
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _describeCts;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Image Describer {BuildInfo.Display}";

        _models = new ObservableCollection<ModelOption>(LoadModels());
        _restoring = true;
        ModelCombo.ItemsSource = _models;
        ModelCombo.SelectedItem = _models.FirstOrDefault(m => m.Id == _settings.SelectedModelId) ?? _models.FirstOrDefault();
        UseGpuCheck.IsChecked = _settings.UseGpu;
        AutoDescribeCheck.IsChecked = _settings.AutoDescribe;
        if (_settings.RecentPrompts.Count > 0)
            PromptBox.Text = _settings.RecentPrompts[0];
        RefreshRecentPrompts();
        _restoring = false;
        RefreshModelStatus();

        UseGpuCheck.Checked += (_, _) => SaveSelection();
        UseGpuCheck.Unchecked += (_, _) => SaveSelection();
        AutoDescribeCheck.Checked += (_, _) => SaveSelection();
        AutoDescribeCheck.Unchecked += (_, _) => SaveSelection();
        PreviewKeyDown += Window_PreviewKeyDown;
        Closed += (_, _) =>
        {
            _downloadCts?.Cancel();
            _describeCts?.Cancel();
            _captioner.Dispose();
        };
    }

    private ModelOption? SelectedModel => ModelCombo.SelectedItem as ModelOption;

    private static List<ModelOption> LoadModels()
    {
        try
        {
            return ModelStore.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ModelCatalog.Defaults.ToList(); // cannot write models.json: work with the defaults
        }
    }

    private void SaveModels()
    {
        try
        {
            ModelStore.Save(_models);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Could not save the model list:\n\n{ex.Message}", Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveSelection()
    {
        if (_restoring)
            return;
        _settings.SelectedModelId = SelectedModel?.Id;
        _settings.UseGpu = UseGpuCheck.IsChecked == true;
        _settings.AutoDescribe = AutoDescribeCheck.IsChecked == true;
        _settings.Save();
    }

    // ---------------------------------------------------------------- model selection / download

    private void ModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshModelStatus();
        SaveSelection();
    }

    private void RefreshModelStatus()
    {
        RemoveModelButton.IsEnabled = !_busy && SelectedModel is not null;
        AddModelButton.IsEnabled = !_busy;

        if (ModelCombo.SelectedItem is not ModelOption option)
        {
            DownloadButton.IsEnabled = false;
            DownloadButton.Content = "Download model";
            ModelStatusText.Text = _models.Count == 0
                ? "No models in the list. Press Add… to add one."
                : "Choose a model.";
            return;
        }

        bool ready = ModelDownloader.IsDownloaded(option);
        DownloadButton.IsEnabled = !ready && !_busy;
        DownloadButton.Content = ready ? "Downloaded" : "Download model";
        ModelStatusText.Text = ready
            ? $"Ready. Stored in {Path.Combine(ModelDownloader.ModelsRoot, option.Id)}"
            : $"Not downloaded yet. Download size is about {option.TotalBytes / 1_000_000_000.0:0.0} GB, one time only.";
    }

    private async void DownloadButton_Click(object sender, RoutedEventArgs e) => await EnsureDownloadedAsync();

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();

    /// <summary>Downloads the selected model if needed. Returns true when the files are on disk.</summary>
    private async Task<bool> EnsureDownloadedAsync()
    {
        if (SelectedModel is not ModelOption option)
            return false;
        if (ModelDownloader.IsDownloaded(option))
            return true;

        SetBusy(true);
        CancelDownloadButton.Visibility = Visibility.Visible;
        DownloadBar.Visibility = Visibility.Visible;
        DownloadBar.Value = 0;
        _downloadCts = new CancellationTokenSource();

        var progress = new Progress<DownloadProgress>(p =>
        {
            double pct = p.BytesTotal > 0 ? Math.Min(100.0, 100.0 * p.BytesDone / p.BytesTotal) : 0;
            DownloadBar.Value = pct;
            ModelStatusText.Text =
                $"Downloading {p.FileName}: {p.BytesDone / 1_000_000.0:0} of about {p.BytesTotal / 1_000_000.0:0} MB ({pct:0}%)";
        });

        try
        {
            await new ModelDownloader().DownloadAsync(option, progress, _downloadCts.Token);
            StatusText.Text = "Model downloaded.";
            return true;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Download cancelled. Click Download again to resume.";
            return false;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Download failed:\n\n{ex.Message}\n\nClick Download again to resume.",
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            StatusText.Text = "Download failed.";
            return false;
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadBar.Visibility = Visibility.Collapsed;
            CancelDownloadButton.Visibility = Visibility.Collapsed;
            SetBusy(false);
            RefreshModelStatus();
        }
    }

    // ---------------------------------------------------------------- add / remove models

    private void AddModelButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AddModelWindow(_models) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not ModelOption added)
            return;

        _models.Add(added);
        SaveModels();
        ModelCombo.SelectedItem = added;
        StatusText.Text = ModelDownloader.IsDownloaded(added)
            ? $"Added {added.DisplayName}. Its files were already on disk."
            : $"Added {added.DisplayName}. Press Download model to fetch it.";
    }

    private void RemoveModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedModel is not ModelOption option)
            return;

        long onDisk = ModelDownloader.BytesOnDisk(option);
        MessageBoxResult answer;
        if (onDisk > 0)
        {
            answer = MessageBox.Show(this,
                $"Remove \"{option.DisplayName}\" from the list?\n\n" +
                $"Its files use {onDisk / 1_000_000_000.0:0.0} GB in\n{ModelDownloader.FolderFor(option)}\n\n" +
                "Yes: remove it and delete the files (they cannot be recovered, only downloaded again).\n" +
                "No: remove it from the list but keep the files.\n" +
                "Cancel: keep everything.",
                Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (answer == MessageBoxResult.Cancel)
                return;
        }
        else
        {
            if (MessageBox.Show(this, $"Remove \"{option.DisplayName}\" from the list?", Title,
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                return;
            answer = MessageBoxResult.No;
        }

        if (_captioner.IsLoadedId(option.Id))
            _captioner.Unload();

        if (answer == MessageBoxResult.Yes)
        {
            try
            {
                ModelDownloader.DeleteFiles(option);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Could not delete all files:\n\n{ex.Message}\n\nThe model was still removed from the list.",
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        int index = ModelCombo.SelectedIndex;
        _models.Remove(option);
        SaveModels();
        ModelCombo.SelectedIndex = _models.Count == 0 ? -1 : Math.Min(index, _models.Count - 1);
        RefreshModelStatus();
        StatusText.Text = answer == MessageBoxResult.Yes
            ? $"Removed {option.DisplayName} and deleted its files."
            : $"Removed {option.DisplayName}. Add it again with Add… (its files are kept).";
    }

    // ---------------------------------------------------------------- recent prompts

    private void RefreshRecentPrompts()
    {
        RecentPromptsCombo.SelectionChanged -= RecentPromptsCombo_SelectionChanged;
        RecentPromptsCombo.ItemsSource = null;
        RecentPromptsCombo.ItemsSource = _settings.RecentPrompts.ToList();
        RecentPromptsCombo.SelectedIndex = -1;
        RecentPromptsCombo.SelectionChanged += RecentPromptsCombo_SelectionChanged;
        RecentPromptsCombo.IsEnabled = !_busy && _settings.RecentPrompts.Count > 0;
        RecentHint.Text = _settings.RecentPrompts.Count > 0
            ? $"Recent instructions: {_settings.RecentPrompts.Count} of {AppSettings.MaxRecentPrompts} kept."
            : "Instructions you use are kept in the list above (last 10).";
    }

    private void RecentPromptsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RecentPromptsCombo.SelectedItem is string prompt)
        {
            PromptBox.Text = prompt;
            PromptBox.Focus();
            PromptBox.CaretIndex = PromptBox.Text.Length;
        }
    }

    // ---------------------------------------------------------------- image selection

    private async void ChooseImageButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an image",
            Filter = "Images (*.jpg;*.jpeg;*.heic;*.heif)|*.jpg;*.jpeg;*.heic;*.heif|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
            await LoadImageAsync(dialog.FileName);
    }

    private async void ImagePathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        if (_busy)
            return;

        var path = ParsePath(ImagePathBox.Text);
        if (path is null)
        {
            StatusText.Text = "That is not an existing .jpg, .jpeg, .heic or .heif file.";
            return;
        }
        await LoadImageAsync(path);
    }

    // ---- drag and drop: files from Explorer, or text / links such as C:\pics\a.heic or file:///C:/pics/a.heic

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        bool acceptable = !_busy && ExtractImagePath(e.Data) is not null;
        e.Effects = acceptable ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true; // stop text boxes from reacting to the drag
        HighlightDropZone(acceptable);
    }

    private void Window_PreviewDragLeave(object sender, DragEventArgs e)
    {
        HighlightDropZone(false);
        e.Handled = true;
    }

    private async void Window_PreviewDrop(object sender, DragEventArgs e)
    {
        HighlightDropZone(false);
        e.Handled = true;

        if (_busy)
        {
            StatusText.Text = "Please wait until the current task has finished.";
            return;
        }

        var path = ExtractImagePath(e.Data);
        if (path is null)
        {
            bool webLink = e.Data.GetDataPresent(DataFormats.UnicodeText)
                && e.Data.GetData(DataFormats.UnicodeText) is string text
                && text.TrimStart().StartsWith("http", StringComparison.OrdinalIgnoreCase);

            StatusText.Text = webLink
                ? "Web links are not supported. Save the picture to disk first, then drop that file."
                : "No existing .jpg, .jpeg, .heic or .heif file found in what was dropped.";
            return;
        }

        await LoadImageAsync(path);
    }

    private void HighlightDropZone(bool on)
    {
        DropZone.BorderBrush = on ? Brushes.DodgerBlue : Brushes.LightGray;
        DropZone.BorderThickness = new Thickness(on ? 3 : 1);
    }

    private static string? ExtractImagePath(IDataObject data)
    {
        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
            {
                var match = files.FirstOrDefault(ImageLoader.IsSupported);
                if (match is not null)
                    return match;
            }

            foreach (var format in new[] { DataFormats.UnicodeText, DataFormats.Text })
            {
                if (data.GetDataPresent(format) && data.GetData(format) is string text)
                {
                    var path = ParsePath(text);
                    if (path is not null)
                        return path;
                }
            }
        }
        catch (Exception)
        {
            // Some drag sources throw while the data is being read; treat that as "nothing usable".
        }
        return null;
    }

    /// <summary>Accepts a plain path, a quoted path or a file:// link and returns it if it is an existing image.</summary>
    private static string? ParsePath(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var firstLine = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        if (firstLine is null)
            return null;

        var candidate = firstLine.Trim('"', '\'', ' ');

        if (candidate.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            candidate = uri.LocalPath;
        }

        return ImageLoader.IsSupported(candidate) && File.Exists(candidate) ? candidate : null;
    }

    private async Task<bool> LoadImageAsync(string path)
    {
        StatusText.Text = "Reading image…";
        try
        {
            var loaded = await Task.Run(() => ImageLoader.Load(path));
            _jpeg = loaded.Jpeg;
            var bitmap = ImageLoader.ToBitmapImage(loaded.Jpeg);
            PreviewImage.Source = bitmap;
            DropHint.Visibility = Visibility.Collapsed;
            ImagePathBox.Text = path;
            ResultBox.Clear();
            ShowQuality(ImageQuality.Analyze(bitmap, loaded.Warnings));
            StatusText.Text = "Image ready.";

            if (AutoDescribeCheck.IsChecked == true && !_busy)
            {
                if (SelectedModel is ModelOption m && ModelDownloader.IsDownloaded(m))
                    await DescribeAsync();
                else
                    StatusText.Text = "Image ready. Download the selected model to describe pictures automatically.";
            }
            return true;
        }
        catch (Exception ex)
        {
            _jpeg = null;
            PreviewImage.Source = null;
            DropHint.Visibility = Visibility.Visible;
            QualityText.Inlines.Clear();
            StatusText.Text = "Could not read that image.";
            MessageBox.Show(this, $"Could not read the image:\n\n{ex.Message}", Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>Shows the quality check. Problems are shown in bold red, each with an exclamation mark.</summary>
    private void ShowQuality(QualityReport report)
    {
        QualityText.Inlines.Clear();
        var problems = report.Problems;
        if (problems.Count == 0)
        {
            QualityText.Inlines.Add(new System.Windows.Documents.Run("Quality check: no obvious problems."));
        }
        else
        {
            var red = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
            QualityText.Inlines.Add(new System.Windows.Documents.Run("Quality check:"));
            foreach (var problem in problems)
            {
                QualityText.Inlines.Add(new System.Windows.Documents.LineBreak());
                QualityText.Inlines.Add(new System.Windows.Documents.Run("! " + problem)
                {
                    Foreground = red,
                    FontWeight = FontWeights.Bold,
                });
            }
        }
        QualityText.Inlines.Add(new System.Windows.Documents.LineBreak());
        QualityText.Inlines.Add(new System.Windows.Documents.Run(report.Measurements) { Foreground = Brushes.Gray });
    }

    // ---------------------------------------------------------------- describe

    private async void DescribeButton_Click(object sender, RoutedEventArgs e) => await DescribeAsync();

    /// <summary>
    /// Enter starts a description from anywhere in the window. Exceptions: in the image path box Enter loads
    /// the path, in an open drop-down it picks the item, and Shift+Enter in the instruction box adds a new line.
    /// </summary>
    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
            return;

        var focused = Keyboard.FocusedElement as DependencyObject;
        if (focused == ImagePathBox)
            return;
        if (focused is ComboBoxItem || (focused is ComboBox { IsDropDownOpen: true }))
            return;
        if (focused == PromptBox && Keyboard.Modifiers == ModifierKeys.Shift)
            return; // new line in the instruction
        if (Keyboard.Modifiers != ModifierKeys.None)
            return;
        if (focused is Button)
            return; // Enter on a focused button presses that button

        e.Handled = true;
        if (_busy)
        {
            StatusText.Text = "Please wait until the current task has finished.";
            return;
        }
        await DescribeAsync();
    }

    private async Task DescribeAsync()
    {
        if (_jpeg is null)
        {
            StatusText.Text = "Choose an image first.";
            return;
        }

        if (SelectedModel is not ModelOption option)
        {
            StatusText.Text = "Add a model first (Add… button).";
            return;
        }

        string instruction = PromptBox.Text.Trim();
        if (instruction.Length == 0)
        {
            StatusText.Text = "Type an instruction first, or pick a recent one.";
            return;
        }

        if (!ModelDownloader.IsDownloaded(option))
        {
            var answer = MessageBox.Show(this,
                $"The model \"{option.DisplayName}\" has not been downloaded yet " +
                $"(about {option.TotalBytes / 1_000_000_000.0:0.0} GB). Download it now?",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes || !await EnsureDownloadedAsync())
                return;
        }

        bool useGpu = UseGpuCheck.IsChecked == true;

        SetBusy(true);
        StopButton.IsEnabled = true;
        _describeCts = new CancellationTokenSource();
        var ct = _describeCts.Token;

        DiagnosticLog.Begin($"describe requested: model={option.Id} gpu={useGpu}");

        _settings.Remember(instruction);
        _settings.Save();
        RefreshRecentPrompts();

        try
        {
            if (!_captioner.IsLoaded(option, useGpu))
            {
                StatusText.Text = useGpu
                    ? "Loading model onto the graphics card (first time takes a few seconds)…"
                    : "Loading model into memory (first time takes a few seconds)…";
                await _captioner.LoadAsync(option, useGpu, ct);
            }

            ResultBox.Clear();
            StatusText.Text = "Looking at the image…";

            var tokens = new Progress<string>(piece =>
            {
                ResultBox.AppendText(piece);
                ResultBox.ScrollToEnd();
            });

            var started = DateTime.UtcNow;
            string text = await _captioner.DescribeAsync(_jpeg, instruction, tokens, ct);
            ResultBox.Text = text;
            StatusText.Text = $"Done in {(DateTime.UtcNow - started).TotalSeconds:0.#} s.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Stopped.";
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("ERROR: " + ex);
            StatusText.Text = "Something went wrong.";
            ResultBox.Clear();

            string hint = useGpu
                ? "\n\nIf this keeps happening, untick \"Use the graphics card\" and try again."
                : "";
            string details = ex is InvalidOperationException ? "" : $"\n\nDetails were written to:\n{DiagnosticLog.FilePath}";
            MessageBox.Show(this, $"Could not generate a description:\n\n{ex.Message}{details}{hint}", Title,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _describeCts?.Dispose();
            _describeCts = null;
            StopButton.IsEnabled = false;
            SetBusy(false);
        }
    }

    private void AboutButton_Click(object sender, RoutedEventArgs e) =>
        new AboutWindow { Owner = this }.ShowDialog();

    private void StopButton_Click(object sender, RoutedEventArgs e) => _describeCts?.Cancel();

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ResultBox.Text))
        {
            Clipboard.SetText(ResultBox.Text);
            StatusText.Text = "Copied to clipboard.";
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ModelCombo.IsEnabled = !busy;
        UseGpuCheck.IsEnabled = !busy;
        AutoDescribeCheck.IsEnabled = !busy;
        ChooseImageButton.IsEnabled = !busy;
        ImagePathBox.IsEnabled = !busy;
        DescribeButton.IsEnabled = !busy;
        PromptBox.IsEnabled = !busy;
        RecentPromptsCombo.IsEnabled = !busy && _settings.RecentPrompts.Count > 0;
        if (busy)
        {
            DownloadButton.IsEnabled = false;
            AddModelButton.IsEnabled = false;
            RemoveModelButton.IsEnabled = false;
        }
        else
            RefreshModelStatus();
    }
}
