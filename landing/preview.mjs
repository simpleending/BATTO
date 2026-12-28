// Local preview, no packages or build step. Deliberately not a directory server.
import { createServer } from "node:http";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

const host = "127.0.0.1";
const pages = new Map();
for (const [path, type] of [
  ["index.html", "text/html"], ["style.css", "text/css"], ["example.js", "text/javascript"],
  ["navigation.js", "text/javascript"], ["commands.js", "text/javascript"], ["verify.js", "text/javascript"],
  ["crest.svg", "image/svg+xml"], ["wordmark.svg", "image/svg+xml"], ["shakuhachi.webp", "image/webp"],
  ["crane.webp", "image/webp"],
  ["crane-small.webp", "image/webp"], ["flute-small.webp", "image/webp"],
  ["launcher.jpg","image/jpeg"], ["launcher.mp4","video/mp4"],
  ["launcher-start.jpg","image/jpeg"], ["portrait-start.jpg","image/jpeg"],
  ["portrait.jpg","image/jpeg"], ["portrait.mp4","video/mp4"],
  ["voice.png","image/png"], ["scroll.png","image/png"],
  ["wind.svg","image/svg+xml"], ["404.html","text/html"],
  ["robots.txt","text/plain"], ["sitemap.xml","application/xml"],
  ["../README.md", "text/plain"]
]) {
  const key = path === "../README.md" ? "/README.md" : "/" + path;
  pages.set(key, { type, data: readFileSync(new URL(path, import.meta.url)) });
}
pages.set("/", pages.get("/index.html"));
export const readingPages = ["docs", "blog", "releases", "about", "terms", "privacy", "blog/scrolling", "blog/dictation"];
for (const name of readingPages) {
  pages.set("/"+name, {type:"text/html",data:readFileSync(new URL(name+".html",import.meta.url))});
}

export function preview(port = 4278) {
  const server = createServer((request, response) => {
    const page = request.headers.host === host + ":" + port ? pages.get(request.url) : undefined;
    if (!page || !["GET", "HEAD"].includes(request.method)) {
      response.writeHead(404, {"Content-Type":"text/html; charset=utf-8","Cache-Control":"no-store"}).end(request.method==="GET" ? pages.get("/404.html").data : undefined);
      return;
    }
    let data=page.data, status=200;
    if (page.type.startsWith("video/")) {
      response.setHeader("Accept-Ranges","bytes");
      if (request.headers.range) {
        const range=/^bytes=(\d+)-(\d*)$/.exec(request.headers.range);
        const from=range ? Number(range[1]) : data.length;
        const to=range?.[2] ? Math.min(Number(range[2]),data.length-1) : data.length-1;
        if (from>to) return response.writeHead(416,{"Content-Range":"bytes */"+data.length}).end();
        status=206;
        response.setHeader("Content-Range","bytes "+from+"-"+to+"/"+data.length);
        data=data.subarray(from,to+1);
      }
    }
    response.writeHead(status, {
      "Content-Length": data.length,
      "Content-Type": page.type.startsWith("text/") ? page.type + "; charset=utf-8" : page.type,
      "Cache-Control": "no-store",
      "Content-Security-Policy": "default-src 'none'; img-src 'self'; media-src 'self'; script-src 'self'; style-src 'self' 'sha256-Ngvvth3plOsBTn7B8lkGqas66JJgMv74SWTaougjSJk='; base-uri 'none'; frame-ancestors 'none'; form-action 'none'",
      "Referrer-Policy": "no-referrer",
      "X-Content-Type-Options": "nosniff"
    });
    response.end(request.method === "GET" ? data : undefined);
  });
  return server.listen(port, host);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  preview().on("listening", () => console.log("BATTO: http://127.0.0.1:4278/  (Ctrl+C to stop)"));
}
