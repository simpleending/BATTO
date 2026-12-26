// Filter the same list visitors can read without JavaScript.
const finder = document.querySelector("#finder");
const search = document.querySelector("#command-search");
const count = document.querySelector("#command-count");
const words = text => text.toLowerCase().match(/[a-z0-9]+/g) || [];
const commands = Array.from(document.querySelectorAll(".examples dt"), term => {
  const description = term.nextElementSibling;
  return { term, description, tokens: words(term.textContent + " " + description.textContent) };
});

function filter() {
  const terms = words(search.value);
  let matches = 0;
  for (const { term, description, tokens } of commands) {
    const match = terms.every(word => tokens.some(token =>
      word.length === 1 ? token === word : token.startsWith(word)
    ));
    term.hidden = description.hidden = !match;
    if (match) matches++;
  }
  count.textContent = matches
    ? matches + (matches === 1 ? " command" : " commands")
    : "No matches. Try “scroll”, “reply” or “Alt + N”.";
}

function clearSearch() {
  search.value = "";
  filter();
  search.focus();
}

search.addEventListener("input", filter);
search.addEventListener("keydown", event => {
  if (event.key === "Escape" && search.value && !event.isComposing) {
    event.preventDefault();
    clearSearch();
  }
});
finder.querySelector("button").addEventListener("click", clearSearch);
window.addEventListener("pageshow", filter);
filter();
finder.hidden = false;
