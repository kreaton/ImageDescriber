using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace ImageDescriber;

/// <summary>Progress of the whole model download (all files together).</summary>
public readonly record struct DownloadProgress(string FileName, long BytesDone, long BytesTotal);

/// <summary>
/// Downloads model files from Hugging Face into %LOCALAPPDATA%\ImageDescriberData\models.
/// Downloads are resumable: data goes to "*.part" and is renamed once complete.
/// </summary>
public sealed class ModelDownloader
{
    private static readonly HttpClient Http = CreateClient();

    public static string ModelsRoot { get; } = Path.Combine(AppPaths.Root, "models");

    public static string FolderFor(ModelOption option) => Path.Combine(ModelsRoot, option.Id);

    public static string PathFor(ModelOption option, ModelFile file) =>
        Path.Combine(ModelsRoot, option.Id, file.FileName);

    public static bool IsDownloaded(ModelOption option) =>
        File.Exists(PathFor(option, option.Model)) && File.Exists(PathFor(option, option.MmProj));

    /// <summary>Bytes of this model's folder on disk (including unfinished downloads).</summary>
    public static long BytesOnDisk(ModelOption option)
    {
        var folder = FolderFor(option);
        return Directory.Exists(folder)
            ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0;
    }

    /// <summary>Deletes the model's folder with everything in it.</summary>
    public static void DeleteFiles(ModelOption option)
    {
        var folder = FolderFor(option);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    /// <summary>A file in a Hugging Face repository, as listed by its API.</summary>
    public sealed record RepoFile(string Path, long Size);

    /// <summary>Lists the .gguf files of a Hugging Face model repository (for example "ggml-org/gemma-3-4b-it-GGUF").</summary>
    public static async Task<List<RepoFile>> ListGgufFilesAsync(string repo, CancellationToken ct)
    {
        var url = $"https://huggingface.co/api/models/{repo}/tree/main?recursive=true";
        using var response = await Http.GetAsync(url, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
            throw new InvalidOperationException(
                $"No public Hugging Face repository called \"{repo}\" was found. Check the spelling (owner/name).");
        response.EnsureSuccessStatusCode();

        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var files = new List<RepoFile>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.GetProperty("type").GetString() != "file")
                continue;
            var path = item.GetProperty("path").GetString() ?? "";
            if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
                continue;
            long size = item.TryGetProperty("lfs", out var lfs) && lfs.TryGetProperty("size", out var lfsSize)
                ? lfsSize.GetInt64()
                : item.GetProperty("size").GetInt64();
            files.Add(new RepoFile(path, size));
        }
        return files;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            ConnectTimeout = TimeSpan.FromSeconds(30),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan, // large files; we rely on the cancellation token
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ImageDescriber", "1.0"));
        return client;
    }

    public async Task DownloadAsync(ModelOption option, IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(FolderFor(option));

        long grandTotal = option.TotalBytes;
        long completedBefore = 0;

        foreach (var file in new[] { option.Model, option.MmProj })
        {
            var finalPath = PathFor(option, file);
            if (File.Exists(finalPath))
            {
                completedBefore += new FileInfo(finalPath).Length;
                progress.Report(new DownloadProgress(file.FileName, completedBefore, grandTotal));
                continue;
            }

            long size = await DownloadFileAsync(file, finalPath, completedBefore, grandTotal, progress, ct);
            completedBefore += size;
        }
    }

    private static async Task<long> DownloadFileAsync(
        ModelFile file, string finalPath, long offsetInTotal, long grandTotal,
        IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        var partPath = finalPath + ".part";
        long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;

        using var request = new HttpRequestMessage(HttpMethod.Get, file.Url);
        if (existing > 0)
            request.Headers.Range = new RangeHeaderValue(existing, null);

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // The .part file is already complete (or stale). Restart from scratch to be safe.
            File.Delete(partPath);
            existing = 0;
            using var retry = new HttpRequestMessage(HttpMethod.Get, file.Url);
            using var retryResponse = await Http.SendAsync(retry, HttpCompletionOption.ResponseHeadersRead, ct);
            return await WriteAsync(retryResponse, partPath, finalPath, 0, file, offsetInTotal, grandTotal, progress, ct);
        }

        response.EnsureSuccessStatusCode();

        // 206 = server honoured the range; 200 = it did not, so start the file over.
        if (response.StatusCode != HttpStatusCode.PartialContent)
            existing = 0;

        return await WriteAsync(response, partPath, finalPath, existing, file, offsetInTotal, grandTotal, progress, ct);
    }

    private static async Task<long> WriteAsync(
        HttpResponseMessage response, string partPath, string finalPath, long existing,
        ModelFile file, long offsetInTotal, long grandTotal,
        IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();

        long? contentLength = response.Content.Headers.ContentLength;
        long expectedSize = contentLength.HasValue ? existing + contentLength.Value : -1;

        var mode = existing > 0 ? FileMode.Append : FileMode.Create;
        long written = existing;

        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = new FileStream(partPath, mode, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            var lastReport = DateTime.UtcNow;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;

                var now = DateTime.UtcNow;
                if ((now - lastReport).TotalMilliseconds >= 150)
                {
                    lastReport = now;
                    progress.Report(new DownloadProgress(file.FileName, offsetInTotal + written, grandTotal));
                }
            }
        }

        if (expectedSize >= 0 && written != expectedSize)
            throw new IOException($"Download of {file.FileName} ended early ({written} of {expectedSize} bytes). Try again to resume.");

        File.Move(partPath, finalPath, overwrite: true);
        progress.Report(new DownloadProgress(file.FileName, offsetInTotal + written, grandTotal));
        return written;
    }
}
