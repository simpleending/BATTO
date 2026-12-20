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

function update() {
  if (!visible || document.hidden || reduced.matches) {
    film.pause();
  } else if (!film.ended) {
    film.play().catch(() => {}); // Leave the poster in place if autoplay is blocked.
  }
}
document.addEventListener("visibilitychange", update);
reduced.addEventListener("change", update);
new IntersectionObserver(([entry]) => {
  visible = entry.intersectionRatio >= 0.75 || entry.intersectionRect.height >= innerHeight * 0.6;
  update();
}, {threshold: Array.from({length: 21}, (_, i) => i / 20)}).observe(film);
