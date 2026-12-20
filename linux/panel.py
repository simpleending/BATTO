"""BATTO's Linux preview. Started only by the opt-in private browser host."""
import os
from pathlib import Path
import select
import subprocess
import sys
import time

from speech import Decoder, resolve


class Channel:
    def __init__(self):
        self.number = 0
        self.token = None
        self.last = None
        self.broken = False

    def request(self, verb):
        if self.broken:
            return "no"
        deadline = int(time.time()*1000) + 650
        print(self.number, verb, deadline, flush=True)
        if not select.select([sys.stdin], [], [], .85)[0]:
            self.broken = True
            return "no"
        reply = sys.stdin.readline(80).strip()
        if not reply:
            self.broken = True
        return reply

    def pin(self):
        self.number += 1
        parts = self.request("pin").split()
        self.token = parts[0] if len(parts) == 2 else None
        return self.token is not None

    def propose(self, phrase):
        return resolve(phrase, self.token, self.last, time.monotonic())

    def apply(self, verb):
        if not self.token or verb not in ("composer","search","scroll2","scroll-2","scroll1","scroll-1"):
            return False
        ok = self.request(verb) == "ok"
        if ok and verb.startswith("scroll"):
            self.last = (self.token, -1 if "-" in verb else 1, time.monotonic())
        else:
            self.last = None
        self.token = None
        return ok


def main():
    import gi
    gi.require_version("Gtk", "3.0")
    from gi.repository import Gtk, GLib, Gdk
    decoder = Decoder()
    host = Channel()
    win = Gtk.Window(title="BATTO · Private browser")
    win.set_accept_focus(False)
    win.set_focus_on_map(False)
    win.set_keep_above(True)
    win.set_resizable(False)
    win.set_border_width(14)
    root = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=10)
    win.add(root)
    status = Gtk.Label(label="Microphone off · Hold to speak, release to preview")
    root.add(status)
    row = Gtk.Box(spacing=8)
    root.add(row)
    hold = Gtk.Button(label="Hold to talk")
    approve = Gtk.Button(label="Confirm")
    cancel = Gtk.Button(label="Stop")
    approve.set_sensitive(False)
    active = None
    pending = None
    expiry = 0
    remain = b""
    started = False
    generation = 0
    size = 0

    def close_audio():
        nonlocal active
        if active is not None:
            child, active = active, None
            if child.poll() is None:
                child.terminate()
            try:
                child.wait(timeout=.3)
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait()
            child.stdout.close()

    def stop(message="Microphone off"):
        nonlocal started, pending, generation
        generation += 1
        close_audio()
        if started:
            decoder.finish()
            started = False
        pending = None
        approve.set_sensitive(False)
        status.set_text(message)

    def preview(verb):
        nonlocal pending, expiry
        words = {"composer":"Focus composer", "search":"Focus search", "scroll2":"Scroll down",
                 "scroll-2":"Scroll up", "scroll1":"Down a little", "scroll-1":"Up a little"}
        if verb not in words:
            stop("No match · Try “scroll down” or “focus search”")
            return
        pending = verb
        expiry = time.monotonic()+8
        status.set_text(words[verb]+"?   ·   Microphone off")
        approve.set_sensitive(True)

    def read():
        nonlocal size, remain
        try:
            data = os.read(active.stdout.fileno(), 65536)
        except BlockingIOError:
            return True
        if not data:
            return False
        size += len(data)
        if size > 320000:
            return False
        chunk = remain + data
        n = len(chunk) & ~1
        remain = chunk[n:]
        if n:
            decoder.write(chunk[:n])
        return True

    def monitor(token):
        if generation != token or active is None:
            return False
        try:
            if not win.get_mapped() or time.monotonic() >= expiry or active.poll() is not None or not read():
                stop("Stopped · Check microphone or try again")
                return False
            return True
        except (OSError, RuntimeError):
            stop("Audio interrupted · Try again")
            return False

    def start(_):
        nonlocal started, active, expiry, generation, size, remain
        stop()
        if not win.get_mapped() or not host.pin():
            stop("Keep one BATTO tab in front")
            return
        if not Path("/usr/bin/parec").is_file():
            stop("Voice requires pulseaudio-utils")
            return
        status.set_text("Listening   ·   Release to preview   ·   Esc to stop")
        size, remain = 0, b""
        expiry = time.monotonic()+10
        token = generation

        def open_after_paint():
            nonlocal active, started
            if token != generation or not win.get_mapped():
                return False
            try:
                decoder.start()
                started = True
                active = subprocess.Popen(["/usr/bin/parec","--raw","--rate=16000","--format=s16le",
                                           "--channels=1","--latency-msec=40","--client-name=BATTO"],
                                          stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL)
                os.set_blocking(active.stdout.fileno(), False)
                GLib.timeout_add(20, monitor, token)
            except (OSError, RuntimeError):
                stop("Microphone unavailable")
            return False
        GLib.timeout_add(40, open_after_paint)

    def release(_):
        nonlocal started
        if not active:
            stop()
            return
        try:
            ready = active.poll() is None and read() and size >= 4800 and not remain
            close_audio()
            phrase = decoder.finish()
            started = False
            if ready and host.request("check") == "ok":
                preview(host.propose(phrase))
            else:
                stop("Stopped · Check the original tab and try again")
        except (OSError, RuntimeError):
            stop("Audio interrupted")

    def approve_action(_):
        if pending and time.monotonic()<expiry and host.apply(pending):
            stop("Done   ·   Microphone off")
        else:
            stop("Could not verify the original target")

    def check():
        if active or pending:
            if time.monotonic() >= expiry or host.request("check") != "ok":
                stop("Stopped · Hold again to retry")
        if host.broken:
            win.destroy()
            return False
        return True

    def manual(verb):
        stop()
        if host.pin() and host.apply(verb):
            stop("Done   ·   Microphone off")
        else:
            stop("Check the active BATTO tab")

    hold.connect("pressed", start)
    hold.connect("released", release)
    approve.connect("clicked", approve_action)
    cancel.connect("clicked", lambda _: stop())
    for button in [hold, approve, cancel]:
        row.add(button)
    quick = Gtk.Box(spacing=8)
    root.add(quick)
    for text, verb in [("↑","scroll-2"),("↓","scroll2"),("Search","search"),("Composer","composer")]:
        button = Gtk.Button(label=text)
        button.connect("clicked", lambda _, key=verb: manual(key))
        quick.add(button)
    win.connect("key-press-event", lambda _, e: stop() if e.keyval == Gdk.KEY_Escape else False)
    win.connect("unmap", lambda *_: stop())
    win.connect("destroy", lambda *_: Gtk.main_quit())
    GLib.timeout_add(180, check)
    win.show_all()
    try:
        Gtk.main()
    finally:
        stop()
        decoder.close()


if __name__ == "__main__":
    main()
