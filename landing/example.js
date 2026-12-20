// The two films use native video controls and remain paused until played.
(() => {
  "use strict";
  const byId = id => document.getElementById(id);
  const videos = document.querySelectorAll("video");
  for (const video of videos) {
    const play = document.createElement("button");
    play.className = "play";
    play.setAttribute("aria-label", "Play " + video.getAttribute("aria-label"));
    video.controls = false;
    video.after(play);
    play.addEventListener("click", async () => {
      for (const other of videos) if (other !== video) other.pause();
      try {
        await video.play();
        video.controls = true;
        play.hidden = true;
        video.focus({preventScroll:true});
      } catch {
        video.controls = true;
        play.hidden = true;
      }
    });
    video.addEventListener("play", () => {
      for (const other of videos) if (other !== video) other.pause();
    });
    video.addEventListener("ended", () => {
      video.controls = false;
      play.hidden = false;
      video.load();
    });
  }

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
