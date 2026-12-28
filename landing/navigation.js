addEventListener("pageswap", ({ activation, viewTransition }) => {
  if (!viewTransition) return;

  // A history entry can have a null URL when the browser restores a cached page.
  if (activation?.navigationType !== "traverse" && activation?.entry.url) {
    const target = new URL(activation.entry.url);
    if (!target.hash && target.pathname !== location.pathname) {
      // Don't pull an offscreen heading or print through the masthead from a footer link.
      if (scrollY > 0 && !target.pathname.startsWith("/blog/")) viewTransition.types?.add("scrolled");
      return;
    }
  }

  // Skipping rejects ready, which can surface when Back restores this document.
  viewTransition.ready.catch(error => {
    if (error.name !== "AbortError") throw error;
  });
  viewTransition.skipTransition();
});
