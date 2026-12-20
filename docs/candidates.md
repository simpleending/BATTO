> Historical evaluation notes. See [the model guide](models.md) for the current release.

# Choosing the next runtime

**Decision, 2026-12-16:** keep the deterministic Rust router. A known command needs neither speech synthesis nor model inference. In a [controlled comparison](trials.md#paired-single-digit-comparison) on a Windows Ryzen AI MAX+ 392, the entire simple-choice model exchange took around three quarters of a second or more. Most of the time went into processing the prompt, not generating the answer. The quicker prompt still guessed twice when it should have deferred. A faster kernel alone will not fix those errors.

## Options for a controlled comparison

`pp512` is processing a 512-token prompt; `tg128` is generating 128 tokens. Neither measures a complete one-token decision. Times in the trial log are local measurements. Speeds below are **other projects' reports**, not estimates for this machine.

| Candidate | What is known | BATTO decision |
| --- | --- | --- |
| [Upstream llama.cpp b12977](https://github.com/ggml-org/llama.cpp/releases/tag/b12977), [MIT](https://github.com/ggml-org/llama.cpp/blob/b12977/LICENSE) | The CPU-only build loaded the official Bonsai 2 2B Q2_0 in our tests. The [vendor's backend matrix](https://github.com/PrismML-Eng/Bonsai-demo/blob/main/BACKEND-SUPPORT.md) identifies b11556 as the upstream floor for this format. | Keep the CPU baseline. If a GPU test is separately approved, compare the same release and exact same weights under Windows Vulkan before changing models. Verify actual offload. |
| [ik_llama.cpp](https://github.com/ikawrakow/ik_llama.cpp), [MIT](https://github.com/ikawrakow/ik_llama.cpp/blob/main/LICENSE) | [Merged Q2_0 R8 repack](https://github.com/ikawrakow/ik_llama.cpp/pull/2785) reports 34.46 → 49.99 pp512 and 9.56 → 11.64 tg128 tokens/s with `-rtr` on a four-thread, **4B** CPU test. Reported perplexity differs slightly. | Promising CPU comparison, not a proven drop-in. The [release list](https://github.com/ikawrakow/ik_llama.cpp/releases) did not establish a suitable prebuilt Windows release with that change. A future source build should pin a reviewed revision including `b9c47ba`. Compare off/on in that same build first. |
| [Prism llama.cpp](https://github.com/PrismML-Eng/llama.cpp/releases/tag/prism-b12368-cefef7c), [MIT](https://github.com/PrismML-Eng/llama.cpp/blob/master/LICENSE) | [Community result](https://github.com/PrismML-Eng/Bonsai-demo/blob/main/community-benchmarks/bonsai2/vulkan-strix-halo-8060s-linux.md): 336.22 pp512 and 24.28 tg128 tokens/s on an 8060S, **Linux**, Ryzen 395 with 128 GB and **27B PQ2_0**. It used a different build, `prism-b12128-d7b2896`. | Do not extrapolate to Windows, Ryzen 392, 2B or Q2_0. Prism and some specialized forks support PQ2_0 and PTQ1_0; upstream Q2_0 support does not imply either. A different weight packing is a separate experiment. |
| [Microsoft BitNet.cpp](https://github.com/microsoft/BitNet), MIT | The documented CPU formats are I2_S, TL1 and TL2; Windows instructions use Visual Studio 2022. | Not a verified backend for these Bonsai weights. A separate compatible model could answer a different question. Do not infer compatibility from the word “ternary.” |

Use the [vendor's model formats](https://github.com/PrismML-Eng/Bonsai-demo/blob/main/MODEL-FORMATS.md) and verify the necessary transforms, not just whether the file opens. Runtime source licenses do not determine redistribution terms for weights, voices or bundled libraries.

### Smallest next experiment, not yet run

1. First preserve explicit alternatives as a user choice. Compare known deterministic aliases and no-model clarification against a reranker. Require zero suggestions for explicit alternatives; measure other ambiguities separately. Keep confirmation independent for every arm.
2. Freeze a **new** set before optimization. Include reversed candidate order, incomplete utterances, wrong-scope duplicates, no match, short words, corrections and true abstentions. Keep the six published pairs as regressions, not new held-out results.
3. With the existing checked CPU build, vary only the prompt length or only prefix reuse per trial. Use one private session, no cross-user cache, and invalidate every cached context on scope or template change. Verify processed token counts instead of assuming hits. Compare the exact same data and token budget. Keep cancellation and a hard per-request transport deadline.
4. Only after a separate review consider a pinned accelerator or repack build. Hold temperature, prompt bytes, grammar, file digest, thread count, context and sample order constant where supported. Report cold load, first content, prompt processing, reply acceptance, stale rejection, true abort-to-idle, peak resident memory and GPU shared memory. Test whether the same adapter actually honors the grammar, stop, timing and isolation contract. Do not switch silently to another backend.
5. If no arm wins on quality and visible delay, do not add a model to the command path. A user can pick a row while optional advice is pending. Waiting on a hint is never required.

## Optional local capabilities: design only, disabled by default

| Capability | Narrow interface to test | Reasons to reject |
| --- | --- | --- |
| Spoken cues | A new output-only worker gets a same-session, expiring cue identifier and a local template such as “Choose one” or “Ready for review.” Resolve short optional side notes from trusted workflow state, not a raw page or arbitrary model prose. Cancel queued audio on correction, escape or revocation. | Recording active, sensitive surface, untrusted text, missing opt-in, stale generation or missing local voice. No fallback. Output, interruption and echo never confirm an action. |
| One approved frame | Only after the semantic lookup misses, a person reviews a crop of one disposable fixture and grants **that frame only**. Bind a one-use grant to its bytes, originating snapshot, selected window, generation and deadline. A local worker can return at most an existing candidate ID or abstain. With no corroborating control, provide a non-actionable clarification only. | Changed frame, document, selected item or foreground, hidden/sensitive content, rejected permission, ambiguous target or timeout. Never use ambient screenshots, screen recording, coordinates from a model or instruction text in an image as authority. |

Use controlled fixture inputs to test revocation, playback interruption, stale output, echo and denied capture before granting any hardware access. No TTS, frame capture or model pack ships with the current executable.

- [Liquid's LFM3-Omni-2B GGUF](https://huggingface.co/LiquidAI/LFM3-Omni-2B-GGUF) describes multimodal input and the compatible projector. The [ggml-org card](https://huggingface.co/ggml-org/LFM3-Omni-2B-GGUF) describes speech output via `/tts`. This needs the matching assets and runtime, not the text-only Bonsai prompt.
- [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) is a smaller output-only alternative with Apache-2.0 weights. Check the specific voice and runtime separately.
- [Piper](https://github.com/OHF-Voice/piper1-gpl) uses GPL-3.0 and each voice has its own [model card](https://github.com/OHF-Voice/piper1-gpl/blob/main/docs/VOICES.md). No voice is preapproved or bundled.

## Distribution gate

Target a portable Windows ZIP and Linux tar with hashes, generated dependency notices, pinned source/build provenance and offline defaults. Ship no paid keys, test runtimes, existing models, third-party profiles or machine-specific launchers. Extensions, devices and model packs require distinct choices. Test clean extraction, first launch, offline failure, revocation and rollback on each supported platform before release.

A checksum is not a code signature. [Windows Smart App Control](https://learn.microsoft.com/en-us/windows/security/application-security/application-control/smart-app-control) can block unsigned or untrusted binaries. Do not ask users to disable it. The current private, unreleased build does not meet [SignPath Foundation's free signing criteria](https://signpath.org/terms.html). Reassess if the project becomes maintained, released open source with an eligible license, published signing policy, verifiable build, protected roles and account controls. No application was submitted.
