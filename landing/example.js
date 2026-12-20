// Keep the native player available when JavaScript is disabled.
(() => {
  "use strict";
  const byId = id => document.getElementById(id);
  const video = document.querySelector("video");
  const play = document.createElement("button");
  play.className = "play";
  play.textContent = "Play · 0:13";
  play.setAttribute("aria-label", "Play the 13-second keyboard and voice demo");
  video.controls = false;
  video.after(play);
  play.addEventListener("click", async () => {
    try { await video.play(); }
    catch { /* Native controls let the viewer retry. */ }
    video.controls = true;
    play.hidden = true;
    video.focus({preventScroll:true});
  });
  video.addEventListener("ended", () => {
    const returnFocus = document.activeElement === video;
    video.controls = false;
    play.hidden = false;
    video.currentTime = 0;
    if (returnFocus) play.focus({preventScroll:true});
  });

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
