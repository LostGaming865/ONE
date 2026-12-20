import { useEffect, useState } from "react";
import baked from "@/data/release.json";

export const REPO = "LostGaming865/ONE";
export const REPO_URL = `https://github.com/${REPO}`;
/** Always the newest setup: GitHub redirects this to the asset of the latest release. */
export const DOWNLOAD_URL = `${REPO_URL}/releases/latest/download/ONE-Setup.exe`;
export const RELEASES_URL = `${REPO_URL}/releases`;

export interface Release {
  version: string;
  size: number;
  published: string;
  /** Where the download buttons point. */
  url: string;
}

/** Latest release: the values baked in at build time, refreshed from GitHub in the browser. */
export function useRelease(): Release {
  const [release, setRelease] = useState<Release>({ ...baked, url: DOWNLOAD_URL });
  useEffect(() => {
    const ctrl = new AbortController();
    fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { signal: ctrl.signal, headers: { Accept: "application/vnd.github+json" } })
      .then((r) => (r.ok ? r.json() : null))
      .then((r) => {
        if (!r?.tag_name) return;
        type Asset = { name: string; size: number; browser_download_url: string };
        const assets: Asset[] = r.assets ?? [];
        const asset = assets.find((a) => a.name === "ONE-Setup.exe");
        // Normally the fixed "latest" link. If a release ever lacks ONE-Setup.exe, that link would be a 404:
        // then use another .exe of the release, or its release page.
        const other = asset ? undefined : assets.find((a) => /\.exe$/i.test(a.name));
        const github = (u: unknown) => (typeof u === "string" && u.startsWith(`${REPO_URL}/`) ? u : undefined);
        setRelease({
          version: String(r.tag_name).replace(/^v/, ""),
          size: (asset ?? other)?.size ?? 0,
          published: r.published_at,
          url: asset ? DOWNLOAD_URL : github(other?.browser_download_url) ?? github(r.html_url) ?? RELEASES_URL,
        });
      })
      .catch(() => {});
    return () => ctrl.abort();
  }, []);
  return release;
}

export const formatSize = (bytes: number) => (bytes > 0 ? `${(bytes / 1024 / 1024).toFixed(1)} MB` : "about 1 MB");

/** Same text on the server and in every browser (fixed locale and time zone), so hydration matches. */
export const formatDate = (iso: string) =>
  new Intl.DateTimeFormat("en", { month: "short", day: "numeric", year: "numeric", timeZone: "UTC" }).format(new Date(iso));
