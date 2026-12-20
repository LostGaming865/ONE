import { useRef, useState } from "react";

/**
 * Shows a change right away and keeps it while ONE saves it, so quick clicks build on each other
 * instead of on the last list ONE sent. Once nothing is being saved, ONE's value counts again.
 */
export function useSaving<T>(saved: T) {
  const [value, setValue] = useState(saved);
  const [base, setBase] = useState(saved);
  const pending = useRef(0);
  if (saved !== base && pending.current === 0) {
    setBase(saved);
    setValue(saved);
  }
  const save = (next: T, send: (v: T) => Promise<unknown>) => {
    setValue(next);
    pending.current++;
    return send(next).finally(() => { pending.current--; });
  };
  return [value, save] as const;
}
