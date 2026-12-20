// Bakes the latest release (version, size, date) into the page so it is right even before
// the browser asks GitHub. If GitHub can't be reached, the last known values stay.
import fs from "node:fs";

const file = new URL("../src/data/release.json", import.meta.url);
try {
  const res = await fetch("https://api.github.com/repos/LostGaming865/ONE/releases/latest", {
    headers: { Accept: "application/vnd.github+json", "User-Agent": "one-website-build" },
  });
  if (!res.ok) throw new Error(`GitHub answered ${res.status}`);
  const r = await res.json();
  const asset = r.assets.find((a) => a.name === "ONE-Setup.exe") ?? r.assets.find((a) => /setup.*\.exe$/i.test(a.name));
  const release = { version: r.tag_name.replace(/^v/, ""), size: asset?.size ?? 0, published: r.published_at };
  fs.writeFileSync(file, JSON.stringify(release, null, 2) + "\n");
  console.log("Latest release:", release);
} catch (e) {
  console.warn("Could not read the latest release, keeping", fs.readFileSync(file, "utf8").trim(), "-", e.message);
}
