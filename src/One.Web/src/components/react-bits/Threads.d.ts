// Types for the React Bits component in Threads.jsx (https://reactbits.dev/backgrounds/threads),
// kept as the original JS + CSS file so it can be updated from the registry as is.
import type { HTMLAttributes } from "react";

export interface ThreadsProps extends HTMLAttributes<HTMLDivElement> {
  /** CSS colour or [r, g, b] from 0 to 1. */
  color?: string | [number, number, number];
  accentColor?: string | [number, number, number];
  amplitude?: number;
  distance?: number;
  enableMouseInteraction?: boolean;
  lineCount?: number;
  thickness?: number;
  softness?: number;
  speed?: number;
  waves?: number;
  split?: number;
  fray?: number;
  angle?: number;
  seed?: number;
  parting?: number;
  taper?: number;
  brightness?: number;
  fade?: number;
  opacity?: number;
  /** Stops the animation (the last frame stays). */
  paused?: boolean;
  /** ONE: draw at most this often per second (0 = every screen frame). */
  maxFps?: number;
}

declare const Threads: (props: ThreadsProps) => JSX.Element;
export default Threads;
