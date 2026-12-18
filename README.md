<img src="docs/logo.png" alt="Image Describer logo" width="96" align="right">

# Image Describer

A Windows app (.NET 10, WPF) that describes JPG and HEIC photos in words, using a small
vision-language model that runs **entirely on your PC**: on the graphics card (Vulkan) or on the CPU.
The model is downloaded once from Hugging Face; after that no photo or text ever leaves the PC.

![Image Describer: a photo, its quality check and the description](docs/screenshot.png)

## Features

- **Describe a photo** with an instruction of your own, for example *Describe this image in 1 or 2 sentences.*
  The text streams in as it is written. **Enter** starts a description from anywhere in the window.
- **Describe automatically** when a picture is loaded (optional checkbox).
- **Load pictures** with Choose image, by dropping a file (or a path or `file://` link) anywhere on the
  window, or by typing or pasting a path and pressing Enter. HEIC works without any Microsoft Store codec.
- **Recent instructions**: your last 10 are kept in a drop-down.
- **Models**: four tested defaults, and **Add…** / **Remove…** for any Hugging Face GGUF model with a
  vision projector.
- **Quality check** under the preview: blur, exposure, contrast and damaged files, with problems in
  **bold red with an exclamation mark**.
- **Graphics card support** through Vulkan (AMD, Intel and NVIDIA), with a switch to run on the CPU only.
- Remembers the selected model and your settings between runs.

## Install

Download **ImageDescriber-win-Setup.exe** from the [latest release](https://github.com/kreaton/ImageDescriber/releases/latest)
and run it. It installs for your user only (no admin rights) and adds the .NET 10 Desktop Runtime if it is
missing. The app checks for a new version when it starts and installs it after you close it.

The program is not code-signed, so the browser and Windows SmartScreen may warn about it the first time;
choose *Keep* and *More info → Run anyway*.

Every push to `main` builds and publishes a new release (`.github/workflows/release.yml`).

## How to use it

1. Pick a model and press **Download model** (one time; 0.5 to 3.3 GB). Interrupted downloads resume.
2. Load a picture.
3. Type an instruction or pick a recent one, and press **Describe image** or **Enter**.

Enter keeps its normal meaning in a few places: in the image path box it loads the typed path, in an open
drop-down it picks the item, on a focused button it presses that button, and **Shift+Enter** in the
instruction box adds a line break.

**Describe automatically when a picture is loaded** starts a description as soon as a picture is chosen,
dropped, pasted or typed in, but only when the selected model is already downloaded. Nothing is downloaded
automatically.

## Models

The list starts with these models, chosen for a PC with 16 to 32 GB of RAM and integrated graphics. The
times are for one photo with *Describe this image in 1 or 2 sentences.* on a Ryzen 9 8945HS with Radeon
780M graphics and 32 GB RAM, on the graphics card:

| Model | Download | Time per photo | Notes |
|---|---|---|---|
| Qwen3-VL 4B Instruct (Q4_K_M) | 3.0 GB | 7 to 9 s | Best descriptions; reads text, counts stamps, notices a fisheye lens |
| Qwen3-VL 2B Instruct (Q8_0) | 2.3 GB | 4 to 7 s | Good quality, fast |
| Gemma 3 4B (Q4_K_M) | 3.3 GB | about 16 s | Fluent, natural wording; reads text well |
| SmolVLM2 500M Instruct (Q8_0) | 0.55 GB | about 2 s | Tiny and fast; simpler and less accurate |

Tested and **left out**, because they do not work with LLamaSharp 0.30.0 (they can still be added with Add…):

- **SmolVLM2 2.2B** ends its answer at the first token whenever an image is attached (Q4_K_M and Q8_0, with
  the Q8_0 and the f16 projector, on GPU and CPU). Text-only questions work, so the image path is at fault.
- **LFM2-VL 1.6B** answers text-only questions correctly, but describes real photos with garbled,
  mixed-language text (Chinese, Cyrillic, repeated dashes), on GPU and CPU and at 384 to 896 px.

### Adding and removing models

- **Add…** opens a window where you can pick a **suggested model** (any default that is not in your list, so
  a removed one can be added back), or type any **Hugging Face repository** (`owner/name` or a
  `https://huggingface.co/...` link) and press **Look up**. The app lists the repository's `.gguf` files
  and preselects a language model (Q4_K_M, else Q8_0) and a vision projector (`mmproj`, Q8_0 else f16).
  A repository without an `mmproj` file cannot describe images.
- The **chat format** is guessed from the name: Gemma 3, SmolVLM, or ChatML (Qwen-VL and most others).
  *Custom* lets you write the template yourself: `{media}` marks the image, `{prompt}` the instruction and
  `\n` a line break. **Stop text** is where the model stops writing (several separated by `|`).
- **Remove…** removes the selected model. If its files are on disk you choose: **Yes** also deletes them,
  **No** keeps them (adding the same suggested model again reuses them), **Cancel** does nothing.

Nothing is downloaded until you press **Download model**.

## Where things are kept

Everything is in `%LOCALAPPDATA%\ImageDescriberData`. The app itself is installed in
`%LOCALAPPDATA%\ImageDescriber`, which Setup and Uninstall manage, so models and settings are kept apart
from it and survive a reinstall. Uninstalling leaves them; delete the folder to free the space. (Version
0.0.1 kept them in the install folder; 0.0.2 and later move them over on first start.)

| File or folder | Contents |
|---|---|
| `models\<model id>\` | The downloaded model files |
| `models.json` | Your model list, created from the defaults in `ModelCatalog.cs` on first run. Delete it to get the default list back. |
| `settings.json` | Selected model, graphics card and auto-describe settings, last 10 instructions |
| `last-run.log` | The prompt, raw model output and any llama.cpp warnings or errors of the last description |

## Quality check

When a picture is loaded, a local check (no AI involved) appears under the preview. It looks at a shrunken
copy of the photo (longest side 896 px). Hover over it in the app for a short version of this table.

| Value | What it measures | How to read it |
|---|---|---|
| Sharpness | Edge strength (variance of the Laplacian) | Under 200: looks blurry. 200 to 400: slightly soft. Above 400: sharp. Crisp photos usually score well over 1000. |
| Brightness | Average tone, 0 (black) to 255 (white) | 60 to 195 is normal. Under 60: very dark. Over 195: very bright. |
| Contrast | Spread of tones around the average | Under 25: low contrast (flat, hazy or washed out). Under 8: almost one flat tone, usually a failed capture or a damaged file. |
| Decoder warnings | Messages from the image decoder | "File may be damaged or truncated": the file ended early or has bad data. |

Problems are shown in **bold red with an exclamation mark** (for example "! Looks blurry"), with the
measured values in grey below. The limits are strict on purpose: fog, night shots, snow, studio backdrops
and blurred backgrounds can be flagged without being faulty, so trust your eyes. The limits are at the top
of `src/ImageDescriber/ImageQuality.cs`. The check never stops a description.

## Graphics card (Vulkan)

The app ships both llama.cpp backends from LLamaSharp: **Vulkan**, which runs the model on the graphics card
through the normal driver (no extra SDK), and **CPU**, used when no Vulkan driver is present. Untick
**Use the graphics card (Vulkan) when available** to run the model on the CPU; it is reloaded when you change it.

- Integrated graphics share memory with the CPU, so the gain is moderate; time a photo both ways.
- Task Manager → Performance → GPU shows "Compute" or "3D" activity and "Shared GPU memory" rising while
  the GPU is used.
- NVIDIA owners can swap in `LLamaSharp.Backend.Cuda12.Windows` for more speed. The Ryzen AI NPU is not used.

### Known driver problem: every model fails to load

On the AMD Radeon 780M (driver 32.0.13022.3006, December 2026) every model failed with
`Failed to load model`, even with the graphics card switch off, and llama.cpp logged:

```
ggml_vulkan: 0 = AMD Radeon 780M Graphics (AMD proprietary driver) | ... | matrix cores: KHR_coopmat
llama_model_load: error loading model: vk::PhysicalDevice::createDevice: ErrorExtensionNotPresent
```

The driver advertises the Vulkan cooperative-matrix extension but refuses it when the device is created.
The app therefore sets `GGML_VK_DISABLE_COOPMAT=1` at startup (`App.xaml.cs`), before the native library
loads. It is set through the C runtime (`_putenv_s` in `ucrtbase.dll`) as well as through .NET, because
llama.cpp reads it with `getenv()` and the C runtime keeps its own copy of the environment. A value you set
yourself in Windows wins; set it to `0` to test whether a newer driver has fixed the problem. Related
switches if another driver misbehaves: `GGML_VK_DISABLE_COOPMAT2`, `GGML_VK_DISABLE_INTEGER_DOT_PRODUCT`,
`GGML_VK_DISABLE_F16`, and `GGML_VK_VISIBLE_DEVICES=` (empty: hide all GPUs, force the CPU).

## Troubleshooting

- **"Failed to load model" although the model shows as downloaded.** Look in `last-run.log` for lines
  starting with `llama.cpp Error:`. `ErrorExtensionNotPresent` is the driver problem above. Anything else
  may be a damaged file: delete that model's folder under `models` and download it again.
- **A model returns no text.** The app retries once with an alternative prompt format, then shows an error.
  Check the chat format if you added the model yourself, and `last-run.log` for the raw output.
- **Garbled or mixed-language text.** Usually the model, not the app (see LFM2-VL above). Try another model,
  or untick the graphics card switch to rule out a driver problem.
- **The answer starts with "Assistant:".** SmolVLM2 500M sometimes repeats its role label; the app strips it.
- **Slow first description.** Loading a model takes a few seconds; later descriptions with the same model start faster.
- **HEIC will not open.** HEIC is decoded by Magick.NET inside the app. If one file fails, open it in
  Windows Photos and save a copy as JPG.
- **Drag and drop does nothing.** Windows blocks dropping from Explorer onto an app started "as administrator". Start it normally.

## Build and run

```powershell
dotnet run --project src/ImageDescriber
```

Requires the .NET 10 SDK on Windows 10/11 x64. `src/ImageDescriber/BuildRelease.ps1 -LocalOnly` builds an
installer into `src/ImageDescriber/Releases` without publishing it.

The app icon is drawn by `tools/make-icon.py` (needs Pillow); see the comments at the top of the script.

## Licence

MIT – see [LICENSE](LICENSE). Credits are in [CREDITS.md](CREDITS.md) and third-party components in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md); the app shows them under the ⓘ button. The models are not
part of this repository: each is downloaded from Hugging Face under its own licence (Qwen3-VL and SmolVLM2:
Apache-2.0; Gemma 3: Gemma Terms of Use).
