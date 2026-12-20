# Baseline verification · 0.1.0-dev

**Windows x86_64 · 2026-12-16 09:39 +07 · AMD Ryzen AI MAX+ 392.** Rust 1.100.1 (20ddd0171), Cargo 1.100.1, stable MSVC target. Single Cargo build job. The commands in the [README](../README.md) ran offline with no third-party crates. No model, microphone, desktop, network or browser was opened.

## What passed

- 13 state/contract tests and 6 compiled-binary tests. No ignored or failing tests. The latter invoke only the built BATTO executable: they exercise demo, console, invalid argument handling, oversized input, one-use tickets, cancellation and the emitted model-request body.
- Clippy across all targets with warnings treated as errors.
- Release demo: partial Settings, explicit selection and undo; correction to Profile and cancellation; two Reddit alternatives with a human pick; blocked Delete Account.
- Probe body read back with an independent JSON parser. This validates JSON shape, not the behavior of an inference runtime.

| Permitted rows | Scene build, one sample | Cases | Unexpected confirmation offers | Median partial | p95 | p99 |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 14 | 0.041 ms | 34/34 | 0 | 0.70 µs | 1.20 µs | 1.60 µs |
| 174 | 0.052 ms | 34/34 | 0 | 2.40 µs | 4.50 µs | 5.30 µs |
| 1,014 | 0.320 ms | 34/34 | 0 | 11.70 µs | 22.60 µs | 27.50 µs |

The same 34 checked-in cases run at each size with extra numbered document rows. An expected result checks the decision and leading target IDs, or an empty result list where required. These are not independent held-out samples. There is no valid population-level accuracy claim.

The timer wraps one call to `Session::update` with a partial transcript and one decision read. It includes normalization, matching, shortlist allocation and state update; it excludes turn startup, transcript generation, display, model inference and execution. Each size has 1,024 warm updates cycling through the same phrases, including quick rejections, and nearest-rank percentiles. Every partial must produce zero tickets. Counts above exclude two blocked controls and two unavailable controls. Different machines, builds and inputs can change these times. Scene creation includes fixture construction and indexing and is not a process startup measurement.

## Reproducibility

The baseline source seal for the ten compilation inputs was `59384099FF99C4657DE297FA783E8492241FBECE1ACC7124AC0DF106F72EDE7E`, unchanged before and after testing. The release binary SHA-256 was `7070BFEBDF9A7A1B2427EEE1944E9E42CCF7CA167A710B67A7D4A1830BFEAD5B`. These identify that specific run, not a promise of byte-identical builds on other systems.

Source seal recipe: SHA-256 of the UTF-8 bytes of lines `path=UPPERCASE_SHA256_OF_FILE_BYTES` joined by LF, no trailing newline. In order: `Cargo.toml`, `Cargo.lock`, `src\index.rs`, `src\model.rs`, `src\lib.rs`, `src\fixture.rs`, `src\bench.rs`, `src\main.rs`, `tests\contract.rs`, `tests\cli.rs`. Documentation and the separate landing are not inputs.

## Not measured

On Linux x86_64, use the same offline commands with a local Rust toolchain and linker. Verify the Unix invalid-argument branch and console UTF-8 output. Neither Linux nor alternate Rust versions were executed in this run. No real speech, inference, native accessibility, graphics, browser, end-to-end latency or hardware acceleration has been verified.
