# Third-party materials

BATTO source code is MIT licensed. The following items have their own terms.

- The optional Rust intent helper embeds the unchanged [Potion-base-8M weights and vocabulary](https://huggingface.co/minishlab/potion-base-8M/tree/bf8b056651a2c21b8d2565580b8569da283cab23). The MIT notice is included in `Intent/Intent-LICENSE.txt`. Model weights are excluded from Git.
- The Windows ZIP includes [Needle 3](https://huggingface.co/Cactus-Compute/needle3/tree/c95d25b4efa1e9601e785d92438e4ade0dbddbf8) unchanged and a BATTO helper linked with the [Cactus 4.2.2 runtime for Windows x64](https://huggingface.co/Cactus-Compute/cactus/tree/d5ad8824d2f5305114f9b2eceb1e7c682b4edfc1/releases/4.2.2/windows-x86_64). Both are from Cactus Compute under Apache 2.0. The archive includes the license in `Needle/LICENSE`. No Cactus model or compiled runtime is checked into Git.
- The helper is built with Zig, LLVM libc++, libc++abi, libunwind and MinGW-w64. The archive includes their notices under `Needle`.
- The optional browser lab uses [Playwright Core](https://github.com/microsoft/playwright) under Apache 2.0. It is installed separately and is unnecessary for the Windows launcher.
- The small website icons identify GitHub, Reddit, Wikipedia and YouTube. The respective owners retain rights in their logos and marks. The icons do not imply affiliation or endorsement. Installed application icons are read locally at runtime.
- Microsoft Windows and .NET Framework are system prerequisites. Microsoft’s US English desktop recognizer is optional for the supported bundled English fallback; Microsoft components are not redistributed.
- The Windows speech pack includes OpenAI Whisper base.en and two CPU variants of an isolated BATTO worker statically linked with whisper.cpp and ggml (MIT). The pack preserves OpenAI, whisper.cpp/ggml and YaRN notices under `Speech/licenses`. Source pins, weight checksum and native build instructions are in [the offline speech build guide](windows/offline-speech/BUILDING.md).
