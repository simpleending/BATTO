"""Test-only host for the offline fixture. No live capture or general action channel."""
import sys
import time
from pathlib import Path
from panel import Channel
from speech import Decoder

host = Channel()
decoder = Decoder()
try:
    for trial in range(16):
        i = trial % 4
        expected = ["scroll2", "composer", "scroll-2", "search"][i]
        assert host.pin()
        raw = (Path(sys.argv[1]) / ("phrase%d.pcm" % i)).read_bytes()
        decoder.start()
        start = time.monotonic()
        for k in range(0, len(raw), 640):
            chunk = raw[k:k+640]
            time.sleep(max(0, start+(k+len(chunk))/32000-time.monotonic()))
            decoder.write(chunk)
        released = time.monotonic()
        command = host.propose(decoder.finish())
        decoded = time.monotonic()
        assert command == expected
        # Only this offline test provides a scripted confirmation.
        assert host.apply(command)
        print("TIME", command, round((decoded-released)*1000,2),round((time.monotonic()-released)*1000,2),
              file=sys.stderr, flush=True)
finally:
    decoder.close()
