import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";

function initials(name: string) {
  const words = name.split(/[\s\-_(.]+/).filter(Boolean);
  if (words.length === 0) return "?";
  if (words.length === 1) return words[0].slice(0, 2).toUpperCase();
  return (words[0][0] + words[1][0]).toUpperCase();
}

/**
 * How a logo is shown:
 * plain  – it has its own background (shown as is),
 * invert – a black or grey logo on transparent ground (turned light so it shows on the dark UI),
 * tile   – a dark coloured logo on transparent ground (gets a grey tile for contrast).
 */
type Mode = "plain" | "invert" | "tile";
type Prepared = { src: string; mode: Mode };

const cache = new Map<string, Promise<Prepared>>();

const lum = (r: number, g: number, b: number) => (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255;
const sat = (r: number, g: number, b: number) => {
  const max = Math.max(r, g, b), min = Math.min(r, g, b);
  return max === 0 ? 0 : (max - min) / max;
};

/** Cuts away a white or transparent rim around a logo and decides how to show it. */
function analyse(img: HTMLImageElement, original: string): Prepared {
  const w = img.naturalWidth, h = img.naturalHeight;
  if (!w || !h) return { src: original, mode: "plain" };
  const canvas = document.createElement("canvas");
  canvas.width = w;
  canvas.height = h;
  const ctx = canvas.getContext("2d", { willReadFrequently: true });
  if (!ctx) return { src: original, mode: "plain" };
  ctx.drawImage(img, 0, 0);
  const px = ctx.getImageData(0, 0, w, h).data;

  // A white frame (also with round corners) = opaque, almost white pixels that reach the
  // edge. Only when most of the edge is such a frame do they become see-through, so white
  // logos on a transparent ground stay intact; inner white parts of a logo always stay.
  const img2 = ctx.getImageData(0, 0, w, h);
  const isWhite = (k: number) => {
    const i = k * 4;
    return px[i + 3] >= 200 && lum(px[i], px[i + 1], px[i + 2]) > 0.9 && sat(px[i], px[i + 1], px[i + 2]) < 0.08;
  };
  const edge: number[] = [];
  for (let x = 0; x < w; x++) edge.push(x, (h - 1) * w + x);
  for (let y = 1; y < h - 1; y++) edge.push(y * w, y * w + w - 1);
  const seen = new Uint8Array(w * h);
  const queue: number[] = [];
  let cleared = 0;
  const push = (k: number) => {
    if (seen[k] || !isWhite(k)) return;
    seen[k] = 1;
    queue.push(k);
  };
  if (edge.filter(isWhite).length >= edge.length * 0.5) edge.forEach(push);
  while (queue.length) {
    const k = queue.pop()!;
    img2.data[k * 4 + 3] = 0;
    cleared++;
    const x = k % w;
    if (x > 0) push(k - 1);
    if (x < w - 1) push(k + 1);
    if (k >= w) push(k - w);
    if (k < w * (h - 1)) push(k + w);
  }
  ctx.putImageData(img2, 0, 0);
  const data = img2.data;

  let x0 = w, y0 = h, x1 = -1, y1 = -1;
  for (let y = 0; y < h; y++)
    for (let x = 0; x < w; x++)
      if (data[(y * w + x) * 4 + 3] >= 40) {
        if (x < x0) x0 = x;
        if (x > x1) x1 = x;
        if (y < y0) y0 = y;
        if (y > y1) y1 = y;
      }
  if (x1 < 0) return { src: original, mode: "plain" }; // all white: leave it alone

  const cw = x1 - x0 + 1, ch = y1 - y0 + 1;
  let src = original;
  if (cw < w || ch < h || cleared > 0) {
    // Square, so the logo stays centred in its tile.
    const side = Math.max(cw, ch);
    const out = document.createElement("canvas");
    out.width = side;
    out.height = side;
    out.getContext("2d")?.drawImage(canvas, x0, y0, cw, ch, (side - cw) / 2, (side - ch) / 2, cw, ch);
    src = out.toDataURL("image/png");
  }

  // Look at the visible content only.
  let opaque = 0, l = 0, s = 0, total = 0;
  for (let y = y0; y <= y1; y++)
    for (let x = x0; x <= x1; x++) {
      const i = (y * w + x) * 4;
      total++;
      if (data[i + 3] < 77) continue;
      opaque++;
      l += lum(data[i], data[i + 1], data[i + 2]);
      s += sat(data[i], data[i + 1], data[i + 2]);
    }
  if (opaque === 0) return { src, mode: "plain" };
  const transparent = 1 - opaque / total, avgL = l / opaque, avgS = s / opaque;
  // A dark logo that is mostly see-through would vanish on the dark UI.
  if (transparent < 0.25 || avgL >= 0.22) return { src, mode: "plain" };
  return { src, mode: avgS < 0.2 ? "invert" : "tile" };
}

function prepare(icon: string): Promise<Prepared> {
  let p = cache.get(icon);
  if (!p) {
    p = new Promise<Prepared>((resolve) => {
      const img = new Image();
      img.onload = () => {
        try { resolve(analyse(img, icon)); } catch { resolve({ src: icon, mode: "plain" }); }
      };
      img.onerror = () => resolve({ src: icon, mode: "plain" });
      img.src = icon;
    });
    cache.set(icon, p);
  }
  return p;
}

/**
 * The app's logo (from its website) or real Windows icon, or a quiet monochrome
 * letter tile when there is none. White rims are cut away; dark see-through logos
 * are turned light or get a grey tile so they stay visible.
 */
export function AppIcon({ name, icon, className }: { name: string; icon?: string | null; className?: string }) {
  const [failed, setFailed] = useState<string | null>(null);
  const [prepared, setPrepared] = useState<(Prepared & { icon: string }) | null>(null);

  useEffect(() => {
    if (!icon) return;
    let live = true;
    prepare(icon).then((p) => live && setPrepared({ ...p, icon }));
    return () => { live = false; };
  }, [icon]);

  if (icon && failed !== icon) {
    const ready = prepared?.icon === icon ? prepared : null;
    return (
      <img src={ready?.src ?? icon} alt="" draggable={false}
           onError={() => setFailed(icon)}
           className={cn("size-8 shrink-0 rounded-md object-contain", !ready && "opacity-0",
                         ready?.mode === "invert" && "invert", ready?.mode === "tile" && "bg-fog p-[3px]", className)} />
    );
  }
  return (
    <div className={cn("flex size-8 shrink-0 items-center justify-center rounded-md bg-obsidian text-2xs font-medium text-mist shadow-hairline", className)}>
      {initials(name)}
    </div>
  );
}
