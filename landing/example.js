// Run once in view. A deliberate pause survives scrolling and tab switches.
const film = document.querySelector("video");
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
let visible = false;
let manual = false;
let paused = false;

function update() {
  if (!visible || document.hidden || paused || (reduced.matches && !manual)) {
    film.pause();
  } else if (!film.ended) {
    film.play().catch(() => {}); // The poster remains available when autoplay is blocked.
  }
}
function toggle() {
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
document.addEventListener("visibilitychange", update);
reduced.addEventListener("change", () => { manual = false; update(); });
new IntersectionObserver(([entry]) => {
  visible = entry.intersectionRatio >= 0.75 || entry.intersectionRect.height >= innerHeight * 0.6;
  update();
}, {threshold: Array.from({length: 21}, (_, i) => i / 20)}).observe(film);
