import React, { useEffect, useRef } from 'react';

export interface VisorStageProps {
  /** Left wing content (projected +9deg on DX11 GPU PSInventoryCockpit, UV < 0.5810). */
  left: React.ReactNode;
  /** Right wing content (projected -13deg on DX11 GPU PSInventoryCockpit, UV >= 0.5810). */
  right: React.ReactNode;
  /** Initial normalized cursor [x, y, ...] (0..10000) from bridge before first mousemove. */
  initialCursor?: [number, number, number, number, number];
  /** Optional floating elements rendered above the stage (e.g., drag ghost). */
  overlayChildren?: React.ReactNode;
  /** Optional extra class name on the stage container. */
  stageClassName?: string;
}

/**
 * Reusable pure-2D dual-wing shell aligned to the DX11 GPU 3D Cockpit shader (SPLIT_U = 0.5810).
 * Manages the custom cursor via direct DOM ref transform (zero React re-renders on mousemove).
 */
export const VisorStage: React.FC<VisorStageProps> = ({
  left,
  right,
  initialCursor,
  overlayChildren,
  stageClassName,
}) => {
  const isBrowserPreview =
    typeof window !== 'undefined' && window.location.search.includes('preview=');
  const cursorRef = useRef<HTMLDivElement | null>(null);
  const cursorInitializedRef = useRef(false);

  useEffect(() => {
    if (!isBrowserPreview) return;
    const onMove = (e: MouseEvent) => {
      const el = cursorRef.current;
      if (!el) return;
      cursorInitializedRef.current = true;
      el.style.opacity = '1';
      el.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
    };

    const onDown = () => {
      cursorRef.current?.classList.add('inv-cursor--pressed');
    };

    const onUp = () => {
      cursorRef.current?.classList.remove('inv-cursor--pressed');
    };

    window.addEventListener('mousemove', onMove);
    window.addEventListener('mousedown', onDown);
    window.addEventListener('mouseup', onUp);
    return () => {
      window.removeEventListener('mousemove', onMove);
      window.removeEventListener('mousedown', onDown);
      window.removeEventListener('mouseup', onUp);
    };
  }, []);

  useEffect(() => {
    if (cursorInitializedRef.current || !initialCursor) return;
    const el = cursorRef.current;
    if (!el) return;
    const [cx, cy] = initialCursor;
    const x = (cx / 10000) * window.innerWidth;
    const y = (cy / 10000) * window.innerHeight;
    el.style.opacity = '1';
    el.style.transform = `translate(${x}px, ${y}px)`;
  }, [initialCursor]);

  return (
    <div className="inv-backdrop">
      <div className="inv-viewport">
        <div className={stageClassName ? `inv-stage ${stageClassName}` : 'inv-stage'}>
          <div className="inv-wing inv-wing--left">{left}</div>
          <div className="inv-wing inv-wing--right">{right}</div>
        </div>
      </div>

      {overlayChildren}

      {isBrowserPreview && (
        <div ref={cursorRef} className="inv-cursor" style={{ opacity: 0 }}>
          <svg
            className="inv-cursor-svg"
            width="24"
            height="24"
            viewBox="0 0 24 24"
            fill="none"
            xmlns="http://www.w3.org/2000/svg"
            aria-hidden="true"
          >
            <path
              d="M2.2 2.2L19.4 9.6L12.3 11.9L9.8 19.2L2.2 2.2Z"
              fill="#f4f7fb"
              stroke="#0a0d12"
              strokeWidth="1.6"
              strokeLinejoin="miter"
            />
            <path
              d="M11.6 11.6L16.2 10.1L12.5 12.5L10.2 16.0L11.6 11.6Z"
              fill="#ff1f6d"
            />
          </svg>
        </div>
      )}
    </div>
  );
};
