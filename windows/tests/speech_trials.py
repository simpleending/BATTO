"""Optional CPU experiment on check.ps1 -Samples only. Never captures or executes text."""
from pathlib import Path
from time import perf_counter
import re
import sys
import numpy as np
import sherpa_onnx as sherpa


def compare(samples, root):
    requests = (samples / "samples.txt").read_text(encoding="utf-8").splitlines()
    clips = [np.fromfile(samples / f"{i}.pcm", dtype="<i2").astype("float32") / 32768 for i in range(len(requests))]
    assert len(clips) == 26 and all(0 < len(x) < 160000 for x in clips)
    kws = root / "kws"
    keys = samples / "keywords.txt"
    keys.write_text("▁HE Y ▁BA T T O\n▁HE LL O ▁AT LA S\n", encoding="utf-8")
    for threshold in (.25, .45):
        spotter = sherpa.KeywordSpotter(
            **{name: str(next(kws.glob(name + "-*.int8.onnx"))) for name in ["encoder", "decoder", "joiner"]},
            keywords_file=str(keys), tokens=str(kws / "tokens.txt"), num_threads=1, keywords_threshold=threshold)
        wakes = []
        for i, pcm in enumerate(clips):
            stream = spotter.create_stream()
            stream.accept_waveform(16000, np.pad(pcm, (0, 14400)))
            while spotter.is_ready(stream):
                spotter.decode_stream(stream)
                word = spotter.get_result(stream)
                if word:
                    wakes.append((i, word))
                    break
        print("wake", threshold, wakes, "positive clips 10..17")
    config = sherpa.VadModelConfig()
    config.silero_vad.model = str(root / "silero_vad.onnx")
    config.silero_vad.min_silence_duration = .30
    config.silero_vad.min_speech_duration = .12
    config.sample_rate = 16000
    vad = sherpa.VoiceActivityDetector(config, buffer_size_in_seconds=12)
    rng = np.random.default_rng(27)
    tests = clips + [np.zeros(32000), rng.normal(0, .01, 32000), .01 * np.sin(np.arange(32000) * 2 * np.pi * 110 / 16000)]
    for noisy in [False, True]:
        found, delays = [], []
        for i, pcm in enumerate(tests):
            vad.reset()
            data = np.pad(pcm, (3200, 16000))
            if noisy:
                data = data + rng.normal(0, .008, len(data))
            data = data.astype("float32")
            for start in range(0, len(data)-512, 512):
                vad.accept_waveform(data[start:start+512])
                if not vad.empty():
                    found.append(i)
                    if i < len(clips):
                        last = np.flatnonzero(np.abs(pcm) > .012)[-1]
                        delays.append((start + 512 - 3200 - last) / 16)
                    break
        print("Silero noise", noisy, "detected", found, "end ms p50/p95", np.percentile(delays, [50, 95]))
    ws = str(root / "asr" / "tiny.en-")
    engine = sherpa.OfflineRecognizer.from_whisper(encoder=ws+"encoder.int8.onnx", decoder=ws+"decoder.int8.onnx",
                                                   tokens=ws+"tokens.txt", num_threads=1)
    for pad in (0, 16000):
        transcribe(engine, clips, requests, pad)


def transcribe(engine, clips, requests, pad):
    times, hits = [], []
    for i, pcm in enumerate(clips):
        start = perf_counter()
        s = engine.create_stream()
        s.accept_waveform(16000, np.pad(pcm, (0, pad)))
        engine.decode_stream(s)
        times.append(1000 * (perf_counter() - start))
        result = re.sub(r"[^a-z0-9 ]", "", s.result.text.strip().lower())
        if result == requests[i].lower():
            hits.append(i)
        else:
            print("Whisper difference", i, result)
    print("Whisper padding", pad, "exact", len(hits), hits, "decode ms p50/p95", np.percentile(times, [50, 95]))


if __name__ == "__main__":
    compare(Path(sys.argv[1]), Path(sys.argv[2]))
