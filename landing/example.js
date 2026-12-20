const film = document.querySelector("video");
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
// Use the portrait composition on phones. Keep the current film through rotation once playback starts.
const phone = matchMedia("(max-width: 36rem)");
function chooseFilm() {
  if (film.currentTime || !film.paused) return;
  const name = phone.matches ? "portrait" : "launcher";
  // Show the result for reduced motion and the exact opening shot for playback.
  film.poster = "/" + name + (reduced.matches ? ".jpg" : "-start.jpg");
  if (film.classList.contains("portrait") === phone.matches) return;
  film.classList.toggle("portrait", phone.matches);
  film.src = "/" + name + ".mp4";
}
chooseFilm();
phone.addEventListener("change", chooseFilm);

function update() {
  if (document.hidden || reduced.matches || film.ended) return film.pause();
  // A motion or viewport change can arrive before the latest intersection notification.
  const rect = film.getBoundingClientRect();
  const shown = Math.min(innerHeight, rect.bottom) - Math.max(0, rect.top);
  // Give the decoder a head start as the visitor scrolls toward the film.
  if (scrollY > 0 && shown >= rect.height * 0.2 && !navigator.connection?.saveData && film.preload === "none") {
    film.preload = "auto";
  }
  if (shown < Math.min(rect.height * 0.75, innerHeight * 0.6)) return film.pause();
  if (film.paused) film.play().catch(() => {}); // Keep the poster if autoplay is blocked.
}
document.addEventListener("visibilitychange", update);
reduced.addEventListener("change", () => { chooseFilm(); update(); });
new IntersectionObserver(update, {threshold: Array.from({length: 21}, (_, i) => i / 20)}).observe(film);
