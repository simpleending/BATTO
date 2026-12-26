// Use the exact digest shown on the page. The browser reads just the selected file.
const picker = document.querySelector("#archive");
const result = document.querySelector("#zip-result");
const digest = document.querySelector("#verify .digest");
const version = document.querySelector("#verify strong").textContent.trim();
const expected = digest.textContent.trim();
const size = Number(digest.dataset.bytes);

function report(state, text) {
  result.dataset.state = state;
  result.textContent = text;
}

function clear() {
  picker.value = "";
  report("", "");
}

async function verify() {
  const file = picker.files[0];
  if (!file) return clear();
  // Reject other sizes before allocating a buffer for the archive.
  if (file.size !== size) {
    report("size", "Wrong file size for " + version + ". Check that the ZIP finished downloading.");
    return;
  }

  report("pending", "Checking the ZIP on this device…");
  try {
    const hash = await crypto.subtle.digest("SHA-256", await file.arrayBuffer());
    if (file !== picker.files[0]) return;
    const actual = Array.from(new Uint8Array(hash), byte => byte.toString(16).padStart(2, "0")).join("");
    if (actual === expected) {
      report("match", "SHA-256 matches the published " + version + " ZIP.");
    } else {
      report("mismatch", "SHA-256 doesn’t match " + version + ". Don’t run this file. Download a fresh copy from this release.");
    }
  } catch {
    if (file === picker.files[0]) report("error", "Couldn’t check this file. Try the PowerShell instructions below.");
  }
}

if (window.crypto?.subtle && typeof File.prototype.arrayBuffer === "function" &&
    /^[a-f0-9]{64}$/.test(expected) && Number.isSafeInteger(size) && size > 0) {
  // Clear the previous verdict even if the visitor cancels the next picker.
  picker.addEventListener("click", clear);
  picker.addEventListener("change", verify);
  window.addEventListener("pagehide", clear);
  clear();
  document.querySelector("#zip-check").hidden = false;
}
