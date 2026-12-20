# Local models

## What ships

The portable Windows ZIP includes [Needle 3](https://huggingface.co/Cactus-Compute/needle3) and a BATTO helper built against the [Cactus Windows x64 library](https://huggingface.co/Cactus-Compute/cactus). The core Cargo build works offline without these files. [Packaging](../model/pack.ps1) pins the library, header, model and license. The executable stores the expected helper hash and checks both files before use. Removing the Needle folder disables the fallback.

Speech recognition stays in Windows. Exact commands and approved aliases bypass inference. When a push-to-talk browser request is unrecognized, BATTO can pass a short navigation phrase to the local helper on a private pipe. No dictation, screenshots, browser contents or user files go to it. No server starts. It loads the weights on demand and exits after one request. Stop cancels pending work. A missing or modified helper or model falls back to exact commands.

The helper can only suggest moving up or down or focusing search or the message composer. BATTO checks that the response agrees with the request, verifies the original tab and requires a separate click or keyboard confirmation. For example, try “jump to the search field”. Recognition or model mistakes can still occur. A raw model returned the wrong direction for “move the page a tiny bit down” during development. Direction mismatches now produce no proposal. See [packaged checks](../model/test.cs). These are small regression cases, not a general accuracy estimate.

We chose Needle 3 for this narrow task because its 35 MB weights work with the native Windows x64 runtime. [LFM3 Omni](https://huggingface.co/LiquidAI/LFM3-Omni-2B-GGUF/tree/main) also handles audio, but its Q4_K_M language and projector files alone exceed 1 GB. We did not benchmark it or bundle its weights.

## Separate research fixtures

## Detect local model files on Windows

The Windows model list checks only the folder you choose, one level deep. BATTO skips linked folders and files and does not fetch or run GGUF models. Seeing “GGUF detected” means the file has a recognizable header. It does not establish runtime compatibility, licensing, or useful intent quality.

The previously tested Bonsai Q2_0 file can be separately checked by its exact local fingerprint. Matching it verifies the bytes we tested, not approval for voice routing: the original trial got none of four actionable examples right, and the plain follow-up guessed on both ambiguous examples. Bonsai remains disabled. Push-to-talk and wake words still use Windows' local speech recognizer. An unclear, corrected or missing result can't approve a named app.

The deterministic router gets the first chance. An exact, unique, permitted target does not need a model. For multiple plausible targets a small model may *suggest* a row or abstain. A person still chooses a row and independently confirms. This Rust fixture makes no model requests over the network. A [separate, controlled local experiment](trials.md) evaluated Bonsai without giving it any authority.

## What the fixture implements

1. `Session::model_request` permits one outstanding request per ambiguous generation with at least two permitted rows. The host owns the opaque request and its monotonic deadline. The model does not set a deadline, confidence threshold, session identity, scope, operation or permissions.
2. `Request::llama_request` emits a JSON body for a future local `/completion` adapter. It contains request-local row numbers, folded role/label strings and a normalized phrase. The static instructions precede the query. Each request includes at most five candidates. Never send this body to an unapproved endpoint. The typed phrase itself can be sensitive; normalization is **not** redaction.
3. `batto probe` prints a synthetic request to stdout. `:ask` prints one for the active shortlist. Neither contacts a provider. The received completion must be exactly `{"pick":0}` to abstain or `{"pick":N}` for a single displayed row, with no extra keys, whitespace, text or tools. For two rows, the decoded GBNF rule is:

```text
root ::= "{\"pick\":" [0-2] "}"
```

4. A worker can call `Request::cancelled` to stop early on expiry, correction, scene replacement, selection or shutdown. The host still rejects a racing late response even if the worker never cooperates. `Session::accept` consumes a matching response once, including malformed output. A worker that disregards cancellation could still consume compute; actual inference abort is **not** tested here.
5. The reply only decorates a row. There is no plan parser, URL, shell, script, untrusted selector, implicit action or secondary model call. A timeout leaves the existing choices available to the user.

In a fresh console try:

```text
:final open reddit
:ask
:answer 2 {"pick":2}
:pick 2 1
:confirm 3
```

A suggestion for row 2 does not override your choice of row 1. This manually exercises the response contract; it does not run inference.

## Initial candidates, not a support matrix

| Candidate | Why test it | Runtime gate |
| --- | --- | --- |
| [Ternary Bonsai 2 2B GGUF](https://huggingface.co/prism-ml/Ternary-Bonsai-2-2B-gguf) | Try text-only reranking first. The Q2_0 language file is roughly 0.55 GB. The card lists Apache-2.0. | The vendor identifies upstream llama.cpp b11556+ for Q2_0. PQ2_0 and PTQ1_0 require the [Prism build](https://github.com/PrismML-Eng/Bonsai-demo). No image projector is needed for the intended text-only comparison. |
| [LFM3-1.7B GGUF](https://huggingface.co/LiquidAI/LFM3-1.7B-GGUF) | A text-only Liquid comparison isolates routing quality from speech recognition. Start with Q4_K_M rather than an experimental packing. | The model card specifies llama.cpp b11960+ for this path and the Liquid license. Review the terms before distribution. |
| [LFM3-Omni-2B](https://huggingface.co/LiquidAI/LFM3-Omni-2B) | The card lists 2.17B total parameters and 16 kHz audio input. Compare transcript accuracy and command latency separately from text-only selection. | [Liquid's GGUF notes](https://huggingface.co/LiquidAI/LFM3-Omni-2B-GGUF) specify llama.cpp b11960 / v0.8.0+ with the paired projector for audio/vision; reasoning disabled. Test on each OS and backend. Review the Liquid license separately. |

Use a common upstream build at or beyond the documented minimum for an initial CPU comparison of compatible files. The model file size is not peak RAM: include projector, KV cache, runtime, scratch buffers and GPU allocations. Do not assume that one vendor build, quantization or accelerator is interchangeable with another. There is no build or vendor endorsement here.

## Acceptance before enabling a real adapter

- Check origin, exact revision, hash, license and prompt template. Do not execute repository-supplied remote code or install on startup. An HTTP adapter should use a user-confirmed, separately started local runtime only. Never auto-discover a process, follow redirects, send private inputs, connect to a public endpoint or silently fall back to a cloud model.
- Test the actual runtime's [server contract](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) and [grammar implementation](https://github.com/ggml-org/llama.cpp/blob/master/grammars/README.md). Confirm the right prompt template and response field. A well-formed request alone is not compatibility proof.
- Run a held-out set of clear matches, competing labels, corrections, homophones, negations, no-match cases, malformed replies and stale generations. Include prompts that must abstain. Compare to a no-model baseline on identical candidate sets. Keep a reranker only if it helps without increasing unsafe suggestions.
- Record hardware, OS, runtime commit, backend, model hash, quantization and exact prompt version. Measure cold load, warm time to first token, total inference, abort-to-idle, peak memory, precision on attempted choices, coverage and false suggestions; publish p50/p95/p99 and sample counts. Keep incorrect commits at zero.
- For audio, separately report word error rate, command/target error, time to first stable partial and speech-end to visible candidate. Use explicitly approved local clips and measure UI latency independently. A speech recognizer is not allowed to generate a confirmation event.
