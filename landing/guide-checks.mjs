// Run against the ordinary static preview. Never upload a file or trigger a command.
export async function checkGuideTools(page, path, version, check) {
  if (!["/docs", "/releases"].includes(path)) return;
  const requests = [];
  const collect = request => requests.push(request.resourceType());
  page.on("request", collect);
  try {
    if (path === "/docs") {
      const search = page.getByRole("searchbox", { name: "Find a command" });
      const visible = () => page.locator(".examples dt:visible").allTextContents();
      const all = await visible();
      check("complete command list", all.length >= 20);
      await search.fill("UP, scroll");
      check("words in either order", (await visible()).includes("“Scroll up”"));
      await search.fill("reply");
      check("reply finds the composer", (await visible()).includes("“Focus composer”"));
      await search.fill("Alt+B");
      check("command shortcut", (await visible()).includes("“Open launcher”"));
      await search.fill("Alt+N");
      check("shortcut finds dictation", (await visible()).includes("“Dictate see you tomorrow”"));
      await search.fill("zzzxxy");
      check("no results message", !(await visible()).length &&
        (await page.locator("#command-count").textContent()).includes("No matches"));
      await search.press("Escape");
      check("Escape restores commands", (await visible()).length===all.length);
      await search.fill("youtube");
      check("paired terms and descriptions", await page.locator(".examples dt").evaluateAll(terms =>
        terms.every(term => term.hidden===term.nextElementSibling.hidden)));
      await page.getByRole("button", {name:"Clear",exact:true}).click();
      check("clear and return to search", await search.evaluate(e => document.activeElement===e && !e.value)
        && (await visible()).length===all.length);
    } else {
      const input = page.locator("#archive");
      const status = page.locator("#zip-result");
      const waitFor = async state => page.locator('#zip-result[data-state="'+state+'"]').waitFor({timeout:20000});
      const sample = {name:"sample.zip",mimeType:"application/zip",buffer:Buffer.from("example")};
      check("local ZIP input available", await input.isVisible());
      await input.setInputFiles(sample);
      await waitFor("size");
      check("wrong size is rejected", (await status.textContent()).includes("size"));
      if (process.env.BATTO_TEST_ZIP) {
        await input.setInputFiles(process.env.BATTO_TEST_ZIP);
        await waitFor("match");
        check("actual published ZIP matches", (await status.textContent()).includes("v"+version));
        // Corrupt one byte of a browser-only copy. The archive on disk stays untouched.
        await input.evaluate(async e => {
          const file = e.files[0];
          const byte = new Uint8Array(await file.slice(-1).arrayBuffer());
          byte[0] ^= 1;
          const dt = new DataTransfer();
          dt.items.add(new File([file.slice(0,-1), byte], file.name, {type:file.type}));
          e.files = dt.files;
          e.dispatchEvent(new Event("change"));
        });
        await waitFor("mismatch");
        check("same-size change replaces prior match", (await status.textContent()).includes("doesn’t match"));
      }
      await input.setInputFiles([]);
      check("clearing the picker clears the verdict", (await status.textContent())==="");
    }
    check(path+" inputs stay local", requests.length===0);
  } finally {
    page.off("request", collect);
  }
}
