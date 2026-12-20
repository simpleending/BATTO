// Local preview, no packages or build step. Deliberately not a directory server.
import { createServer } from "node:http";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

const host = "127.0.0.1";
const pages = new Map();
for (const [path, type] of [
  ["index.html", "text/html"], ["style.css", "text/css"], ["example.js", "text/javascript"],
  ["crest.svg", "image/svg+xml"], ["wordmark.svg", "image/svg+xml"], ["shakuhachi.webp", "image/webp"],
  ["../README.md", "text/plain"]
]) {
  const key = path === "../README.md" ? "/README.md" : "/" + path;
  pages.set(key, { type, data: readFileSync(new URL(path, import.meta.url)) });
}
pages.set("/", pages.get("/index.html"));

export function preview(port = 4278) {
  const server = createServer((request, response) => {
    const page = request.headers.host === host + ":" + port ? pages.get(request.url) : undefined;
    if (!page || !["GET", "HEAD"].includes(request.method)) {
      response.writeHead(404).end();
      return;
    }
    response.writeHead(200, {
      "Content-Type": page.type.startsWith("text/") ? page.type + "; charset=utf-8" : page.type,
      "Cache-Control": "no-store",
      "Content-Security-Policy": "default-src 'none'; img-src 'self'; script-src 'self'; style-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'",
      "Referrer-Policy": "no-referrer",
      "X-Content-Type-Options": "nosniff"
    });
    response.end(request.method === "GET" ? page.data : undefined);
  });
  return server.listen(port, host);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  preview().on("listening", () => console.log("BATTO: http://127.0.0.1:4278/  (Ctrl+C to stop)"));
}
