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
  const cursorRef = useRef<HTMLDivElement | null>(null);
  const cursorInitializedRef = useRef(false);

  useEffect(() => {
    const onMove = (e: MouseEvent) => {
      const el = cursorRef.current;
      if (!el) return;
      cursorInitializedRef.current = true;
      el.style.opacity = '1';
      el.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
    };

    window.addEventListener('mousemove', onMove);
    return () => window.removeEventListener('mousemove', onMove);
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

      <div ref={cursorRef} className="inv-cursor" style={{ opacity: 0 }} />
    </div>
  );
};
