import React, { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type {
  OverlayContainerState,
  OverlayInventoryItem,
  OverlayInventoryState,
} from '../types/inventory';
import { InventoryGrid } from './inventory/InventoryGrid';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface ContainerOverlayProps {
  inventory: OverlayInventoryState;
  container: OverlayContainerState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
}

type CategoryKey = 'ALL' | 'WEAPON' | 'CONSUMABLE' | 'OTHER';
type ContainerSide = 'player' | 'container';

const CATEGORY_TABS: { key: CategoryKey; label: string }[] = [
  { key: 'ALL', label: 'SEMUA' },
  { key: 'WEAPON', label: 'SENJATA' },
  { key: 'CONSUMABLE', label: 'KONSUMSI' },
  { key: 'OTHER', label: 'LAINNYA' },
];

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  return `$${Math.abs(safe).toLocaleString('en-US')}`;
}

function formatWeightKg(grams: number): string {
  if (!Number.isFinite(grams) || grams <= 0) return '0.0';
  return (grams / 1000).toFixed(1);
}

function formatItemWeight(grams: number): string {
  if (!Number.isFinite(grams) || grams <= 0) return '0 g';
  if (grams >= 1000) return `${(grams / 1000).toFixed(1)} kg`;
  return `${Math.round(grams)} g`;
}

function matchesCategory(item: OverlayInventoryItem, tab: CategoryKey): boolean {
  if (tab === 'ALL') return true;
  const t = item.type.toLowerCase();
  if (tab === 'WEAPON') return t === 'weapon' || t === 'ammo';
  if (tab === 'CONSUMABLE') return t === 'consumable';
  return t !== 'weapon' && t !== 'ammo' && t !== 'consumable';
}

export const ContainerOverlay: React.FC<ContainerOverlayProps> = ({
  inventory,
  container,
  onSendCommand,
}) => {
  const [activeTab, setActiveTab] = useState<CategoryKey>('ALL');
  const [selected, setSelected] = useState<{ side: ContainerSide; slot: number } | null>(null);
  const [transferQty, setTransferQty] = useState<number>(1);
  const [draggingItem, setDraggingItem] = useState<{
    side: ContainerSide;
    slot: number;
    item: OverlayInventoryItem;
  } | null>(null);
  const [dropTarget, setDropTarget] = useState<{
    side: ContainerSide;
    slot: number;
  } | null>(null);

  const dragGhostRef = useRef<HTMLDivElement | null>(null);
  const dragStateRef = useRef<{
    side: ContainerSide;
    fromSlot: number;
    item: OverlayInventoryItem;
    startX: number;
    startY: number;
    lastX: number;
    lastY: number;
    active: boolean;
  } | null>(null);
  const dropTargetRef = useRef<{ side: ContainerSide; slot: number } | null>(null);
  const selectedRef = useRef(selected);
  selectedRef.current = selected;
  const transferQtyRef = useRef(transferQty);
  transferQtyRef.current = transferQty;
  const supportsPartialRef = useRef(container.supportsPartial);
  supportsPartialRef.current = container.supportsPartial;

  const isLoot = container.mode === 'loot';

  const playerItemBySlot = useMemo(() => {
    const map = new Map<number, OverlayInventoryItem>();
    for (const item of inventory.items) {
      map.set(item.slot, item);
    }
    return map;
  }, [inventory.items]);

  const containerItemBySlot = useMemo(() => {
    const map = new Map<number, OverlayInventoryItem>();
    for (const item of container.items) {
      map.set(item.slot, item);
    }
    return map;
  }, [container.items]);

  const playerSlots = useMemo(() => {
    if (activeTab === 'ALL') {
      return Array.from({ length: inventory.maxSlots }, (_, i) => i);
    }
    const list: number[] = [];
    for (let i = 0; i < inventory.maxSlots; i += 1) {
      const it = playerItemBySlot.get(i);
      if (it && matchesCategory(it, activeTab)) {
        list.push(i);
      }
    }
    return list;
  }, [activeTab, inventory.maxSlots, playerItemBySlot]);

  const containerSlots = useMemo(() => {
    const count = Math.max(1, container.maxSlots);
    if (activeTab === 'ALL') {
      return Array.from({ length: count }, (_, i) => i);
    }
    const list: number[] = [];
    for (let i = 0; i < count; i += 1) {
      const it = containerItemBySlot.get(i);
      if (it && matchesCategory(it, activeTab)) {
        list.push(i);
      }
    }
    return list;
  }, [activeTab, container.maxSlots, containerItemBySlot]);

  const selectedItem = useMemo(() => {
    if (!selected) return null;
    const item =
      selected.side === 'player'
        ? playerItemBySlot.get(selected.slot)
        : containerItemBySlot.get(selected.slot);
    return item ? { side: selected.side, slot: selected.slot, item } : null;
  }, [selected, playerItemBySlot, containerItemBySlot]);

  useEffect(() => {
    if (!selectedItem) {
      setTransferQty(1);
      return;
    }
    const maxAmt = Math.max(1, selectedItem.item.amount);
    setTransferQty((prev) => Math.max(1, Math.min(prev, maxAmt)));
  }, [selectedItem]);

  useLayoutEffect(() => {
    const ghost = dragGhostRef.current;
    const drag = dragStateRef.current;
    if (ghost && drag) {
      ghost.style.opacity = '1';
      ghost.style.transform = `translate(${drag.lastX}px, ${drag.lastY}px)`;
    }
  }, [draggingItem]);

  const handleQuickTransfer = useCallback(
    (containerId: string, slotIdx: number, item: OverlayInventoryItem | undefined) => {
      if (!item) return;
      const side: ContainerSide = containerId === 'container' ? 'container' : 'player';
      setSelected({ side, slot: slotIdx });
      if (side === 'player') {
        onSendCommand({
          type: 'container_cmd',
          action: 'transfer_to_container',
          from: slotIdx,
          to: -1,
        });
      } else {
        onSendCommand({
          type: 'container_cmd',
          action: 'transfer_to_player',
          from: slotIdx,
          to: -1,
        });
      }
    },
    [onSendCommand],
  );

  const handleMouseDownSlot = useCallback(
    (
      e: React.MouseEvent,
      containerId: string,
      slotIdx: number,
      item: OverlayInventoryItem | undefined,
    ) => {
      if (e.button !== 0 || !item) return;
      const side: ContainerSide = containerId === 'container' ? 'container' : 'player';
      setSelected({ side, slot: slotIdx });
      setTransferQty(Math.max(1, item.amount));
      dragStateRef.current = {
        side,
        fromSlot: slotIdx,
        item,
        startX: e.clientX,
        startY: e.clientY,
        lastX: e.clientX,
        lastY: e.clientY,
        active: false,
      };
    },
    [],
  );

  useEffect(() => {
    const resolveDrop = (
      clientX: number,
      clientY: number,
      fromSide: ContainerSide,
      fromSlot: number,
    ): { side: ContainerSide; slot: number } | null => {
      const elements = document.elementsFromPoint(clientX, clientY);
      for (const el of elements) {
        const slotEl = el.closest<HTMLElement>('[data-slot-idx][data-container-id]');
        if (slotEl) {
          const cid = slotEl.dataset.containerId;
          const idx = Number(slotEl.dataset.slotIdx);
          if ((cid === 'player' || cid === 'container') && Number.isInteger(idx) && idx >= 0) {
            if (cid === fromSide && idx === fromSlot) return null;
            return { side: cid, slot: idx };
          }
        }
      }
      return null;
    };

    const onMove = (e: MouseEvent) => {
      const drag = dragStateRef.current;
      if (!drag) return;
      drag.lastX = e.clientX;
      drag.lastY = e.clientY;
      if (!drag.active) {
        const dx = e.clientX - drag.startX;
        const dy = e.clientY - drag.startY;
        if (dx * dx + dy * dy >= 36) {
          drag.active = true;
          setDraggingItem({ side: drag.side, slot: drag.fromSlot, item: drag.item });
        }
      }
      if (drag.active) {
        const ghost = dragGhostRef.current;
        if (ghost) {
          ghost.style.opacity = '1';
          ghost.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
        }
        const next = resolveDrop(e.clientX, e.clientY, drag.side, drag.fromSlot);
        const prev = dropTargetRef.current;
        if (prev?.side !== next?.side || prev?.slot !== next?.slot) {
          dropTargetRef.current = next;
          setDropTarget(next);
        }
      }
    };

    const onUp = (e: MouseEvent) => {
      const drag = dragStateRef.current;
      if (!drag) return;
      const wasActive = drag.active;
      const finalTarget = wasActive
        ? resolveDrop(e.clientX, e.clientY, drag.side, drag.fromSlot)
        : null;

      dragStateRef.current = null;
      dropTargetRef.current = null;
      setDraggingItem(null);
      setDropTarget(null);

      if (!wasActive || !finalTarget) return;

      if (drag.side === finalTarget.side) {
        onSendCommand({
          type: 'container_cmd',
          action: drag.side === 'player' ? 'move_player' : 'move_container',
          from: drag.fromSlot,
          to: finalTarget.slot,
        });
        setSelected({ side: finalTarget.side, slot: finalTarget.slot });
      } else {
        const usePartial =
          supportsPartialRef.current &&
          !drag.item.unique &&
          drag.item.amount > 1 &&
          selectedRef.current?.side === drag.side &&
          selectedRef.current?.slot === drag.fromSlot &&
          transferQtyRef.current > 0 &&
          transferQtyRef.current < drag.item.amount;

        const cmd: Record<string, unknown> = {
          type: 'container_cmd',
          action: drag.side === 'player' ? 'transfer_to_container' : 'transfer_to_player',
          from: drag.fromSlot,
          to: finalTarget.slot,
        };
        if (usePartial) {
          cmd.amount = transferQtyRef.current;
        }
        onSendCommand(cmd);
      }
    };

    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    return () => {
      window.removeEventListener('mousemove', onMove);
      window.removeEventListener('mouseup', onUp);
    };
  }, [onSendCommand]);

  const handleSelectedTransfer = () => {
    if (!selectedItem) return;
    const isPartial =
      container.supportsPartial &&
      !selectedItem.item.unique &&
      selectedItem.item.amount > 1 &&
      transferQty > 0 &&
      transferQty < selectedItem.item.amount;

    const cmd: Record<string, unknown> = {
      type: 'container_cmd',
      action: selectedItem.side === 'player' ? 'transfer_to_container' : 'transfer_to_player',
      from: selectedItem.slot,
      to: -1,
    };
    if (isPartial) {
      cmd.amount = transferQty;
    }
    onSendCommand(cmd);
  };

  const playerWeightPct =
    inventory.maxWeightGrams > 0
      ? Math.min(100, Math.round((inventory.weightGrams / inventory.maxWeightGrams) * 100))
      : 0;
  const containerWeightPct =
    container.maxWeightGrams > 0
      ? Math.min(100, Math.round((container.weightGrams / container.maxWeightGrams) * 100))
      : 0;

  const canStepQty =
    Boolean(selectedItem) &&
    container.supportsPartial &&
    !selectedItem!.item.unique &&
    selectedItem!.item.amount > 1;
  const activeQty = selectedItem
    ? canStepQty
      ? transferQty
      : selectedItem.item.amount
    : 1;

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button
            type="button"
            className="inv-back-btn"
            onClick={() => onSendCommand({ type: 'container_cmd', action: 'close' })}
          >
            <span className="inv-keycap">ESC</span>
            <span>TUTUP</span>
          </button>
          <span className="inv-slot-badge">
            <strong>{inventory.items.length}</strong> / {inventory.maxSlots}
          </span>
        </div>

        <div className="inv-tabs">
          {CATEGORY_TABS.map((t) => (
            <button
              key={t.key}
              type="button"
              className={`inv-tab ${activeTab === t.key ? 'inv-tab--active' : ''}`}
              onClick={() => setActiveTab(t.key)}
            >
              {t.label}
            </button>
          ))}
        </div>
      </div>

      <InventoryGrid
        containerId="player"
        title="TAS ANDA"
        headerRight={
          <div className="ctr-head-stats">
            <span className="ctr-cash-pill">{formatUsd(inventory.cash)}</span>
            <span className="ctr-weight-pill">
              {formatWeightKg(inventory.weightGrams)} / {formatWeightKg(inventory.maxWeightGrams)} kg
              <span className="ctr-weight-bar">
                <span
                  className={`ctr-weight-fill ${playerWeightPct >= 85 ? 'ctr-weight-fill--warn' : ''}`}
                  style={{ width: `${playerWeightPct}%` }}
                />
              </span>
            </span>
          </div>
        }
        slots={playerSlots}
        itemBySlot={playerItemBySlot}
        selectedSlot={selected?.side === 'player' ? selected.slot : -1}
        draggingSlot={draggingItem?.side === 'player' ? draggingItem.slot : null}
        dropTargetSlot={dropTarget?.side === 'player' ? dropTarget.slot : null}
        columns={4}
        resetScrollKey={activeTab}
        onSlotMouseDown={handleMouseDownSlot}
        onSlotQuickAction={handleQuickTransfer}
      />

      <div className="inv-panel ctr-footer ctr-footer--equal">
        {selectedItem ? (
          <div className="ctr-selected-meta">
            <div className="ctr-selected-icon">
              <ItemIcon icon={selectedItem.item.icon} label={selectedItem.item.label} size="sm" />
            </div>
            <div className="ctr-selected-text">
              <div className="ctr-selected-name">{selectedItem.item.label}</div>
              <div className="ctr-selected-sub">
                {formatItemWeight(
                  selectedItem.item.weightGrams *
                    (canStepQty ? transferQty : selectedItem.item.amount),
                )}
                {' · '}
                {selectedItem.side === 'player'
                  ? 'Dari Tas Anda'
                  : isLoot
                    ? 'Dari Target'
                    : 'Dari Stash'}
              </div>
            </div>
          </div>
        ) : (
          <div className="ctr-footer-hint">
            Seret item antar grid · Klik 2x atau klik kanan untuk pindah cepat
          </div>
        )}
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <div className="ctr-title-group">
          <span className="ctr-title">{container.title || (isLoot ? 'SAKU TARGET' : 'STASH')}</span>
          <span className="inv-slot-badge">
            <strong>{container.items.length}</strong> / {container.maxSlots}
          </span>
        </div>

        <button
          type="button"
          className={`ctr-takeall-btn ${container.items.length === 0 ? 'ctr-takeall-btn--disabled' : ''}`}
          disabled={container.items.length === 0}
          onClick={() => onSendCommand({ type: 'container_cmd', action: 'take_all' })}
        >
          <span className="inv-keycap">SPC</span>
          <span>AMBIL SEMUA</span>
        </button>
      </div>

      <InventoryGrid
        containerId="container"
        title={isLoot ? 'ISI SAKU TARGET' : 'ISI PENYIMPANAN'}
        headerRight={
          <div className="ctr-head-stats">
            {container.npcCash >= 0 && (
              <span className="ctr-cash-pill">{formatUsd(container.npcCash)}</span>
            )}
            <span className="ctr-weight-pill">
              {formatWeightKg(container.weightGrams)} / {formatWeightKg(container.maxWeightGrams)} kg
              <span className="ctr-weight-bar">
                <span
                  className={`ctr-weight-fill ${containerWeightPct >= 85 ? 'ctr-weight-fill--warn' : ''}`}
                  style={{ width: `${containerWeightPct}%` }}
                />
              </span>
            </span>
          </div>
        }
        slots={containerSlots}
        itemBySlot={containerItemBySlot}
        selectedSlot={selected?.side === 'container' ? selected.slot : -1}
        draggingSlot={draggingItem?.side === 'container' ? draggingItem.slot : null}
        dropTargetSlot={dropTarget?.side === 'container' ? dropTarget.slot : null}
        columns={4}
        emptyMessage={isLoot ? 'Saku target kosong.' : 'Penyimpanan kosong.'}
        resetScrollKey={`${container.title}:${activeTab}`}
        onSlotMouseDown={handleMouseDownSlot}
        onSlotQuickAction={handleQuickTransfer}
      />

      <div className="inv-panel ctr-footer ctr-footer--equal">
        {container.notice ? (
          <div className="ctr-notice">{container.notice}</div>
        ) : selectedItem ? (
          <div className="ctr-transfer-controls">
            <div className="ctr-qty-row">
              <button
                type="button"
                className="ctr-qty-btn"
                disabled={!canStepQty || transferQty <= 1}
                onClick={() => setTransferQty((q) => Math.max(1, q - 1))}
              >
                -
              </button>
              <span className="ctr-qty-val">
                {activeQty} / {selectedItem.item.amount}
              </span>
              <button
                type="button"
                className="ctr-qty-btn"
                disabled={!canStepQty || transferQty >= selectedItem.item.amount}
                onClick={() => setTransferQty((q) => Math.min(selectedItem.item.amount, q + 1))}
              >
                +
              </button>
              <button
                type="button"
                className="ctr-qty-preset"
                disabled={!canStepQty}
                onClick={() => setTransferQty(1)}
              >
                1
              </button>
              <button
                type="button"
                className="ctr-qty-preset"
                disabled={!canStepQty}
                onClick={() => setTransferQty(Math.max(1, Math.floor(selectedItem.item.amount / 2)))}
              >
                ½
              </button>
              <button
                type="button"
                className="ctr-qty-preset"
                disabled={!canStepQty}
                onClick={() => setTransferQty(selectedItem.item.amount)}
              >
                MAX
              </button>
            </div>

            <button
              type="button"
              className="ctr-action-btn"
              onClick={handleSelectedTransfer}
            >
              {selectedItem.side === 'player'
                ? `${isLoot ? 'TARUH' : 'SIMPAN'} ×${activeQty}`
                : `AMBIL ×${activeQty}`}
            </button>
          </div>
        ) : (
          <div className="ctr-footer-hint">
            Pilih item untuk atur jumlah atau tekan SPC untuk Ambil Semua
          </div>
        )}
      </div>
    </>
  );

  return (
    <VisorStage
      left={leftWing}
      right={rightWing}
      stageClassName="ctr-stage"
      initialCursor={inventory.cursor}
      overlayChildren={
        draggingItem ? (
          <div ref={dragGhostRef} className="inv-drag-ghost" style={{ opacity: 0 }}>
            <ItemIcon icon={draggingItem.item.icon} label={draggingItem.item.label} size="sm" />
            <span className="inv-drag-ghost-qty">
              {draggingItem.item.unique ? '1' : `×${draggingItem.item.amount}`}
            </span>
          </div>
        ) : null
      }
    />
  );
};
