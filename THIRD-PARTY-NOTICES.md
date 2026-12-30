# Third-party notices

Sona original source is licensed under MIT and is published as an early source preview. Its original interface and code were developed independently. Installed Wispr Flow and Spokenly were owner-authorized interface references; none of their proprietary implementation or artwork is distributed here. Spokenly's separately published, openly licensed cleanup model is used with attribution below. The MIT license does not relicense the third-party components or separately downloaded model weights listed here.

- [NAudio 2.4.0](https://github.com/naudio/NAudio/tree/v2.4.0): MIT, copyright Mark Heath and contributors. The license text is under `licenses/NAudio.txt` and copied into the application package.
- [whisper.cpp b5907](https://github.com/ggml-org/whisper.cpp/releases/tag/b5907): MIT, copyright Georgi Gerganov and contributors. Its pinned official CPU and CUDA 12.4 engines are separate local runtime downloads; `licenses/whisper.cpp.txt` retains the license.
- [OpenAI Whisper](https://github.com/openai/whisper): model/code MIT, copyright OpenAI. The quantized model comes from the [ggerganov whisper.cpp model repository](https://huggingface.co/ggerganov/whisper.cpp). License retained in `licenses/Whisper.txt`.
- [NVIDIA Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3): CC-BY-4.0, NVIDIA. The official Q8_0 GGUF is a separately downloaded model. Immutable revision, file size and SHA256 are pinned in ModelCatalog and docs/PARAKEET.md. Sona executes the model locally and does not relicense its weights.
- [NVIDIA Nemotron 3.5 ASR Streaming 0.6B](https://huggingface.co/nvidia/nemotron-3.5-asr-streaming-0.6b): OpenMDW-1.1, NVIDIA. The quantized Q8_0 GGUF is a separately downloaded local model with pinned revision, byte count, and SHA256 in `ModelCatalog`.
- [NeMo-Speech.cpp 0.3.1](https://github.com/NVIDIA/NeMo-Speech.cpp/releases/tag/v0.3.1): Apache-2.0, NVIDIA CORPORATION & AFFILIATES. Unmodified official Windows CPU/CUDA archives are downloaded separately with their bundled license/NOTICE inventory retained.
- [Qwen3-ASR 1.7B](https://huggingface.co/handy-computer/Qwen3-ASR-1.7B-gguf): Apache-2.0. Quantized Q8_0 GGUF weights are separately downloaded in-app and run locally through `transcribe.cpp`.
- [transcribe.cpp 0.6.0](https://github.com/transcribe-cpp/transcribe.cpp/releases/tag/v0.6.0): MIT. Unmodified official Windows CPU/Vulkan and CUDA native libraries are downloaded separately on demand.
- .NET desktop runtime/SDK: Microsoft official distribution and its included notices. Sona does not modify or relicense it.
- NVIDIA CUDA 12.4/cuBLAS: separate optional local runtime dependencies from NVIDIA and the pinned official `llama.cpp` CUDA 12.4 redistribution archives. Their bundled NVIDIA SDK notices remain beside the downloaded runtimes; no driver or global toolkit is installed, and CUDA DLLs are not bundled in Sona's application package or source.
- Pillow is an optional developer tool for recreating Sona's original icon; it is not an application dependency.
- [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1): SIL Open Font License 1.1, copyright Rasmus Andersson. Unmodified static Regular/SemiBold/Bold are embedded application resources. The full license and exact source/hash provenance ship under `Assets/Fonts`. No system font is installed.
- [Spokenly Cleanup 1](https://huggingface.co/spokenly/cleanup-1) and its [official Q8 GGUF](https://huggingface.co/spokenly/cleanup-1-gguf): Apache License 2.0. A fine-tune of [Qwen3-0.6B-Base](https://huggingface.co/Qwen/Qwen3-0.6B-Base), also Apache 2.0. The model is a separate explicit runtime download; the full license is retained in `licenses/Spokenly-Cleanup-1.txt`.
- [Qwen3.5 4B](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF) and [Gemma 4 E2B](https://huggingface.co/unsloth/gemma-4-E2B-it-GGUF): Apache License 2.0. Separately downloaded quantized cleanup models pinned by revision, byte count, and SHA256 in `CleanupModelCatalog`.
- [llama.cpp b13171](https://github.com/ggml-org/llama.cpp/releases/tag/b13171): MIT, copyright Georgi Gerganov and contributors. The pinned CPU/CUDA 12.4 runtime is downloaded separately and retains its bundled notices; `licenses/llama.cpp.txt` contains the upstream MIT license. Its Windows runtime includes `LICENSE-LLVM-OpenMP`, retained beside the runtime.
- **Mac version only:** [FluidAudio 0.18.8](https://github.com/FluidInference/FluidAudio/tree/v0.18.8), Apache-2.0, Fluid Inference, built from source without its voices and speaker labels. It contains [fastcluster](https://github.com/fastcluster/fastcluster), BSD-2-Clause, copyright Daniel Müllner and Google Inc.. The Mac app also contains the official whisper.cpp b5907 framework listed above. `licenses/FluidAudio.txt`, `licenses/fastcluster.txt` and `licenses/whisper.cpp.txt` hold the texts, and the app carries copies.
- **Mac version only:** the [Core ML edition of Parakeet TDT 0.6B v3](https://huggingface.co/FluidInference/parakeet-tdt-0.6b-v3-coreml), CC-BY-4.0, NVIDIA, converted by Fluid Inference. Downloaded separately when the user asks for it.

The English/French FLEURS evaluation audio is CC-BY-4.0, credited in `docs/VERIFICATION.md`, and is not bundled in the application or source repository. Synthetic fixtures contain no owner speech.


## GitHub Octicons mark

The sidebar uses GitHub's `mark-github-16` vector path from
https://github.com/primer/octicons (retrieved October 15, 2026), under the MIT
license. Copyright (c) 2026 GitHub Inc. The license is included in
`licenses/Octicons-MIT.txt`. The mark identifies the linked repository and does
not imply GitHub endorsement. Starring is performed only by the visitor on GitHub.
