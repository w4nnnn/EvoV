import { useEffect, useRef } from 'react';
import type { RefObject } from 'react';

export interface SmoothWheelScrollOptions {
  /** Pixel step multiplier for pixel-mode wheel events (default 1.15). */
  pixelScale?: number;
  /** Row height in pixels used when a wheel event arrives in line mode (default 96). */
  lineHeightPx?: number;
  /** Exponential damping stiffness per second (higher = snappier stop, default 18). */
  stiffness?: number;
  /** Resets scroll position & cancels momentum whenever this key changes. */
  resetKey?: string | number;
}

/**
 * Lightweight exponential-lerp smooth wheel scrolling for Ultralight/WebCore containers.
 * - Uses native non-passive wheel listener + DOM refs (zero React re-renders per frame).
 * - Automatically cancels requestAnimationFrame when settled (< 0.5px), keeping idle CPU at 0%.
 * - Syncs with manual scrollbar drags whenever momentum is idle.
 */
export function useSmoothWheelScroll(
  scrollRef: RefObject<HTMLElement | null>,
  options: SmoothWheelScrollOptions = {}
): void {
  const { pixelScale = 1.15, lineHeightPx = 96, stiffness = 18, resetKey } = options;

  const targetScrollRef = useRef<number>(0);
  const currentScrollRef = useRef<number>(0);
  const rafIdRef = useRef<number | null>(null);
  const lastRafTimeRef = useRef<number>(0);
  const optsRef = useRef({ pixelScale, lineHeightPx, stiffness });
  optsRef.current = { pixelScale, lineHeightPx, stiffness };

  useEffect(() => {
    const el = scrollRef.current;
    if (rafIdRef.current !== null) {
      cancelAnimationFrame(rafIdRef.current);
      rafIdRef.current = null;
    }
    targetScrollRef.current = 0;
    currentScrollRef.current = 0;
    if (el) {
      el.scrollTop = 0;
    }
  }, [scrollRef, resetKey]);

  useEffect(() => {
    const el = scrollRef.current;
    if (!el) return;

    const animate = (now: number) => {
      const dt = Math.min(0.05, Math.max(0.001, (now - lastRafTimeRef.current) / 1000));
      lastRafTimeRef.current = now;

      const diff = targetScrollRef.current - currentScrollRef.current;
      if (Math.abs(diff) < 0.5) {
        currentScrollRef.current = targetScrollRef.current;
        el.scrollTop = targetScrollRef.current;
        rafIdRef.current = null;
        return;
      }

      const factor = 1 - Math.exp(-optsRef.current.stiffness * dt);
      currentScrollRef.current += diff * factor;
      el.scrollTop = currentScrollRef.current;
      rafIdRef.current = requestAnimationFrame(animate);
    };

    const onWheel = (e: WheelEvent) => {
      const maxScroll = Math.max(0, el.scrollHeight - el.clientHeight);
      if (maxScroll <= 0) return;

      e.preventDefault();

      if (rafIdRef.current === null) {
        currentScrollRef.current = el.scrollTop;
        targetScrollRef.current = el.scrollTop;
      }

      const { pixelScale: pxScale, lineHeightPx: lh } = optsRef.current;
      const rawStep = e.deltaMode === 1 ? e.deltaY * lh * 0.45 : e.deltaY * pxScale;
      targetScrollRef.current = Math.max(0, Math.min(maxScroll, targetScrollRef.current + rawStep));

      if (rafIdRef.current === null) {
        lastRafTimeRef.current = performance.now();
        rafIdRef.current = requestAnimationFrame(animate);
      }
    };

    el.addEventListener('wheel', onWheel, { passive: false });
    return () => {
      el.removeEventListener('wheel', onWheel);
      if (rafIdRef.current !== null) {
        cancelAnimationFrame(rafIdRef.current);
        rafIdRef.current = null;
      }
    };
  }, [scrollRef]);
}
