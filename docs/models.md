# Local models

## Windows bundle

Extract the full Windows ZIP and open **Batto.Windows.exe**. Potion and Needle are included and enabled. BATTO checks Potion with a fixed example in the background. No extra download, folder selection or microphone access is required. Under **Settings → Voice → Models**, use **Test models** to run local examples or turn either model off and choose **Save settings**.

We recommend Windows Speech for local transcription and Potion for matching control names. Voice and Auto are opt-in. Exact commands and aliases skip both models. The [packaging script](../model/pack.ps1) downloads pinned artifacts only when explicitly run. A regular Cargo build stays offline and works without the helpers.

### Find a control by meaning

For a request BATTO cannot resolve directly, a Rust helper uses [Potion-base-8M](https://huggingface.co/minishlab/potion-base-8M/tree/bf8b056651a2c21b8d2565580b8569da283cab23) to compare the words with known launcher destinations and visible, enabled, focusable controls in the original window. Use hold-to-talk, a command after a separate recognized wake phrase, or Enter on an unmatched launcher query. Continuous background speech does not trigger this fallback.

The helper receives the request and short English labels over a local pipe. Labels can include private text. BATTO excludes password fields, reads no text values for this lookup and sends no screenshots or audio. It checks the helper hash before starting a process and closes it after one request. Potion embeds the request and labels without a generative prompt. The Rust selector requires cosine similarity of at least 0.38 and a lead of at least 0.125 over the next label. Otherwise it returns no suggestion. It cannot supply a path, keystroke or script.

An inferred destination needs approval. Auto can focus a unique explicitly named control with high similarity. Focus never clicks the button. BATTO checks the same window, tab and control again before focus. Unsupported UI, long or non-English labels and large or ambiguous control lists may yield no result. Similarity can be wrong. This is single-action matching, without visual reasoning or multi-step planning.

### Browser navigation

[Needle 3](https://huggingface.co/Cactus-Compute/needle3) and its [Cactus Windows runtime](https://huggingface.co/Cactus-Compute/cactus) can suggest scrolling, search or composer focus when the first lookup misses. Both the model and helper are verified. The navigation request must agree with the direction or field, the original tab must still match and the user must confirm. See [package checks](../model/test.cs).

See the [Windows release checks](verification.md) for measured results and limitations.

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
