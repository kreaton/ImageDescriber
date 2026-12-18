# Third-party notices

**Image Describer** is © 2026 Per Hejndorf and is licensed under the [MIT License](LICENSE), except where stated below. This file lists the third-party components it uses, each under its own licence. Licence texts and copyright notices are kept by the upstream projects at the *Source* links; where a licence requires its notice to travel with binaries, the upstream package already carries it.

_Last reviewed: 2026-12-18. Versions are the ones resolved in this repository at that date; Dependabot keeps them current, so check the project file for the exact version of a given release._

## Libraries included in the application

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| LLamaSharp | 0.30.0 | MIT | [NuGet](https://www.nuget.org/packages/LLamaSharp/0.30.0) · [source](https://github.com/SciSharp/LLamaSharp) | No |
| LLamaSharp.Backend.Vulkan.Windows (includes llama.cpp / ggml native libraries, MIT) | 0.30.0 | MIT | [NuGet](https://www.nuget.org/packages/LLamaSharp.Backend.Vulkan.Windows/0.30.0) · [llama.cpp](https://github.com/ggml-org/llama.cpp) | No |
| LLamaSharp.Backend.Cpu (includes llama.cpp / ggml native libraries, MIT) | 0.30.0 | MIT | [NuGet](https://www.nuget.org/packages/LLamaSharp.Backend.Cpu/0.30.0) · [llama.cpp](https://github.com/ggml-org/llama.cpp) | No |
| Magick.NET-Q8-AnyCPU (includes ImageMagick and its delegate libraries, such as libheif and libde265) | 15.1.2 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/Magick.NET-Q8-AnyCPU/15.1.2) · [source](https://github.com/dlemstra/Magick.NET) · [ImageMagick License](https://imagemagick.org/script/license.php) | No |
| Velopack | 1.3.39-g8d2844f | MIT | [NuGet](https://www.nuget.org/packages/Velopack/1.3.39-g8d2844f) · [source](https://github.com/velopack/velopack) | No |

<details>
<summary>Indirect (transitive) dependencies — 10 packages</summary>

These packages are pulled in by the libraries above and are shipped with the application. All are used unmodified.

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| CommunityToolkit.HighPerformance | 8.4.2 | MIT | [NuGet](https://www.nuget.org/packages/CommunityToolkit.HighPerformance/8.4.2) · [source](https://github.com/CommunityToolkit/dotnet) | No |
| Magick.NET.Core | 15.1.2 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/Magick.NET.Core/15.1.2) | No |
| Microsoft.Bcl.AsyncInterfaces | 10.0.13 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Bcl.AsyncInterfaces/10.0.13) · [source](https://github.com/dotnet/runtime) | No |
| Microsoft.Bcl.Memory | 10.0.13 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Bcl.Memory/10.0.13) · [source](https://github.com/dotnet/runtime) | No |
| Microsoft.Extensions.AI.Abstractions | 10.11.0 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.AI.Abstractions/10.11.0) · [source](https://github.com/dotnet/extensions) | No |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.13 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.13) · [source](https://github.com/dotnet/runtime) | No |
| Microsoft.Extensions.Logging.Abstractions | 10.0.13 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/10.0.13) · [source](https://github.com/dotnet/runtime) | No |
| System.Interactive.Async | 7.0.1 | MIT | [NuGet](https://www.nuget.org/packages/System.Interactive.Async/7.0.1) · [source](https://github.com/dotnet/reactive) | No |
| System.Linq.Async | 7.0.1 | MIT | [NuGet](https://www.nuget.org/packages/System.Linq.Async/7.0.1) · [source](https://github.com/dotnet/reactive) | No |
| System.Numerics.Tensors | 10.0.13 | MIT | [NuGet](https://www.nuget.org/packages/System.Numerics.Tensors/10.0.13) · [source](https://github.com/dotnet/runtime) | No |

</details>

## Build and tooling (not distributed)

| Component | Version | Licence | Source | Modified |
|---|---|---|---|---|
| .NET Desktop Runtime (prerequisite, installed separately by Setup if missing; not bundled) | 10.0 | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) | No |
| vpk (Velopack packaging tool) | 1.3.39-g8d2844f | MIT | [source](https://github.com/velopack/velopack) | No |
| Pillow (draws the icon, `tools/make-icon.py`) | 13.0 | MIT-CMU | [source](https://github.com/python-pillow/Pillow) | No |

## Models (not distributed)

The models are not part of the application or this repository. The app downloads them from Hugging Face only when you press **Download model**, and each stays under its own licence:

| Model | Licence | Source |
|---|---|---|
| Qwen3-VL 2B / 4B Instruct | Apache-2.0 | [ggml-org/Qwen3-VL-2B-Instruct-GGUF](https://huggingface.co/ggml-org/Qwen3-VL-2B-Instruct-GGUF) · [Qwen/Qwen3-VL-4B-Instruct-GGUF](https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF) |
| Gemma 3 4B | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) | [ggml-org/gemma-3-4b-it-GGUF](https://huggingface.co/ggml-org/gemma-3-4b-it-GGUF) |
| SmolVLM2 500M | Apache-2.0 | [ggml-org/SmolVLM2-500M-Video-Instruct-GGUF](https://huggingface.co/ggml-org/SmolVLM2-500M-Video-Instruct-GGUF) |

## Online services

| Service | Used for | Terms |
|---|---|---|
| Hugging Face | Model file lists and downloads, only when you press Look up or Download model; no photos or text are sent | [Hugging Face Terms of Service](https://huggingface.co/terms-of-service) |
| GitHub Releases | Update checks and downloads | [GitHub Terms of Service](https://docs.github.com/site-policy/github-terms/github-terms-of-service) |

Your photos and their descriptions stay on your PC.
