let initialY = null;
function startPosition() {
  if (initialY !== null && scrollY !== initialY) {
    removeEventListener('resize', startPosition);
    return;
  }
  scrollTo(0, 3 * innerHeight);
  initialY = scrollY;
  measure();
}
addEventListener('resize', startPosition);
addEventListener('scroll', () => {
  if (scrollY !== initialY) removeEventListener('resize', startPosition);
});
startPosition();
