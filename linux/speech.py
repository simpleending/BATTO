"""Offline Ubuntu 24.04 speech preview. Requires libpocketsphinx3 and pocketsphinx-en-us."""
import ctypes as c
from pathlib import Path

NAVIGATION = Path(__file__).resolve().parents[1] / "windows" / "navigation.txt"
MODEL = Path("/usr/share/pocketsphinx/model/en-us")
PHRASES = {}
for line in NAVIGATION.read_text(encoding="utf8").splitlines():
    step, *aliases = line.split("|")
    PHRASES.update({phrase: int(step) for phrase in aliases})
FOCUS = {"focus search": "search", "focus search box": "search",
         "focus composer": "composer", "write this": "composer"}
REFUSE = {"stop", "cancel", "send", "send it", "open notepad and send", "delete", "pay",
          "do not scroll", "don't scroll", "do not scroll down", "scroll down and send"}


def resolve(phrase, token, last, now):
    if phrase in FOCUS:
        return FOCUS[phrase]
    step = PHRASES.get(phrase)
    if step in (0, 3):
        if not last or token != last[0] or not 0 <= now - last[2] <= 10:
            return None
        step = last[1] * (1 if step == 0 else 2)
    return "scroll" + str(step) if step in (-2, -1, 1, 2) else None


class Decoder:
    """One local, constrained decoder. Never a source of action authority."""
    def __init__(self):
        ps = self.ps = c.CDLL("libpocketsphinx.so.3")
        base = c.CDLL("libsphinxbase.so.3")
        pointer, string, integer = c.c_void_p, c.c_char_p, c.c_int

        def bind(func, restype, *args):
            func.restype, func.argtypes = restype, args

        bind(ps.ps_args, pointer)
        bind(base.cmd_ln_parse_r, pointer, pointer, pointer, integer, c.POINTER(string), integer)
        bind(base.cmd_ln_free_r, integer, pointer)
        bind(ps.ps_init, pointer, pointer)
        bind(ps.ps_set_jsgf_string, integer, pointer, string, string)
        bind(ps.ps_set_search, integer, pointer, string)
        bind(ps.ps_start_utt, integer, pointer)
        bind(ps.ps_process_raw, integer, pointer, string, c.c_size_t, integer, integer)
        bind(ps.ps_end_utt, integer, pointer)
        bind(ps.ps_get_hyp, string, pointer, c.POINTER(c.c_int32))
        bind(ps.ps_free, integer, pointer)
        args = ["batto", "-hmm", str(MODEL / "en-us"), "-dict", str(MODEL / "cmudict-en-us.dict"),
                "-samprate", "16000", "-logfn", "/dev/null"]
        self.argv = (string * len(args))(*(arg.encode() for arg in args))
        config = base.cmd_ln_parse_r(None, ps.ps_args(), len(args), self.argv, 1)
        if not config:
            raise RuntimeError("No local English speech configuration")
        self.handle = ps.ps_init(config)
        base.cmd_ln_free_r(config)
        if not self.handle:
            raise RuntimeError("Missing local English acoustic model")
        choices = sorted(set(PHRASES) | set(FOCUS) | REFUSE)
        grammar = "#JSGF V1.0;\ngrammar navigation;\npublic <move> = " + " | ".join(choices) + ";"
        if ps.ps_set_jsgf_string(self.handle, b"local", grammar.encode()) < 0 or ps.ps_set_search(self.handle, b"local") < 0:
            self.close()
            raise RuntimeError("Command grammar unavailable")

    def start(self):
        if self.ps.ps_start_utt(self.handle) < 0:
            raise RuntimeError("Speech unavailable")

    def write(self, chunk):
        if len(chunk) % 2 or self.ps.ps_process_raw(self.handle, chunk, len(chunk)//2, 0, 0) < 0:
            raise RuntimeError("Invalid audio")

    def finish(self):
        if self.ps.ps_end_utt(self.handle) < 0:
            return ""
        result = self.ps.ps_get_hyp(self.handle, None)
        return result.decode("ascii") if result else ""

    def close(self):
        if self.handle:
            self.ps.ps_free(self.handle)
            self.handle = None
