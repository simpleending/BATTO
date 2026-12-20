"""No UI, microphone, network, playback or external action. Synthetic clips are optional."""
import sys
import time
from pathlib import Path
from speech import Decoder, PHRASES, resolve


def main():
    assert resolve("a little more", "a", None, 3) is None
    assert resolve("again", "b", ("a", 1, 2), 5) is None
    assert resolve("a little more", "a", ("a", -1, 2), 13) is None
    for phrase in PHRASES:
        assert resolve(phrase, "a", ("a", -1, 2), 5) in {"scroll1","scroll-1","scroll2","scroll-2"}
    for phrase in ["send it", "open notepad and send", "pay", "cancel", "delete", "scroll up and send"]:
        assert resolve(phrase, "a", ("a", -1, 2), 5) is None
    print("Linux routing checks passed", len(PHRASES))
    if len(sys.argv) < 2:
        return
    decoder = Decoder()
    try:
        for i, expected in enumerate(["scroll2", "composer", "scroll-2", "search", "scroll-1", "scroll-1", None, None]):
            raw = (Path(sys.argv[1]) / ("phrase%d.pcm" % i)).read_bytes()
            decoder.start()
            for k in range(0, len(raw), 640):
                decoder.write(raw[k:k+640])
            begin = time.monotonic()
            phrase = decoder.finish()
            cmd = resolve(phrase, "a", ("a", -1, 2), 5)
            elapsed = (time.monotonic()-begin)*1000
            print(i, phrase, cmd, expected, round(elapsed,2), flush=True)
            assert cmd == expected
    finally:
        decoder.close()


if __name__ == "__main__":
    main()
