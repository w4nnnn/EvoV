import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { OverlayInventoryItem } from '../../types/inventory';
import { useSmoothWheelScroll } from '../../hooks/useSmoothWheelScroll';
import { ItemIcon } from './ItemIcon';

const DEFAULT_COLS = 5;
const DEFAULT_GAP = 8;
const DEFAULT_OVERSCAN_ROWS = 1;
const VISIBLE_ROWS = 3;

function formatTileQty(item: OverlayInventoryItem): string {
  const def = item.defName.toLowerCase();
  if (def === 'cash' || def === 'dirty_money') {
    return `$${Math.max(0, Math.trunc(item.amount)).toLocaleString('en-US')}`;
  }
  if (item.unique) {
    return item.ammo > 0 ? `${item.ammo} RD` : '1';
  }
  return `×${item.amount}`;
}

function durabilityTier(durability: number): 'high' | 'mid' | 'low' {
  if (durability >= 60) return 'high';
  if (durability >= 30) return 'mid';
  return 'low';
}

interface SlotTileProps {
  containerId: string;
  slotIdx: number;
  item: OverlayInventoryItem | undefined;
  isSelected: boolean;
  isDragging: boolean;
  isDropTarget: boolean;
  hotbarNum: number | undefined;
  onMouseDownSlot?: (
    e: React.MouseEvent,
    containerId: string,
    slotIdx: number,
    item: OverlayInventoryItem | undefined
  ) => void;
  onQuickAction?: (
    containerId: string,
    slotIdx: number,
    item: OverlayInventoryItem | undefined
  ) => void;
}

const SlotTile = React.memo<SlotTileProps>(
  ({
    containerId,
    slotIdx,
    item,
    isSelected,
    isDragging,
    isDropTarget,
    hotbarNum,
    onMouseDownSlot,
    onQuickAction,
  }) => {
    const hasDur = typeof item?.durability === 'number' && Number.isFinite(item.durability);
    const durVal = hasDur ? Math.max(0, Math.min(100, Math.round(item!.durability!))) : 0;

    return (
      <button
        type="button"
        data-container-id={containerId}
        data-slot-idx={slotIdx}
        className={[
          'inv-slot',
          item ? 'inv-slot--filled' : 'inv-slot--empty',
          isSelected ? 'inv-slot--selected' : '',
          item?.equipped ? 'inv-slot--equipped' : '',
          isDragging ? 'inv-slot--dragging' : '',
          isDropTarget ? 'inv-slot--drop-target' : '',
        ]
          .filter(Boolean)
          .join(' ')}
        onMouseDown={(e) => onMouseDownSlot?.(e, containerId, slotIdx, item)}
        onDoubleClick={() => onQuickAction?.(containerId, slotIdx, item)}
        onContextMenu={(e) => {
          e.preventDefault();
          onQuickAction?.(containerId, slotIdx, item);
        }}
      >
        {hotbarNum && <span className="inv-slot-hotkey">{hotbarNum}</span>}
        {item ? (
          <>
            <span className="inv-slot-qty">{formatTileQty(item)}</span>
            <div className="inv-slot-icon-wrap">
              <ItemIcon icon={item.icon} label={item.label} size="md" />
            </div>
            <div className={`inv-slot-label ${hasDur ? 'inv-slot-label--with-dur' : ''}`}>
              {item.label}
            </div>
            {hasDur && (
              <div className="inv-slot-dur" title={`Durability ${durVal}%`}>
                <div
                  className={`inv-slot-dur-fill inv-slot-dur-fill--${durabilityTier(durVal)}`}
                  style={{ width: `${durVal}%` }}
                />
              </div>
            )}
          </>
        ) : (
          <span className="inv-slot-idx">{slotIdx + 1}</span>
        )}
      </button>
    );
  }
);

export interface InventoryGridProps {
  /** Logical container identifier (e.g. "player", "stash", "npc_loot") for cross-grid drag-and-drop. */
  containerId: string;
  title?: string;
  hint?: string;
  headerRight?: React.ReactNode;
  slots: number[];
  itemBySlot: Map<number, OverlayInventoryItem>;
  selectedSlot?: number;
  draggingSlot?: number | null;
  dropTargetSlot?: number | null;
  hotbarIndexBySlot?: Map<number, number>;
  columns?: number;
  gap?: number;
  emptyMessage?: string;
  /** Whenever this key changes (e.g. category tab or stash ID), scroll resets to top. */
  resetScrollKey?: string | number;
  onSlotMouseDown?: (
    e: React.MouseEvent,
    containerId: string,
    slotIdx: number,
    item: OverlayInventoryItem | undefined
  ) => void;
  onSlotQuickAction?: (
    containerId: string,
    slotIdx: number,
    item: OverlayInventoryItem | undefined
  ) => void;
}

export const InventoryGrid: React.FC<InventoryGridProps> = ({
  containerId,
  title,
  hint,
  headerRight,
  slots,
  itemBySlot,
  selectedSlot = -1,
  draggingSlot = null,
  dropTargetSlot = null,
  hotbarIndexBySlot,
  columns = DEFAULT_COLS,
  gap = DEFAULT_GAP,
  emptyMessage = 'Tidak ada item di kategori ini.',
  resetScrollKey,
  onSlotMouseDown,
  onSlotQuickAction,
}) => {
  const scrollRef = useRef<HTMLDivElement | null>(null);
  const [startRow, setStartRow] = useState<number>(0);
  const [gridMetrics, setGridMetrics] = useState<{ width: number; height: number }>({
    width: 680,
    height: 440,
  });

  useLayoutEffect(() => {
    const el = scrollRef.current;
    if (!el) return;
    const measure = () => {
      const nextW = Math.max(200, el.clientWidth - 8);
      const nextH = Math.max(160, el.clientHeight);
      setGridMetrics((prev) =>
        prev.width === nextW && prev.height === nextH ? prev : { width: nextW, height: nextH }
      );
    };
    measure();
    if (typeof ResizeObserver !== 'undefined') {
      const ro = new ResizeObserver(measure);
      ro.observe(el);
      return () => ro.disconnect();
    }
    window.addEventListener('resize', measure);
    return () => window.removeEventListener('resize', measure);
  }, []);

  useEffect(() => {
    setStartRow(0);
  }, [resetScrollKey]);

  const safeCols = Math.max(1, columns);
  const slotSize = useMemo(() => {
    const usableH = Math.max(240, gridMetrics.height - 8);
    return Math.max(88, Math.floor((usableH - gap * (VISIBLE_ROWS - 1)) / VISIBLE_ROWS));
  }, [gridMetrics.height, gap]);

  const rowHeight = slotSize + gap;
  useSmoothWheelScroll(scrollRef, {
    lineHeightPx: rowHeight,
    resetKey: resetScrollKey,
  });

  const totalRows = Math.ceil(slots.length / safeCols);
  const totalGridHeight = totalRows > 0 ? totalRows * rowHeight - gap : 0;
  const clampedStartRow = Math.min(startRow, Math.max(0, totalRows - 1));
  const visibleRowCount = Math.ceil(gridMetrics.height / rowHeight) + DEFAULT_OVERSCAN_ROWS * 2 + 1;
  const endRow = Math.min(totalRows, clampedStartRow + visibleRowCount);

  const visibleSlots = useMemo(() => {
    return slots.slice(clampedStartRow * safeCols, endRow * safeCols);
  }, [slots, clampedStartRow, endRow, safeCols]);

  return (
    <div className="inv-panel inv-grid-panel">
      {(title || hint || headerRight) && (
        <div className="inv-panel-head">
          {title ? <span className="inv-panel-title">{title}</span> : <span />}
          {headerRight ?? (hint ? <span className="inv-panel-hint">{hint}</span> : null)}
        </div>
      )}
      <div className="inv-grid-scroll-wrap">
        <div
          ref={scrollRef}
          className="inv-grid-scroll"
          onScroll={(e) => {
            const nextTop = e.currentTarget.scrollTop;
            const nextStartRow = Math.max(0, Math.floor(nextTop / rowHeight) - DEFAULT_OVERSCAN_ROWS);
            setStartRow((prev) => (prev === nextStartRow ? prev : nextStartRow));
          }}
        >
          {slots.length === 0 ? (
            <div className="inv-empty-state">{emptyMessage}</div>
          ) : (
            <div
              className="inv-grid-virtual-spacer"
              style={{ height: `${totalGridHeight}px`, position: 'relative' }}
            >
              <div
                className="inv-grid"
                style={{
                  position: 'absolute',
                  top: 0,
                  left: 0,
                  right: 0,
                  transform: `translateY(${clampedStartRow * rowHeight}px)`,
                  gridTemplateColumns: `repeat(${safeCols}, minmax(0, 1fr))`,
                  gap: `${gap}px`,
                  gridAutoRows: `${slotSize}px`,
                }}
              >
                {visibleSlots.map((slotIdx) => {
                  const item = itemBySlot.get(slotIdx);
                  return (
                    <SlotTile
                      key={slotIdx}
                      containerId={containerId}
                      slotIdx={slotIdx}
                      item={item}
                      isSelected={selectedSlot === slotIdx && Boolean(item)}
                      isDragging={draggingSlot === slotIdx}
                      isDropTarget={dropTargetSlot === slotIdx}
                      hotbarNum={hotbarIndexBySlot?.get(slotIdx)}
                      onMouseDownSlot={onSlotMouseDown}
                      onQuickAction={onSlotQuickAction}
                    />
                  );
                })}
              </div>
            </div>
          )}
        </div>
        <div className="inv-grid-fade inv-grid-fade--top" aria-hidden="true" />
        <div className="inv-grid-fade inv-grid-fade--bottom" aria-hidden="true" />
      </div>
    </div>
  );
};
