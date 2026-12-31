import React, { useEffect, useRef } from 'react';
import type {
  OverlayActionProgressState,
  OverlayHotbarPeekState,
  OverlayItemToastEntry,
  OverlayToastEntry,
} from '../types/hud';
import { ItemIcon } from './inventory/ItemIcon';

interface NotificationToastStackProps {
  toasts?: OverlayToastEntry[];
  placement?: 'inline' | 'top-right' | 'top-center';
}

function formatRowMessage(entry: OverlayToastEntry, singleMode: boolean): string {
  if (singleMode) {
    return entry.message;
  }
  const title = entry.title.trim();
  if (!title) {
    return entry.message;
  }
  const upper = title.toUpperCase();
  if (upper === 'EVOV' || upper === 'NOTIFIKASI') {
    return entry.message;
  }
  return `${title}: ${entry.message}`;
}

export const NotificationToastStack: React.FC<NotificationToastStackProps> = React.memo(
  ({ toasts, placement = 'inline' }) => {
    if (!toasts || toasts.length === 0) {
      return null;
    }

    const singleMode = toasts.length === 1;
    const headerTitle =
      singleMode && toasts[0].title.trim().length > 0
        ? toasts[0].title.trim().toUpperCase()
        : 'NOTIFIKASI';

    let panelAlpha = 0;
    for (let i = 0; i < toasts.length; i += 1) {
      if (toasts[i].alpha > panelAlpha) {
        panelAlpha = toasts[i].alpha;
      }
    }

    const panel = (
      <div className="toast-stack-panel" style={{ opacity: panelAlpha }}>
        <div className="toast-stack-header">
          <span className="toast-stack-title">{headerTitle}</span>
          {!singleMode && <span className="toast-stack-count">{toasts.length}</span>}
        </div>
        <div className="toast-stack-body">
          {toasts.map((entry) => {
            const pct = Math.max(0, Math.min(100, Math.round(entry.remaining * 100)));
            return (
              <div
                key={entry.id}
                className={`toast-row toast-tone--${entry.tone}`}
                style={{ opacity: entry.alpha }}
              >
                <div className="toast-row-main">
                  <span className="toast-dot" />
                  <span className="toast-msg">{formatRowMessage(entry, singleMode)}</span>
                  {entry.badge && <span className="toast-badge">{entry.badge}</span>}
                </div>
                <div className="toast-progress-track">
                  <div className="toast-progress-fill" style={{ width: `${pct}%` }} />
                </div>
              </div>
            );
          })}
        </div>
      </div>
    );

    if (placement === 'top-center') {
      return <div className="toast-standalone-topcenter">{panel}</div>;
    }

    if (placement === 'top-right') {
      return <div className="toast-standalone-topright">{panel}</div>;
    }

    return panel;
  }
);

const SmoothActionProgress: React.FC<{ actionProgress: OverlayActionProgressState }> = React.memo(
  ({ actionProgress }) => {
    const fillRef = useRef<HTMLDivElement | null>(null);
    const sparkRef = useRef<HTMLDivElement | null>(null);
    const pctRef = useRef<HTMLSpanElement | null>(null);

    const anchorRef = useRef<{
      label: string;
      progress: number;
      time: number;
      durationMs: number;
      display: number;
    }>({
      label: actionProgress.label,
      progress: Math.max(0, Math.min(1, actionProgress.progress)),
      time: performance.now(),
      durationMs: actionProgress.durationMs && actionProgress.durationMs > 0 ? actionProgress.durationMs : 2000,
      display: Math.max(0, Math.min(1, actionProgress.progress)),
    });

    useEffect(() => {
      const now = performance.now();
      const clamped = Math.max(0, Math.min(1, actionProgress.progress));
      const dur = actionProgress.durationMs && actionProgress.durationMs > 0 ? actionProgress.durationMs : 2000;
      const a = anchorRef.current;

      const isNewAction = a.label !== actionProgress.label || clamped + 0.15 < a.display;
      a.label = actionProgress.label;
      a.progress = clamped;
      a.time = now;
      a.durationMs = dur;
      if (isNewAction) {
        a.display = clamped;
      }
    }, [actionProgress.label, actionProgress.progress, actionProgress.durationMs]);

    useEffect(() => {
      let rafId = 0;

      const tick = (now: number) => {
        const a = anchorRef.current;
        const elapsed = Math.max(0, now - a.time);
        const predicted = Math.max(0, Math.min(1, a.progress + elapsed / a.durationMs));
        const target = Math.max(a.display, predicted);
        a.display += (target - a.display) * 0.35;
        if (Math.abs(target - a.display) < 0.001) {
          a.display = target;
        }

        if (fillRef.current) {
          fillRef.current.style.transform = `scaleX(${a.display.toFixed(4)})`;
        }
        if (sparkRef.current) {
          sparkRef.current.style.left = `${(a.display * 100).toFixed(2)}%`;
        }
        if (pctRef.current) {
          pctRef.current.textContent = `${Math.round(a.display * 100)}%`;
        }

        rafId = window.requestAnimationFrame(tick);
      };

      rafId = window.requestAnimationFrame(tick);
      return () => {
        window.cancelAnimationFrame(rafId);
      };
    }, []);

    const initialPct = Math.max(0, Math.min(100, Math.round(actionProgress.progress * 100)));

    return (
      <div className="action-progress-card">
        <div className="action-progress-icon-well">
          <ItemIcon icon={actionProgress.icon} label={actionProgress.label} size="sm" />
        </div>
        <div className="action-progress-body">
          <div className="action-progress-head">
            <span className="action-progress-label">{actionProgress.label}</span>
            <span ref={pctRef} className="action-progress-pct">
              {initialPct}%
            </span>
          </div>
          <div className="action-progress-track">
            <div
              ref={fillRef}
              className="action-progress-fill"
              style={{ transform: `scaleX(${Math.max(0, Math.min(1, actionProgress.progress))})` }}
            />
            <div
              ref={sparkRef}
              className="action-progress-spark"
              style={{ left: `${initialPct}%` }}
            />
          </div>
        </div>
      </div>
    );
  }
);

interface BottomFeedbackDockProps {
  itemToasts?: OverlayItemToastEntry[];
  actionProgress?: OverlayActionProgressState | null;
  hotbarPeek?: OverlayHotbarPeekState | null;
}

export const BottomFeedbackDock: React.FC<BottomFeedbackDockProps> = React.memo(
  ({ itemToasts, actionProgress, hotbarPeek }) => {
    const hasToasts = Boolean(itemToasts && itemToasts.length > 0);
    const hasProgress = Boolean(actionProgress && actionProgress.active);
    const hasHotbar = Boolean(hotbarPeek && hotbarPeek.alpha > 0.01 && hotbarPeek.slots.length > 0);

    if (!hasToasts && !hasProgress && !hasHotbar) {
      return null;
    }

    const peekAlpha = hotbarPeek ? Math.max(0, Math.min(1, hotbarPeek.alpha)) : 0;
    const peekLiftPx = (1 - peekAlpha) * 14;
    const peekScale = 0.96 + peekAlpha * 0.04;

    return (
      <div className="bottom-feedback-dock">
        {hasToasts && (
          <div className="item-toast-row">
            {itemToasts!.map((entry) => {
              const detailPositive = entry.kind === 'used' || entry.kind === 'received';
              const trimmedDetail = (entry.detailText || '').trim();
              const isDuplicateCount =
                entry.count > 1 && trimmedDetail.toLowerCase() === `x${entry.count}`;
              const showDetail = trimmedDetail.length > 0 && !isDuplicateCount;

              return (
                <div key={entry.id} className="item-toast-wrap" style={{ opacity: entry.alpha }}>
                  <div className={`item-toast-card item-toast-kind--${entry.kind}`}>
                    <div className="item-toast-icon-well">
                      <ItemIcon icon={entry.icon || entry.defName} label={entry.label} size="sm" />
                    </div>
                    <div className="item-toast-content">
                      <div className="item-toast-top">
                        <span className="item-toast-badge">{entry.actionBadge}</span>
                        {entry.count > 1 && <span className="item-toast-count">x{entry.count}</span>}
                      </div>
                      <div className="item-toast-label">{entry.label}</div>
                      {showDetail && (
                        <div
                          className={`item-toast-detail ${
                            detailPositive ? 'item-toast-detail--pos' : ''
                          }`}
                        >
                          {trimmedDetail}
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        )}

        {hasProgress && actionProgress && (
          <SmoothActionProgress actionProgress={actionProgress} />
        )}

        {hasHotbar && hotbarPeek && (
          <div
            className="hotbar-peek-shell"
            style={{
              opacity: peekAlpha,
              transform: `translate3d(0, ${peekLiftPx.toFixed(2)}px, 0) scale(${peekScale.toFixed(4)})`,
            }}
          >
            <div className="hotbar-peek-bar">
              {hotbarPeek.slots.map((slot, idx) => {
                const occupied = Boolean(slot.defName);
                return (
                  <div key={slot.key} className="hotbar-slot-arc" data-arc={idx}>
                    <div
                      className={`hotbar-peek-slot ${occupied ? 'hotbar-peek-slot--occupied' : ''} ${
                        slot.isEquipped ? 'hotbar-peek-slot--equipped' : ''
                      }`}
                    >
                      <span
                        className={`hotbar-peek-key ${
                          slot.isEquipped ? 'hotbar-peek-key--equipped' : ''
                        }`}
                      >
                        {slot.key}
                      </span>
                      {occupied && (
                        <div className="hotbar-peek-icon">
                          <ItemIcon icon={slot.icon || slot.defName} label={slot.label} size="sm" />
                        </div>
                      )}
                      {occupied && slot.badge && (
                        <span
                          className={`hotbar-peek-badge ${
                            slot.isMoney ? 'hotbar-peek-badge--money' : ''
                          }`}
                        >
                          {slot.badge}
                        </span>
                      )}
                      <span className="hotbar-slot-bar" />
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </div>
    );
  }
);
