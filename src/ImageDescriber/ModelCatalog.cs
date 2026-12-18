using System.Text.Json.Serialization;

namespace ImageDescriber;

/// <summary>One file to download from a Hugging Face repository.</summary>
public sealed record ModelFile(string Repo, string FileName, long ApproxBytes)
{
    [JsonIgnore]
    public string Url => $"https://huggingface.co/{Repo}/resolve/main/{string.Join("/", FileName.Split('/').Select(Uri.EscapeDataString))}";
}

/// <summary>
/// A vision-language model in GGUF format: the language model plus its "mmproj" vision projector.
/// </summary>
/// <param name="PromptTemplate">
/// Chat format for a single user turn. {media} is replaced by llama.cpp's media marker,
/// {prompt} by the instruction text.
/// </param>
public sealed record ModelOption(
    string Id,
    string DisplayName,
    ModelFile Model,
    ModelFile MmProj,
    string PromptTemplate,
    string[] AntiPrompts,
    uint ContextSize = 4096,
    string? FallbackPromptTemplate = null)
{
    [JsonIgnore]
    public long TotalBytes => Model.ApproxBytes + MmProj.ApproxBytes;

    public override string ToString() => $"{DisplayName}  (~{TotalBytes / 1_000_000_000.0:0.0} GB)";
}

/// <summary>A known chat format, offered when adding a model.</summary>
public sealed record PromptFormat(string Name, string Template, string[] AntiPrompts, string? Fallback = null)
{
    public override string ToString() => Name;
}

public static class PromptFormats
{
    public static readonly PromptFormat ChatMl = new(
        "ChatML (Qwen-VL, LFM2-VL, InternVL)",
        "<|im_start|>user\n{media}{prompt}<|im_end|>\n<|im_start|>assistant\n",
        ["<|im_end|>"]);

    public static readonly PromptFormat SmolVlm = new(
        "SmolVLM",
        "<|im_start|>User:{media}{prompt}<end_of_utterance>\nAssistant:",
        ["<end_of_utterance>"],
        "<|im_start|>User: {media}{prompt}<end_of_utterance>\nAssistant:");

    public static readonly PromptFormat Gemma = new(
        "Gemma 3",
        "<start_of_turn>user\n{media}{prompt}<end_of_turn>\n<start_of_turn>model\n",
        ["<end_of_turn>"]);

    public static readonly PromptFormat Custom = new("Custom (edit below)", "", []);

    public static readonly IReadOnlyList<PromptFormat> All = [ChatMl, SmolVlm, Gemma, Custom];

    /// <summary>Guesses the chat format from the repository or file name.</summary>
    public static PromptFormat Guess(string name)
    {
        if (name.Contains("gemma", StringComparison.OrdinalIgnoreCase)) return Gemma;
        if (name.Contains("smolvlm", StringComparison.OrdinalIgnoreCase)) return SmolVlm;
        return ChatMl;
    }
}

/// <summary>
/// The models the app starts with. The list the user sees is stored in models.json (see <see cref="ModelStore"/>),
/// so these can be removed and added back from the "Add model" window.
/// </summary>
public static class ModelCatalog
{
    private static ModelOption Make(string id, string name, string repo, string model, long modelBytes,
        string mmproj, long mmprojBytes, PromptFormat format, uint context = 4096) =>
        new(id, name,
            new ModelFile(repo, model, modelBytes),
            new ModelFile(repo, mmproj, mmprojBytes),
            format.Template, format.AntiPrompts, context, format.Fallback);

    // Chosen for a PC with about 16 to 32 GB of RAM and integrated graphics (for example Radeon 780M).
    public static readonly IReadOnlyList<ModelOption> Defaults =
    [
        Make("qwen3-vl-2b", "Qwen3-VL 2B Instruct (good quality, fast)",
            "ggml-org/Qwen3-VL-2B-Instruct-GGUF",
            "Qwen3-VL-2B-Instruct-Q8_0.gguf", 1_834_427_296,
            "mmproj-Qwen3-VL-2B-Instruct-Q8_0.gguf", 445_053_056, PromptFormats.ChatMl),

        Make("qwen3-vl-4b", "Qwen3-VL 4B Instruct (best quality)",
            "Qwen/Qwen3-VL-4B-Instruct-GGUF",
            "Qwen3VL-4B-Instruct-Q4_K_M.gguf", 2_497_281_664,
            "mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf", 453_974_304, PromptFormats.ChatMl),

        Make("gemma3-4b", "Gemma 3 4B (natural wording, slower)",
            "ggml-org/gemma-3-4b-it-GGUF",
            "gemma-3-4b-it-Q4_K_M.gguf", 2_489_757_856,
            "mmproj-model-f16.gguf", 851_251_104, PromptFormats.Gemma),

        // Tested and left out (both can still be added with Add…):
        // LFM2-VL 1.6B (LiquidAI/LFM2-VL-1.6B-GGUF) is left out: with LLamaSharp 0.30.0 it answered text
        // questions correctly but described real photos with garbled, mixed-language text, on GPU and CPU.

        // SmolVLM2 2.2B (ggml-org/SmolVLM2-2.2B-Instruct-GGUF) is left out: with LLamaSharp 0.30.0 it ends its
        // answer at the first token whenever an image is attached (Q4_K_M and Q8_0, Q8_0 and f16 projector).

        Make("smolvlm2-500m", "SmolVLM2 500M Instruct (tiny)",
            "ggml-org/SmolVLM2-500M-Video-Instruct-GGUF",
            "SmolVLM2-500M-Video-Instruct-Q8_0.gguf", 436_808_704,
            "mmproj-SmolVLM2-500M-Video-Instruct-Q8_0.gguf", 108_785_184, PromptFormats.SmolVlm),
    ];
}
