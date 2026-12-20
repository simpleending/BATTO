// Run once in view. A deliberate pause survives scrolling and tab switches.
const film = document.querySelector("video");
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
// Use the portrait composition on phones. Keep the current film through rotation once playback starts.
const phone = matchMedia("(max-width: 36rem)");
function chooseFilm() {
  if (film.currentTime || !film.paused || film.classList.contains("portrait") === phone.matches) return;
  const name = phone.matches ? "portrait" : "launcher";
  film.classList.toggle("portrait", phone.matches);
  film.poster = "/" + name + ".jpg";
  film.src = "/" + name + ".mp4";
}
chooseFilm();
phone.addEventListener("change", chooseFilm);
let visible = false;
let manual = false;
let paused = false;
let holdAt = Infinity;

function update() {
  if (!visible || document.hidden || paused || (reduced.matches && !manual)) {
    film.pause();
  } else if (!film.ended) {
    film.play().catch(() => {}); // The poster remains available when autoplay is blocked.
  }
}
function toggle() {
  holdAt = Infinity;
  manual = true;
  paused = !film.paused;
  if (film.ended) film.currentTime = 0;
  if (paused) film.pause();
  else film.play().catch(() => {});
}
const toggleFilm = document.createElement("button");
toggleFilm.type = "button";
toggleFilm.setAttribute("aria-describedby", "description");
film.after(toggleFilm);
toggleFilm.setAttribute("aria-controls", film.id);
function label() {
  toggleFilm.setAttribute("aria-label", (film.ended ? "Replay" : film.paused ? "Play" : "Pause") + " the hands-free demo");
}
label();
for (const event of ["play", "pause", "ended"]) film.addEventListener(event, label);
toggleFilm.addEventListener("click", toggle);
const cues = document.querySelector(".cues");
const watch = document.querySelector("#try");
const chapters = [...cues.querySelectorAll("button")];

// Each line starts at the spoken cue, before the result is shown.
const lines = [
  [0, "Open launcher", "The panel opens over your window."],
  [5.2, "Launch Chrome", "Chrome opens a new tab."],
  [10, "Open a website", "The Websites list opens."],
  [12.9, "GitHub", "The browser opens github.com."],
  [16.5, "Open pull requests", "Your pull request list opens."],
  [19, "Open Reddit", "The browser opens reddit.com."],
  [22.1, "Open the Codex subreddit", "Reddit goes straight to r/codex."],
  [26, "Scroll down", "The page moves down."],
  [29.4, "A little more", "The page moves a shorter distance."],
  [31.8, "Focus search", "The cursor moves to the search field."],
  [34.95, "Open example dot com", "BATTO asks before opening a new site."],
  [38.45, "Yes", "The browser opens example.com."],
  [42.5, "Stop", "The microphone turns off."]
];
const caption = document.querySelector(".caption");
let current;
function markChapter() {
  if (film.currentTime >= holdAt) {
    paused = true;
    film.pause();
    // timeupdate can arrive a few frames late, already inside the next transition.
    film.currentTime = holdAt;
    holdAt = Infinity;
  }
  const line = lines.findLast(([at]) => film.currentTime >= at);
  if (!line || line === current) return;
  current = line;
  const [time, command, result] = line;
  caption.querySelector("q").textContent = command;
  caption.querySelector("span").textContent = result;
  if (!reduced.matches && !film.paused) {
    caption.querySelector("svg").animate(
      [{clipPath:"inset(0 100% 0 0)"}, {clipPath:"inset(0)"}],
      {duration:420, easing:"ease-out"}
    );
  }
  for (const cue of chapters) {
    if (time === Number(cue.dataset.at)) cue.setAttribute("aria-current", "true");
    else cue.removeAttribute("aria-current");
  }
}
function playFrom(time, end = Infinity) {
  holdAt = end;
  manual = true;
  paused = false;
  film.currentTime = time;
  markChapter();
  document.querySelector("#example").scrollIntoView({block:"start"});
  film.play().catch(() => {});
}
for (const cue of chapters) {
  cue.setAttribute("aria-controls", film.id);
  cue.setAttribute("aria-label", cue.textContent + " — watch this command");
  cue.addEventListener("click", () => playFrom(Number(cue.dataset.at), Number(cue.dataset.hold || Infinity)));
}
watch.setAttribute("aria-label", "Play the full hands-free demo, 47 seconds");
watch.href = "#example";
watch.addEventListener("click", event => {
  if (!event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey) playFrom(0);
});
film.addEventListener("timeupdate", markChapter);
markChapter();
caption.hidden = false;
cues.hidden = false;
document.addEventListener("visibilitychange", update);
reduced.addEventListener("change", () => { manual = false; update(); });
new IntersectionObserver(([entry]) => {
  visible = entry.intersectionRatio >= 0.75 || entry.intersectionRect.height >= innerHeight * 0.6;
  update();
}, {threshold: Array.from({length: 21}, (_, i) => i / 20)}).observe(film);
