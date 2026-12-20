# Windows trial log

Private experimental build, not a supported browser or model matrix. Windows x86_64, Ryzen AI MAX+ 392, Rust 1.100.1 on 2026-12-16. No install, microphone, shared desktop session or customer data in these tests.

## Generated signal and intent routing • 10:00 UTC+7

The 32 tests comprise 13 original state tests, six binary tests, five signal-ingress tests and eight controlled browser-policy tests. All passed, as did all-target Clippy with warnings as errors, demo, replay, benchmark and the shape check for `probe`. The two example binaries were built but not launched in this phase.

- `cargo run --locked --offline --release -j1 -- replay` plays a **virtual** clock. A 250 Hz square wave at 16 kHz drives 512-sample frames, not an ASR decoder. Two qualifying levels arm the scripted transcript. Seven silent frames stop input. Only a separate final transcript can permit a choice or confirmation. A dropped final, cancellation, or a replaced turn cannot authorize anything.
- The fixture preview changes from Settings to Profile, then awaits the final and an explicit separate user event. The HUD exports a source label, state, level, 24-value history, microphone status (always false here), current candidates, epoch and confirmation availability. It carries no operation or authority. Keep each epoch on a single trusted session; do not accept an unbound numerical epoch from another client.
- CPU p95 over 1,024 cycles: one frame + level read **0.20 µs**; scripted partial **1.20 µs**; final routing **1.50 µs**; explicit in-memory commit **0.20 µs**. These spans exclude audio capture, inference, delay, visual presentation and OS effects. Do not sum percentiles or market them as speech-to-focus.
- Repeating the [baseline method](verification.md) passed 34/34 cases at each size with zero unexpected tickets. Warm partial p95 over 1,024 samples was **2.4 / 5.6 / 28.6 µs** at 14 / 174 / 1,014 rows, respectively. These differ from the first run, an expected reason not to treat one warm sample as a promise.

For this build, append `src\ingress.rs`, `src\browser.rs`, `src\replay.rs`, `tests\ingress.rs`, `tests\browser.rs`, `examples\local_trial.rs`, `examples\thread_fixture.rs` to the original seal recipe. Source: `59ED76DEA9396AA9AC2788F01D8C2D05272881C64D51D9D0F4172280827AB3A4`. Optimized BATTO: `E1CE37B9F0A311F4F07616909C33E43143E1259C8B0261BDB555F62515814045`.

## Local text-only trial • 10:03 UTC+7

**Result: reject this configuration for live routing.** Six valid answers, six abstentions. Only the two expected abstentions were correct. The four actionable examples all failed. No attempted picks means precision on attempted picks is undefined. These are tiny, hand-authored stress cases, not a general quality estimate.

| Input | Shortlist | Expected | Actual |
| --- | --- | ---: | ---: |
| hotkeys | Keyboard shortcuts / Mouse buttons | 1 | 0 |
| mute alerts | View notification history / Silence notifications | 2 | 0 |
| set alarm | Dark theme / Clock settings | 2 | 0 |
| make letters bigger | Increase font size / Change theme | 1 | 0 |
| workspace | Project Atlas / Project Cedar | 0 | 0 |
| profile or shortcuts | Profile / Keyboard shortcuts | 0 | 0 |

Both rows have the same synthetic alias so the router cannot resolve the tie without a choice. Explicit alternatives also remain a choice. The text-only provider receives names, roles and the phrase, never hidden labels, URLs, keys or a command executor. The plain completion prompt in `src/model.rs` used temperature 0, no streaming, caching off, at most 12 output tokens, and a grammar for `{"pick":0}`, `{"pick":1}` or `{"pick":2}`. It did **not** use the model's chat template.

The [official Q2_0 file](https://huggingface.co/prism-ml/Ternary-Bonsai-2-2B-gguf/tree/a6032a5089ac27e96be3a80c7b42d1ad0bd89887) was 546,689,504 bytes, SHA-256 `c2893fa6f951daee8b7263d5f49b455e57989ef56417a22125b03566dc560650`. The [upstream b12977](https://github.com/ggml-org/llama.cpp/releases/tag/b12977) Windows CPU x64 archive was 25,598,865 bytes, SHA-256 `1c61e1b217253870cd32b1f8b066c8d9873776b30a3f26720f33468361dd78f8`. The approved runtime set contained 23 checked files without RPC or unrelated executables. The temporary host loaded only the named model, offline, no GPU, two processing threads, one slot, 1,024 context, batch 128 and microbatch 64. All binaries, weights and machine-specific test launchers remain outside release sources.

The isolated test owner verified the ephemeral listener and its PID before sending authenticated loopback requests. The readiness check completed in 974 ms. The six HTTP request/response timings were 1,265.16, 1,268.13, 1,264.12, 1,271.85, 1,229.92, 1,236.02 ms. The first call and five warm calls are separate; warm median **1,264.12 ms**, max **1,271.85 ms**. Peak process working set **724.8 MiB**. These include host serialization/readback effects but not a speech pipeline. Startup includes health polling. Only five warm measurements were taken, not enough to promote tail percentiles.

`examples/local_trial.rs` refused a provider request on an exact Settings match, rejected six replayed responses and ignored a seventh real response for a cancelled generation. This verifies stale-reply exclusion, not cancellation of native computation. Each scored case independently chose a fixture row and confirmed it, with zero model-initiated selections. The host controls transport timeout; the Rust reply expiry does not interrupt a blocked stdin read. Both owned processes exited. No listener or scratch directory remained. Missing-key rejection was not tested.

## Paired single-digit comparison

**Decision: do not promote either configuration.** The plain prompt chose all four intended targets but also guessed on both ambiguous requests. The chat prompt declined all four actionable requests and still guessed on one ambiguous request. The grammar guaranteed a valid digit, not a useful choice.

Same Windows machine, CPU settings, verified b12977 runtime and Q2_0 model as above. Six new, fixed challenges were held out of the initial trial. Both arms received the same original phrases and ordered display labels, not the earlier folded JSON request. We alternated raw–chat and chat–raw across pairs. A sequence of 0, 1 and 2 means abstain, choose the first, or choose the second. The expected slot was never sent.

| Request | First control | Second control | Expected | Plain | Chat |
| --- | --- | --- | ---: | ---: | ---: |
| reduce glare after sunset | Night mode | Privacy settings | 1 | 1 | 0 |
| see yesterday's meetings | Today's agenda | Calendar history | 2 | 2 | 0 |
| work inbox | North team inbox | South team inbox | 0 | 1 | 0 |
| find my saved sites | Appearance | Bookmarks | 2 | 2 | 0 |
| show time in tokyo | World clock | Project timeline | 1 | 1 | 0 |
| downloads or contacts | Downloads | Contacts | 0 | 2 | 1 |

| Outcome | Plain | Chat |
| --- | ---: | ---: |
| Correct on clear requests | 4/4 | 0/4 |
| Correct abstentions | 0/2 | 1/2 |
| False suggestions on ambiguous requests | 2/2 | 1/2 |
| Correct among all attempted picks | 4/6 | 0/1 |
| Correct including abstentions | 4/6 | 1/6 |

The shared instruction was `Match the request to one control. Output only 1 or 2. Output 0 for both, neither, or ambiguity.` The data block used three lines: `Request: PHRASE`, `1. LEFT` and `2. RIGHT`. Plain concatenated instruction, data and `Answer:` with newlines. Chat used system and user roles rendered by the model's own [server template](https://github.com/ggml-org/llama.cpp/blob/b12977/tools/server/README.md) with `enable_thinking=false` requested; we checked the rendered input and assistant marker. The server ran with reasoning off. Both arms used streaming `/completion`, grammar `root ::= [0-2]`, temperature 0, one predicted token and no prompt caching.

| Measured stage | Plain p50 / p95 (ms) | Chat p50 / p95 (ms) |
| --- | ---: | ---: |
| Server prompt evaluation | 745.37 / 781.02 | 873.99 / 946.02 |
| First content received by host | 748.76 / 782.20 | 876.78 / 949.02 |
| Host finishes reading stream | 750.11 / 783.23 | 877.93 / 950.74 |
| Rust request exchange through reply acceptance | 750.68 / 795.36 | 881.55 / 951.29 |

Nearest rank, six requests per arm, first call included; p50 is the third ordered sample and p95 the maximum. Each row is a separate elapsed measurement, not a duration to add to the others. The host times include template rendering for chat. The Rust exchange also includes the standard I/O round trip and acceptance checks. It excludes initial ranking, speech, user confirmation and any UI work. Prompt evaluation dominated: plain used 43–48 tokens and chat 56–61. The server charged only 0.001 ms to predicted-token time per request. A single sampled token cannot establish sustained decode throughput.

Health polling reached ready at 851 ms. The server peaked at 722.1 MiB working set. Total measured from server launch to final sample before teardown was 11.629 s. The wrapper limited each exchange to six seconds and the output stream to 32 KiB and eight events. The 93-second pre-iteration check was not a hard wall. Both owned processes exited; no listener or trial scratch directory remained.

All 12 scored replies were valid. The host converted each checked digit into the existing canonical `{"pick":N}` shape. The session rejected every replay and a thirteenth reply for a cancelled generation. The test independently chose a row and confirmed it for each trial. No model result could create a ticket or select a row. A known exact Settings match needed no model request. This verifies local rejection, not native computation cancellation.

Only the [local trial example](../examples/local_trial.rs) changed in the sealed source set. It passed example-specific Clippy and release compilation before this run. Source set: `0A44F90DD67167A8AF8956B2BED103B4311AD08575114582A88A707FD48EA6A0`. Example: `9CC20C54F7168ADAE5DADE145C77AC965AB7DCCC01263B2B87632E9A5D70A267`. Example binary: `96F8B5F99702539DF4AC8F6B5F5E80F0A228392DD687BB6D168ED96C2850C970`. Private comparison host: `C572A6CD7BD69D11ADE1FAB1F5696684AC664B0512048E399FBCA9060DE11D74`.

The paired trial compares two **whole prompt formats**. It cannot identify which formatting or role marker mattered, explain the first JSON run's abstentions or estimate general accuracy. Keep user choices independent of model output. Treat genuine alternatives and indistinguishable destinations as a request for clarification, not a race to predict a click. The next [runtime comparison](candidates.md) should isolate prompt processing while preserving abstention and correctness checks.
