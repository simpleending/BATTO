# The intent boundary

A session owns an indexed, bounded snapshot of an **in-memory test surface**. Its sole effect is selecting one fixture row. It has no OS handle, browser handle, executable string or audio source. The binary links no third-party crate. No service is started.

Two designs were considered:

1. Independently running a scorer, UI emitter and executor against a shared mutable scene. Fast in an ideal case, but a stale scorer can race a changed target or issue an old click after cancellation.
2. A single session owns the generation, immutable snapshot, preview and selected node. Workers receive a cancellable, scoped shortlist and can only propose a row. Inputs and responses are applied in order at the session boundary. This is the chosen design. A later UI can keep the session in one actor without making any worker an executor.

## Invariants to test

- A turn has an opaque identity. Only strictly increasing sequence numbers are accepted. A final hypothesis seals the turn. Starting a new turn, changing scenes, correcting the query, cancelling or selecting invalidates pending work.
- A partial may highlight a safe visible fixture row. A final can only prepare a preview. No ending silence, candidate, grammar completion or model callback can confirm it.
- Context includes surface, document, revision and the full target identity. Re-read it on commit. A matching short ID alone proves nothing. Consume the ticket once. Undo affects only the fixture.
- Only enabled, visible, allowlisted preview targets can reach the advisory model. Its grammar returns one shortlist slot or abstains. Identity, timeout, cancellation and membership checks happen locally. A response never calls commit or bypasses manual disambiguation.
- Untrusted labels are data, never instructions. Prompt fields are limited and normalized. Never infer action safety from a verb alone. Insufficient, unavailable and unsafe results are different outcomes.

## Source map

- src/index.rs: resident fixture vocabulary and progressive ranker.
- src/lib.rs: serial state owner and scoped confirmation.
- src/model.rs: constrained worker request, cooperative cancellation and strict decoding.
- src/main.rs: fixture demo, console, replay, benchmark and model probe.
- src/ingress.rs and src/replay.rs: generated levels, scripted hypothesis events and a read-only HUD. The actual microphone is always off.
- src/browser.rs and examples/thread_fixture.rs: separately scoped, single-use suggestions for one [local browser fixture](browser.md). No general-purpose execution endpoint.
- examples/local_trial.rs: fixed, synthetic shortlist challenges over standard I/O. The optional external test host, not the example, owns authorization, transport timeout and cleanup.
- tests/: behavioral and entry-point checks.

No external integration is authorized by the presence of these types. Before replacing the fixture, isolate the executor, require a user-selected surface and revalidate against the actual platform identity on the same UI thread immediately before every effect. Browser focus, scrolling and typing can trigger site code. None are safe speculative effects.
