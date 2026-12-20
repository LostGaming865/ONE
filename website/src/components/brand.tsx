import { Download } from "lucide-react";
import logos from "@/data/logos.json";
import { formatSize, type Release } from "@/lib/release";

/** The ONE mark: italic race number "1" with speed lines on an acid-lime tile. */
export function Logo({ size = 28, lines = true }: { size?: number; lines?: boolean }) {
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" aria-hidden="true" className="shrink-0">
      <rect width="64" height="64" rx="12" fill="#e4f222" />
      {lines ? (
        <>
          <g transform="translate(7.4 0) skewX(-12)">
            <path d="M30 15h8v34h-8V24.5l-7.5 3v-7.2z" fill="#08090a" />
          </g>
          <g stroke="#08090a" strokeWidth="3" strokeLinecap="round">
            <path d="M11 35.5h6" />
            <path d="M9 41.5h7" />
            <path d="M13 47.5h2" />
          </g>
        </>
      ) : (
        <g transform="translate(32 32) scale(1.22) translate(-33.5 -32)">
          <g transform="translate(7.4 0) skewX(-12)">
            <path d="M30 15h8v34h-8V24.5l-7.5 3v-7.2z" fill="#08090a" />
          </g>
        </g>
      )}
    </svg>
  );
}

export function GitHubMark({ className = "" }: { className?: string }) {
  return (
    <svg viewBox="0 0 16 16" aria-hidden="true" className={className} fill="currentColor">
      <path d="M8 0c4.42 0 8 3.58 8 8a8.013 8.013 0 0 1-5.45 7.59c-.4.08-.55-.17-.55-.38 0-.27.01-1.13.01-2.2 0-.75-.25-1.23-.54-1.48 1.78-.2 3.65-.88 3.65-3.95 0-.88-.31-1.59-.82-2.15.08-.2.36-1.02-.08-2.12 0 0-.67-.22-2.2.82-.64-.18-1.32-.27-2-.27-.68 0-1.36.09-2 .27-1.53-1.03-2.2-.82-2.2-.82-.44 1.1-.16 1.92-.08 2.12-.51.56-.82 1.28-.82 2.15 0 3.06 1.86 3.75 3.64 3.95-.23.2-.44.55-.51 1.07-.46.21-1.61.55-2.33-.66-.15-.24-.6-.83-1.23-.82-.67.01-.27.38.01.53.34.19.73.9.82 1.13.16.45.68 1.31 2.69.94 0 .67.01 1.3.01 1.49 0 .21-.15.45-.55.38A7.995 7.995 0 0 1 0 8c0-4.42 3.58-8 8-8Z" />
    </svg>
  );
}

/** The one lime action of a view: downloads the latest ONE-Setup.exe. */
export function DownloadButton({ release, large = false }: { release: Release; large?: boolean }) {
  return (
    <a href={release.url} className={`btn-lime ${large ? "px-5 py-3 text-[15px]" : ""}`} data-download>
      <Download size={large ? 18 : 16} strokeWidth={2} />
      Download for Windows
      <span className="sr-only">
        (ONE {release.version}, {formatSize(release.size)})
      </span>
    </a>
  );
}

export function ReleaseLine({ release, center = false, className = "" }: { release: Release; center?: boolean; className?: string }) {
  const items = [
    <>
      Version <span className="font-mono text-mist">{release.version}</span>
    </>,
    formatSize(release.size),
    "Windows 10 & 11",
    "No account",
  ];
  const last = (i: number) => (i === items.length - 1 ? "hidden sm:flex" : "flex");
  if (center)
    // Centred: a wrapped line would start with a stray "·", so the dots appear only where it fits on one line.
    return (
      <ul className={`flex flex-wrap items-center justify-center gap-x-3 gap-y-1 text-[13px] text-fog sm:gap-x-0 ${className}`}>
        {items.map((item, i) => (
          <li key={i} className={`items-center whitespace-nowrap ${last(i)}`}>
            {i > 0 && <span className="hidden w-4 text-center text-smoke sm:inline-block" aria-hidden="true">·</span>}
            <span>{item}</span>
          </li>
        ))}
      </ul>
    );
  // Left-aligned: every item carries its dot in front and the wrapper clips the dot of whichever item starts a line.
  return (
    <div className={`overflow-hidden ${className}`}>
      <ul className="-ml-4 flex flex-wrap items-center gap-y-1 text-[13px] text-fog">
        {items.map((item, i) => (
          <li key={i} className={`items-center whitespace-nowrap ${last(i)}`}>
            <span className="inline-block w-4 text-center text-smoke" aria-hidden="true">·</span>
            <span>{item}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** An app's or sim's logo, prepared the same way ONE shows it (dark see-through logos turned light or on a grey tile). */
export function AppLogo({ id, name, size = 16, className = "" }: { id: string; name: string; size?: number; className?: string }) {
  const mode = (logos as Record<string, string>)[id];
  if (!mode)
    return (
      <span
        aria-hidden="true"
        style={{ width: size, height: size, fontSize: Math.round(size * 0.45) }}
        className={`inline-flex shrink-0 items-center justify-center rounded-[3px] bg-obsidian font-medium text-mist shadow-hairline ${className}`}
      >
        {name.replace(/[^A-Za-z0-9 ]/g, "").split(" ").filter(Boolean).slice(0, 2).map((w) => w[0]).join("").toUpperCase()}
      </span>
    );
  return (
    <img
      src={`./logos/${id}.webp`}
      width={size}
      height={size}
      alt=""
      loading="lazy"
      decoding="async"
      className={`shrink-0 rounded-[3px] object-contain ${mode === "invert" ? "invert" : mode === "tile" ? "bg-fog p-px" : ""} ${className}`}
    />
  );
}
