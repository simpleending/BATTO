// A deliberately small teaching example, not the Rust engine. The only state
// is this page's sample selection. No stored phrases, timers or requests.
(() => {
  "use strict";
  const byId = id => document.getElementById(id);
  const phrase = byId("phrase");
  const confirm = byId("confirm");
  const phase = byId("phase");
  const target = byId("target");
  const reset = byId("reset");
  const sample = byId("demo");
  const examples = ["Notepad", "GitHub"];
  let selection = null;
  let position = 0, previous = 0, direction = 0, oldDirection = 0;
  const moves = new Map([["scroll down", 32], ["down", 32], ["scroll up", -32], ["up", -32],
    ["a little more up", -8], ["up a little", -8], ["a little more down", 8], ["down a little", 8]]);

  function match(raw) {
    const text = raw.trim().toLowerCase().replace(/ +/g, " ");
    if (text === "a little more") {
      if (!direction) return ["Choose", "Up or down?"];
      return ["Ready", direction > 0 ? "Down a bit" : "Up a bit"];
    }
    if (moves.has(text)) {
      const n = moves.get(text);
      return ["Ready", Math.abs(n) === 32 ? (n > 0 ? "Page down" : "Page up") : (n > 0 ? "Down a bit" : "Up a bit")];
    }
    if (text === "send this" || text === "delete account" || text === "checkout") {
      return ["Blocked", "No action"];
    }
    if (text === "open notepad actually github") return ["Ready", "GitHub"];
    const name = text.replace(/^open /, "");
    if (name.length >= 2) {
      for (const label of examples) {
        if (label.toLowerCase() === name) return ["Ready", label];
        if (label.toLowerCase().startsWith(name)) return ["Preview", label];
      }
    }
    return ["No match", "Try open not"];
  }
  function render() {
    const [status, label] = selection ? ["Selected", selection] : match(phrase.value);
    phase.textContent = status;
    sample.style.setProperty("--position", (position + 50) + "%");
    target.textContent = label;
    phase.parentElement.dataset.state = status.toLowerCase();
    confirm.textContent = selection ? "Undo" : "Confirm";
    confirm.disabled = !selection && status !== "Ready";
  }
  function setPhrase(text) {
    selection = null;
    if (text === reset.dataset.phrase) position = previous = direction = oldDirection = 0;
    phrase.value = text;
    render();
  }
  phrase.addEventListener("input", () => {
    selection = null;
    render();
  });
  sample.addEventListener("keydown", event => {
    if (event.key !== "Escape" || event.isComposing) return;
    setPhrase(reset.dataset.phrase);
    phrase.focus();
  });
  for (const button of sample.querySelectorAll("[data-phrase]")) {
    button.addEventListener("click", () => {
      setPhrase(button.dataset.phrase);
      if (!confirm.disabled) confirm.focus();
    });
  }
  confirm.addEventListener("click", () => {
    const [status, label] = match(phrase.value);
    if (selection) {
      selection = null;
      position = previous;
      direction = oldDirection;
    } else if (status === "Ready" && target.textContent === label) {
      selection = label;
      previous = position;
      oldDirection = direction;
      const text = phrase.value.trim().toLowerCase().replace(/ +/g, " ");
      const step = text === "a little more" ? direction * 8 : moves.get(text) || 0;
      direction = Math.sign(step);
      position = Math.max(-49, Math.min(49, position + step));
    }
    render();
  });
  byId("try").addEventListener("click", event => {
    event.preventDefault();
    byId("example").scrollIntoView({block: "center"});
    phrase.focus({preventScroll: true});
    phrase.setSelectionRange(phrase.value.length, phrase.value.length);
  });
  render();
  byId("static-example").hidden = true;
  sample.hidden = false;

  const copy = byId("copy");
  const command = byId("command");
  const notice = byId("notice");
  if (!navigator.clipboard?.writeText) return;
  copy.hidden = false;
  copy.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(command.textContent);
      notice.textContent = "Command copied.";
    } catch {
      const range = document.createRange();
      range.selectNodeContents(command);
      const selection = window.getSelection();
      selection?.removeAllRanges();
      selection?.addRange(range);
      notice.textContent = "Copy the selected command manually.";
    }
  });
})();
