using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;

namespace ImageDescriber;

/// <summary>
/// Wraps LLamaSharp's multimodal (mtmd) support: loads a GGUF vision-language model once and
/// produces a text description for each image handed to it.
/// </summary>
public sealed class Captioner : IDisposable
{
    private LLamaWeights? _model;
    private MtmdWeights? _vision;
    private ModelParams? _modelParams;
    private ModelOption? _option;
    private bool _useGpu;
    private string _mediaMarker = "<media>";

    public bool IsLoaded(ModelOption option, bool useGpu) =>
        _model is not null && _option?.Id == option.Id && _useGpu == useGpu;

    public bool IsLoadedId(string id) => _model is not null && _option?.Id == id;

    public async Task LoadAsync(ModelOption option, bool useGpu, CancellationToken ct)
    {
        if (IsLoaded(option, useGpu))
            return;

        Unload();

        var modelPath = ModelDownloader.PathFor(option, option.Model);
        var mmprojPath = ModelDownloader.PathFor(option, option.MmProj);

        var parameters = new ModelParams(modelPath)
        {
            ContextSize = option.ContextSize,
            // 99 = put every layer on the GPU. LLamaSharp uses the Vulkan library when the graphics driver
            // supports it and silently falls back to the CPU library otherwise.
            GpuLayerCount = useGpu ? 99 : 0,
        };

        var model = await LLamaWeights.LoadFromFileAsync(parameters, ct);

        var mtmdParams = MtmdContextParams.Default();
        mtmdParams.UseGpu = useGpu;

        MtmdWeights vision;
        try
        {
            vision = await MtmdWeights.LoadFromFileAsync(mmprojPath, model, mtmdParams, ct);
        }
        catch
        {
            model.Dispose();
            throw;
        }

        if (!vision.SupportsVision)
        {
            vision.Dispose();
            model.Dispose();
            throw new InvalidOperationException("This model file does not support image input.");
        }

        _modelParams = parameters;
        _model = model;
        _vision = vision;
        _option = option;
        _useGpu = useGpu;
        _mediaMarker = mtmdParams.MediaMarker ?? NativeApi.MtmdDefaultMarker() ?? "<media>";
    }

    /// <summary>
    /// Describes one JPEG image. Text is streamed to <paramref name="tokens"/> as it is generated;
    /// the full text is returned at the end. If a model answers with nothing, the same request is retried
    /// once with the model's fallback prompt format (when it has one) before an error is raised.
    /// </summary>
    public Task<string> DescribeAsync(byte[] jpeg, string instruction, IProgress<string> tokens, CancellationToken ct)
    {
        if (_model is null || _vision is null || _modelParams is null || _option is null)
            throw new InvalidOperationException("Load a model first.");

        var model = _model;
        var vision = _vision;
        var parameters = _modelParams;
        var option = _option;
        var marker = _mediaMarker;
        bool useGpu = _useGpu;

        // Run on a worker thread: token generation is CPU/GPU-heavy and must not block the UI.
        return Task.Run(async () =>
        {
            DiagnosticLog.Write($"model={option.Id} gpu={useGpu} context={option.ContextSize} image={jpeg.Length} bytes");

            var templates = new List<string> { option.PromptTemplate };
            if (option.FallbackPromptTemplate is not null)
                templates.Add(option.FallbackPromptTemplate);

            for (int attempt = 0; attempt < templates.Count; attempt++)
            {
                ct.ThrowIfCancellationRequested();

                string raw = await RunOnceAsync(model, vision, parameters, option, templates[attempt],
                    marker, jpeg, instruction, tokens, attempt + 1, ct);
                string text = Clean(raw, option);

                DiagnosticLog.Write($"attempt {attempt + 1}: raw {raw.Length} chars, cleaned {text.Length} chars");
                if (text.Length > 0)
                    return text;
            }

            throw new InvalidOperationException(
                "The model returned no text, even after retrying with an alternative prompt format.\n\n" +
                $"A log of this run was written to:\n{DiagnosticLog.FilePath}");
        }, ct);
    }

    private static async Task<string> RunOnceAsync(
        LLamaWeights model, MtmdWeights vision, ModelParams parameters, ModelOption option,
        string template, string marker, byte[] jpeg, string instruction,
        IProgress<string> tokens, int attempt, CancellationToken ct)
    {
        // A fresh context per attempt keeps every description independent of the previous one.
        using var context = model.CreateContext(parameters);
        var executor = new InteractiveExecutor(context, vision);

        vision.ClearMedia();
        using var embed = vision.LoadMedia(jpeg);
        try
        {
            executor.Embeds.Clear();
            executor.Embeds.Add(embed);

            var prompt = template
                .Replace("{media}", marker, StringComparison.Ordinal)
                .Replace("{prompt}", instruction, StringComparison.Ordinal);
            DiagnosticLog.Write($"attempt {attempt} prompt: {DiagnosticLog.Escape(prompt)}");

            var inferenceParams = new InferenceParams
            {
                SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0.2f },
                AntiPrompts = option.AntiPrompts.ToList(),
                MaxTokens = 512,
            };

            var result = new StringBuilder();
            await foreach (var piece in executor.InferAsync(prompt, inferenceParams, ct))
            {
                result.Append(piece);
                tokens.Report(piece);
            }

            DiagnosticLog.Write($"attempt {attempt} raw output: {DiagnosticLog.Escape(result.ToString())}");
            return result.ToString();
        }
        finally
        {
            vision.ClearMedia();
        }
    }

    private static string Clean(string text, ModelOption option)
    {
        foreach (var stop in option.AntiPrompts)
        {
            int index = text.IndexOf(stop, StringComparison.Ordinal);
            if (index >= 0)
                text = text[..index];
        }
        // Some models emit stray control characters (Gemma 3 starts with a NUL and ends lines with \r).
        text = new string(text.Where(c => c == '\n' || !char.IsControl(c)).ToArray()).Trim();
        // Small SmolVLM models sometimes repeat the role label before answering.
        if (text.StartsWith("Assistant:", StringComparison.OrdinalIgnoreCase))
            text = text["Assistant:".Length..].TrimStart();
        return text;
    }

    public void Unload()
    {
        _vision?.Dispose();
        _model?.Dispose();
        _vision = null;
        _model = null;
        _modelParams = null;
        _option = null;
    }

    public void Dispose() => Unload();
}
