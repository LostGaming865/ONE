// Writes the rendered page into dist/index.html (plus JSON-LD), so it shows before any script runs.
import fs from "node:fs";
import { pathToFileURL } from "node:url";

const root = new URL("..", import.meta.url);
const { render } = await import(pathToFileURL(new URL(".ssr/entry-server.js", root).pathname).href);
const release = JSON.parse(fs.readFileSync(new URL("src/data/release.json", root), "utf8"));

const page = new URL("dist/index.html", root);
let html = fs.readFileSync(page, "utf8");
const app = render();
const ld = {
  "@context": "https://schema.org",
  "@type": "SoftwareApplication",
  name: "ONE",
  description: "Free sim racing app launcher for Windows: starts and closes your companion apps with your sim.",
  operatingSystem: "Windows 10, Windows 11",
  applicationCategory: "UtilitiesApplication",
  softwareVersion: release.version,
  fileSize: `${Math.round(release.size / 1024)} KB`,
  downloadUrl: "https://github.com/LostGaming865/ONE/releases/latest/download/ONE-Setup.exe",
  url: "https://lostgaming865.github.io/ONE/",
  image: "https://lostgaming865.github.io/ONE/og.png",
  offers: { "@type": "Offer", price: "0", priceCurrency: "EUR" },
};
if (!html.includes("<!--app-->") || !html.includes("<!--ld-json-->")) throw new Error("index.html lost its placeholders");
html = html
  .replace("<!--app-->", () => app)
  .replace("<!--ld-json-->", () => `<script type="application/ld+json">${JSON.stringify(ld).replace(/</g, "\\u003c")}</script>`);
// Inline the stylesheet (about 6 KB gzipped): saves a render-blocking request on slow connections.
// Its font URLs are relative to assets/, so they get that folder in front.
const link = html.match(/<link rel="stylesheet"[^>]*href="\.\/assets\/([^"]+\.css)"[^>]*>/);
if (!link) throw new Error("stylesheet link not found");
const css = fs
  .readFileSync(new URL(`dist/assets/${link[1]}`, root), "utf8")
  .replace(/url\((["']?)\.\/([^)"']+)\1\)/g, "url($1./assets/$2$1)");
if (/url\((["']?)\.\/(?!assets\/)/.test(css)) throw new Error("a relative url() in the CSS was not rewritten");
const font = css.match(/url\(["']?\.\/assets\/(inter-latin-wght-normal-[^)"']+\.woff2)["']?\)/);
const preload = font ? `<link rel="preload" href="./assets/${font[1]}" as="font" type="font/woff2" crossorigin>` : "";
html = html.replace(link[0], () => `${preload}<style>${css}</style>`);
fs.writeFileSync(page, html);
fs.rmSync(new URL(".ssr", root), { recursive: true, force: true });
console.log(`Prerendered ${Math.round(app.length / 1024)} KB of HTML into dist/index.html`);
