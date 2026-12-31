import React, { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { OverlayInventoryItem, OverlayInventoryState } from '../types/inventory';
import { InventoryGrid } from './inventory/InventoryGrid';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface InventoryOverlayProps {
  inventory: OverlayInventoryState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
}

type CategoryKey = 'ALL' | 'WEAPON' | 'CONSUMABLE' | 'OTHER';
type PendingActionMode = 'split' | 'drop' | null;

const PLAYER_CONTAINER_ID = 'player';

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

function formatWeight(grams: number): string {
  if (!Number.isFinite(grams) || grams <= 0) return '0 g';
  if (grams >= 1000) return `${(grams / 1000).toFixed(1)} kg`;
  return `${Math.round(grams)} g`;
}

function typeLabel(type: string): string {
  switch (type.toLowerCase()) {
    case 'weapon':
      return 'SENJATA';
    case 'consumable':
      return 'KONSUMSI';
    case 'ammo':
      return 'AMUNISI';
    default:
      return 'BARANG';
  }
}

function matchesCategory(item: OverlayInventoryItem, tab: CategoryKey): boolean {
  if (tab === 'ALL') return true;
  const t = item.type.toLowerCase();
  if (tab === 'WEAPON') return t === 'weapon' || t === 'ammo';
  if (tab === 'CONSUMABLE') return t === 'consumable';
  return t !== 'weapon' && t !== 'ammo' && t !== 'consumable';
}

export const InventoryOverlay: React.FC<InventoryOverlayProps> = ({ inventory, onSendCommand }) => {
  const [activeTab, setActiveTab] = useState<CategoryKey>('ALL');
  const [selectedSlot, setSelectedSlot] = useState<number>(-1);
  const [pendingAction, setPendingAction] = useState<PendingActionMode>(null);
  const [actionAmount, setActionAmount] = useState<number>(1);
  const [draggingItem, setDraggingItem] = useState<{
    sourceKind: 'grid' | 'hotbar';
    containerId: string;
    slot: number;
    hotbarIndex?: number;
    item: OverlayInventoryItem;
  } | null>(null);
  const [dropTarget, setDropTarget] = useState<{
    kind: 'slot' | 'hotbar';
    containerId?: string;
    index: number;
  } | null>(null);

  const dragGhostRef = useRef<HTMLDivElement | null>(null);
  const hotbarRef = useRef<number[]>(inventory.hotbar);
  hotbarRef.current = inventory.hotbar;
  const dragStateRef = useRef<{
    sourceKind: 'grid' | 'hotbar';
    containerId: string;
    fromSlot: number;
    fromHotbarIndex?: number;
    item: OverlayInventoryItem;
    startX: number;
    startY: number;
    lastX: number;
    lastY: number;
    active: boolean;
  } | null>(null);
  const dropTargetRef = useRef<{
    kind: 'slot' | 'hotbar';
    containerId?: string;
    index: number;
  } | null>(null);

  const handleQuickUse = useCallback(
    (_containerId: string, slotIdx: number, item: OverlayInventoryItem | undefined) => {
      if (!item || !item.useable) return;
      setPendingAction(null);
      setSelectedSlot(slotIdx);
      onSendCommand({ type: 'inventory_cmd', action: 'use', slot: slotIdx });
    },
    [onSendCommand]
  );

  const handleMouseDownSlot = useCallback(
    (
      e: React.MouseEvent,
      containerId: string,
      slotIdx: number,
      item: OverlayInventoryItem | undefined
    ) => {
      if (e.button !== 0) return;
      setPendingAction(null);
      if (!item) return;
      setSelectedSlot(slotIdx);
      dragStateRef.current = {
        sourceKind: 'grid',
        containerId,
        fromSlot: slotIdx,
        item,
        startX: e.clientX,
        startY: e.clientY,
        lastX: e.clientX,
        lastY: e.clientY,
        active: false,
      };
    },
    []
  );

  const handleMouseDownHotbar = useCallback(
    (
      e: React.MouseEvent,
      hotbarIdx: number,
      slotIdx: number,
      item: OverlayInventoryItem | undefined
    ) => {
      if (e.button !== 0) return;
      setPendingAction(null);
      if (!item || slotIdx < 0) return;
      setSelectedSlot(slotIdx);
      dragStateRef.current = {
        sourceKind: 'hotbar',
        containerId: PLAYER_CONTAINER_ID,
        fromSlot: slotIdx,
        fromHotbarIndex: hotbarIdx,
        item,
        startX: e.clientX,
        startY: e.clientY,
        lastX: e.clientX,
        lastY: e.clientY,
        active: false,
      };
    },
    []
  );

  const itemBySlot = useMemo(() => {
    const map = new Map<number, OverlayInventoryItem>();
    for (const item of inventory.items) {
      map.set(item.slot, item);
    }
    return map;
  }, [inventory.items]);

  const hotbarIndexBySlot = useMemo(() => {
    const map = new Map<number, number>();
    inventory.hotbar.forEach((slotIdx, idx) => {
      if (slotIdx >= 0) map.set(slotIdx, idx + 1);
    });
    return map;
  }, [inventory.hotbar]);

  // Auto-select first occupied item when opening or if current selection disappears
  useEffect(() => {
    if (selectedSlot >= 0 && itemBySlot.has(selectedSlot)) return;
    if (inventory.items.length > 0) {
      setSelectedSlot(inventory.items[0].slot);
    } else {
      setSelectedSlot(-1);
    }
  }, [inventory.items, itemBySlot, selectedSlot]);

  // Position drag ghost immediately on the frame it mounts (don't wait for an extra mousemove)
  useLayoutEffect(() => {
    if (!draggingItem) return;
    const ghost = dragGhostRef.current;
    const drag = dragStateRef.current;
    if (ghost && drag) {
      ghost.style.opacity = '1';
      ghost.style.transform = `translate(${drag.lastX}px, ${drag.lastY}px)`;
    }
  }, [draggingItem]);

  // Update drag ghost & drop targets directly via DOM refs (custom cursor is owned by VisorStage)
  useEffect(() => {
    const resolveDropTarget = (
      clientX: number,
      clientY: number,
      drag: {
        sourceKind: 'grid' | 'hotbar';
        containerId: string;
        fromSlot: number;
        fromHotbarIndex?: number;
        item: OverlayInventoryItem;
      }
    ): { kind: 'slot' | 'hotbar'; containerId?: string; index: number } | null => {
      const hit = document.elementFromPoint(clientX, clientY);
      const targetEl = hit?.closest('[data-slot-idx], [data-hotbar-idx]') as HTMLElement | null;
      if (!targetEl) return null;

      if (targetEl.dataset.slotIdx !== undefined && drag.sourceKind === 'grid') {
        const idx = Number(targetEl.dataset.slotIdx);
        const targetContainer = targetEl.dataset.containerId ?? PLAYER_CONTAINER_ID;
        if (
          Number.isInteger(idx) &&
          (targetContainer !== drag.containerId || idx !== drag.fromSlot)
        ) {
          return { kind: 'slot', containerId: targetContainer, index: idx };
        }
      } else if (targetEl.dataset.hotbarIdx !== undefined && drag.item.useable) {
        const idx = Number(targetEl.dataset.hotbarIdx);
        if (Number.isInteger(idx) && idx >= 0 && idx < 5) {
          const mapped = hotbarRef.current[idx] ?? -1;
          if (drag.sourceKind === 'hotbar' ? idx !== drag.fromHotbarIndex : mapped !== drag.fromSlot) {
            return { kind: 'hotbar', index: idx };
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
        if (dx * dx + dy * dy < 36) return;
        drag.active = true;
        setDraggingItem({
          sourceKind: drag.sourceKind,
          containerId: drag.containerId,
          slot: drag.fromSlot,
          hotbarIndex: drag.fromHotbarIndex,
          item: drag.item,
        });
      }

      const ghost = dragGhostRef.current;
      if (ghost) {
        ghost.style.opacity = '1';
        ghost.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
      }

      const nextTarget = resolveDropTarget(e.clientX, e.clientY, drag);
      const prev = dropTargetRef.current;
      if (
        prev?.kind !== nextTarget?.kind ||
        prev?.containerId !== nextTarget?.containerId ||
        prev?.index !== nextTarget?.index
      ) {
        dropTargetRef.current = nextTarget;
        setDropTarget(nextTarget);
      }
    };

    const onUp = (e: MouseEvent) => {
      const drag = dragStateRef.current;
      if (!drag) return;
      const target = drag.active
        ? resolveDropTarget(e.clientX, e.clientY, drag) ?? dropTargetRef.current
        : null;
      dragStateRef.current = null;
      dropTargetRef.current = null;

      if (drag.active) {
        setDraggingItem(null);
        setDropTarget(null);
        if (
          drag.sourceKind === 'grid' &&
          target?.kind === 'slot' &&
          target.containerId === PLAYER_CONTAINER_ID &&
          target.index !== drag.fromSlot
        ) {
          onSendCommand({
            type: 'inventory_cmd',
            action: 'move',
            from: drag.fromSlot,
            to: target.index,
          });
          setSelectedSlot(target.index);
        } else if (target?.kind === 'hotbar') {
          onSendCommand({
            type: 'inventory_cmd',
            action: 'hotbar_assign',
            slot: drag.fromSlot,
            hotbarIndex: target.index,
          });
        } else if (drag.sourceKind === 'hotbar' && typeof drag.fromHotbarIndex === 'number') {
          const hit = document.elementFromPoint(e.clientX, e.clientY);
          const stayedOnSameHotbar =
            hit?.closest('[data-hotbar-idx]')?.getAttribute('data-hotbar-idx') ===
            String(drag.fromHotbarIndex);
          if (!stayedOnSameHotbar) {
            onSendCommand({
              type: 'inventory_cmd',
              action: 'hotbar_unbind',
              hotbarIndex: drag.fromHotbarIndex,
            });
          }
        }
      }
    };

    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    return () => {
      window.removeEventListener('mousemove', onMove);
      window.removeEventListener('mouseup', onUp);
    };
  }, [onSendCommand]);

  const displayedSlots = useMemo(() => {
    if (activeTab === 'ALL') {
      const cols = 5;
      const maxSlots = Math.max(20, inventory.maxSlots);
      let highestOccupied = -1;
      for (const it of inventory.items) {
        if (it.slot > highestOccupied) highestOccupied = it.slot;
      }
      // Show occupied rows + 1 extra empty row for drag-and-drop (min 20 slots, capped at maxSlots)
      const targetCount = Math.min(
        maxSlots,
        Math.max(20, (Math.floor(Math.max(0, highestOccupied) / cols) + 2) * cols)
      );
      return Array.from({ length: targetCount }, (_, i) => i);
    }
    return inventory.items
      .filter((it) => matchesCategory(it, activeTab))
      .map((it) => it.slot);
  }, [activeTab, inventory.items, inventory.maxSlots]);

  const selectedItem = selectedSlot >= 0 ? itemBySlot.get(selectedSlot) ?? null : null;

  const weightPct = inventory.infiniteMode
    ? 100
    : Math.min(100, Math.round((inventory.weightGrams / Math.max(1, inventory.maxWeightGrams)) * 100));
  const weightColor = inventory.infiniteMode
    ? '#38bdf8'
    : weightPct >= 90
      ? '#ff1f6d'
      : weightPct >= 75
        ? '#fbbf24'
        : '#34d399';

  const openActionDrawer = (mode: PendingActionMode) => {
    if (!selectedItem || !mode) {
      setPendingAction(null);
      return;
    }
    if (pendingAction === mode) {
      setPendingAction(null);
      return;
    }
    const maxAmt =
      mode === 'split' ? Math.max(1, selectedItem.amount - 1) : Math.max(1, selectedItem.amount);
    const defaultAmt = mode === 'split' ? Math.max(1, Math.floor(selectedItem.amount / 2)) : 1;
    setActionAmount(Math.min(maxAmt, defaultAmt));
    setPendingAction(mode);
  };

  const confirmPendingAction = () => {
    if (!selectedItem || !pendingAction) return;
    if (pendingAction === 'split') {
      const amt = Math.max(1, Math.min(selectedItem.amount - 1, Math.trunc(actionAmount)));
      onSendCommand({ type: 'inventory_cmd', action: 'split', slot: selectedItem.slot, amount: amt });
    } else if (pendingAction === 'drop') {
      const amt =
        selectedItem.amount <= 1
          ? 1
          : Math.max(1, Math.min(selectedItem.amount, Math.trunc(actionAmount)));
      onSendCommand({ type: 'inventory_cmd', action: 'drop', slot: selectedItem.slot, amount: amt });
    }
    setPendingAction(null);
  };

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button
            type="button"
            className="inv-back-btn"
            onClick={() => onSendCommand({ type: 'inventory_cmd', action: 'close' })}
          >
            <span className="inv-keycap">ESC</span>
            <span>KEMBALI</span>
          </button>
          <div className="inv-slot-badge">
            <strong>{inventory.items.length}</strong> / {inventory.maxSlots} SLOT
          </div>
        </div>

        <div className="inv-tabs">
          {CATEGORY_TABS.map((tab) => (
            <button
              key={tab.key}
              type="button"
              className={`inv-tab ${activeTab === tab.key ? 'inv-tab--active' : ''}`}
              onClick={() => setActiveTab(tab.key)}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </div>

      <InventoryGrid
        containerId={PLAYER_CONTAINER_ID}
        slots={displayedSlots}
        itemBySlot={itemBySlot}
        selectedSlot={selectedSlot}
        draggingSlot={
          draggingItem?.sourceKind === 'grid' && draggingItem.containerId === PLAYER_CONTAINER_ID
            ? draggingItem.slot
            : null
        }
        dropTargetSlot={
          dropTarget?.kind === 'slot' && dropTarget.containerId === PLAYER_CONTAINER_ID
            ? dropTarget.index
            : null
        }
        hotbarIndexBySlot={hotbarIndexBySlot}
        resetScrollKey={activeTab}
        onSlotMouseDown={handleMouseDownSlot}
        onSlotQuickAction={handleQuickUse}
      />

      {/* MINIMALIST HOTBAR DOCK (1-5) */}
      <div className={`inv-panel inv-hotbar-dock ${draggingItem ? 'inv-hotbar-dock--dragging' : ''}`}>
        <div className="inv-hotbar-slots">
          {[0, 1, 2, 3, 4].map((idx) => {
            const mappedSlot = inventory.hotbar[idx] ?? -1;
            const item = mappedSlot >= 0 ? itemBySlot.get(mappedSlot) : undefined;
            const isEquipped = Boolean(item?.equipped);
            const isSelected = Boolean(item && selectedSlot === mappedSlot);
            const isDraggingThis = Boolean(
              draggingItem?.sourceKind === 'hotbar' && draggingItem.hotbarIndex === idx
            );
            const isHotbarDrop = dropTarget?.kind === 'hotbar' && dropTarget.index === idx;

            return (
              <button
                key={idx}
                type="button"
                data-hotbar-idx={idx}
                title={item ? `${idx + 1} • ${item.label}` : `Slot ${idx + 1}`}
                className={`inv-hotbar-slot ${item ? 'inv-hotbar-slot--filled' : ''} ${isSelected ? 'inv-hotbar-slot--selected' : ''} ${isEquipped ? 'inv-hotbar-slot--equipped' : ''} ${isDraggingThis ? 'inv-hotbar-slot--dragging' : ''} ${isHotbarDrop ? 'inv-hotbar-slot--drop-target' : ''}`}
                onMouseDown={(e) => {
                  if (mappedSlot >= 0 && item) {
                    handleMouseDownHotbar(e, idx, mappedSlot, item);
                  }
                }}
                onClick={() => {
                  if (item) {
                    setPendingAction(null);
                    setSelectedSlot(mappedSlot);
                  }
                }}
                onDoubleClick={() => handleQuickUse(PLAYER_CONTAINER_ID, mappedSlot, item)}
                onContextMenu={(e) => {
                  e.preventDefault();
                  handleQuickUse(PLAYER_CONTAINER_ID, mappedSlot, item);
                }}
              >
                <span className="inv-hotbar-num">{idx + 1}</span>
                {item ? (
                  <>
                    <ItemIcon icon={item.icon} label={item.label} size="sm" />
                    <span className="inv-hotbar-tooltip">{item.label}</span>
                  </>
                ) : (
                  <span className="inv-hotbar-empty" />
                )}
              </button>
            );
          })}
        </div>
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <div className="inv-weight-card">
          <div className="inv-weight-top">
            <span className="inv-meta-label">BERAT</span>
            <span className="inv-weight-val">
              {inventory.infiniteMode
                ? 'DEV ∞'
                : `${(inventory.weightGrams / 1000).toFixed(1)} / ${(inventory.maxWeightGrams / 1000).toFixed(0)} KG`}
            </span>
          </div>
          <div className="inv-weight-track">
            <div
              className="inv-weight-fill"
              style={{ width: `${weightPct}%`, background: weightColor }}
            />
          </div>
        </div>

        <div className="inv-cash-pill">
          <span className="inv-cash-val">{formatUsd(inventory.cash)}</span>
          <span className="inv-cash-sep">|</span>
          <span className="inv-cash-val inv-cash-val--bank">{formatUsd(inventory.bank)}</span>
        </div>
      </div>

      <div className="inv-panel inv-inspector">
        {selectedItem ? (
          <>
            <div className={`inv-hero inv-hero--${selectedItem.type.toLowerCase()}`}>
              <span className="inv-type-badge">{typeLabel(selectedItem.type)}</span>
              {selectedItem.equipped && (
                <span className="inv-hero-equipped">DIPAKAI</span>
              )}
              <ItemIcon icon={selectedItem.icon} label={selectedItem.label} size="lg" />
            </div>

            <div className="inv-insp-body">
              <div className="inv-insp-title-row">
                <h2 className="inv-insp-name">{selectedItem.label}</h2>
                <span className="inv-insp-slot-tag">SLOT #{selectedItem.slot + 1}</span>
              </div>
              <p className="inv-insp-desc">
                {selectedItem.description || 'Tidak ada deskripsi tambahan.'}
              </p>

              <div className="inv-stat-grid">
                <div className="inv-stat-pill">
                  <span className="inv-stat-k">BERAT TOTAL</span>
                  <span className="inv-stat-v">
                    {formatWeight(selectedItem.weightGrams * selectedItem.amount)}
                  </span>
                </div>
                {typeof selectedItem.durability === 'number' &&
                Number.isFinite(selectedItem.durability) ? (
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">DURABILITY</span>
                    <span className="inv-stat-v">{Math.round(selectedItem.durability)}%</span>
                  </div>
                ) : (
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">JUMLAH</span>
                    <span className="inv-stat-v">
                      {selectedItem.amount.toLocaleString('en-US')}
                    </span>
                  </div>
                )}
                {selectedItem.serial && (
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">NO. SERI</span>
                    <span className="inv-stat-v inv-stat-v--mono">{selectedItem.serial}</span>
                  </div>
                )}
                {selectedItem.type.toLowerCase() === 'weapon' && (
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">AMMO</span>
                    <span className="inv-stat-v">{selectedItem.ammo}</span>
                  </div>
                )}
              </div>

              {(selectedItem.heal !== 0 ||
                selectedItem.armor !== 0 ||
                selectedItem.hunger !== 0 ||
                selectedItem.thirst !== 0 ||
                selectedItem.energy !== 0) && (
                <div className="inv-effects-row">
                  {selectedItem.heal > 0 && (
                    <span className="inv-eff inv-eff--hp">+{selectedItem.heal} HP</span>
                  )}
                  {selectedItem.armor > 0 && (
                    <span className="inv-eff inv-eff--armor">+{selectedItem.armor} ARMOR</span>
                  )}
                  {selectedItem.hunger !== 0 && (
                    <span className="inv-eff inv-eff--hunger">
                      {selectedItem.hunger > 0
                        ? `+${selectedItem.hunger}`
                        : selectedItem.hunger}{' '}
                      LAPAR
                    </span>
                  )}
                  {selectedItem.thirst !== 0 && (
                    <span className="inv-eff inv-eff--thirst">
                      {selectedItem.thirst > 0
                        ? `+${selectedItem.thirst}`
                        : selectedItem.thirst}{' '}
                      HAUS
                    </span>
                  )}
                  {selectedItem.energy !== 0 && (
                    <span className="inv-eff inv-eff--energy">
                      {selectedItem.energy > 0
                        ? `+${selectedItem.energy}`
                        : selectedItem.energy}{' '}
                      ENERGI
                    </span>
                  )}
                </div>
              )}
            </div>

            <div className="inv-insp-actions">
              {pendingAction && (
                <div className="inv-qty-drawer">
                  <div className="inv-qty-head">
                    <span>
                      {pendingAction === 'split' ? 'JUMLAH BAGI' : 'KONFIRMASI BUANG'}
                    </span>
                    <span>
                      {pendingAction === 'split'
                        ? `MAKS ${Math.max(1, selectedItem.amount - 1)}`
                        : `TOTAL ${selectedItem.amount}`}
                    </span>
                  </div>
                  {(pendingAction === 'split' || selectedItem.amount > 1) && (
                    <>
                      <div className="inv-qty-controls">
                        <button
                          type="button"
                          className="inv-qty-step"
                          onClick={() => setActionAmount((v) => Math.max(1, v - 1))}
                        >
                          -
                        </button>
                        <input
                          type="number"
                          className="inv-qty-input"
                          min={1}
                          max={
                            pendingAction === 'split'
                              ? Math.max(1, selectedItem.amount - 1)
                              : selectedItem.amount
                          }
                          value={actionAmount}
                          onChange={(e) => {
                            const raw = Number(e.target.value);
                            const maxVal =
                              pendingAction === 'split'
                                ? Math.max(1, selectedItem.amount - 1)
                                : selectedItem.amount;
                            if (Number.isFinite(raw)) {
                              setActionAmount(
                                Math.max(1, Math.min(maxVal, Math.trunc(raw)))
                              );
                            }
                          }}
                        />
                        <button
                          type="button"
                          className="inv-qty-step"
                          onClick={() => {
                            const maxVal =
                              pendingAction === 'split'
                                ? Math.max(1, selectedItem.amount - 1)
                                : selectedItem.amount;
                            setActionAmount((v) => Math.min(maxVal, v + 1));
                          }}
                        >
                          +
                        </button>
                      </div>
                      <div className="inv-qty-presets">
                        <button
                          type="button"
                          className="inv-qty-chip"
                          onClick={() => setActionAmount(1)}
                        >
                          1
                        </button>
                        <button
                          type="button"
                          className="inv-qty-chip"
                          onClick={() =>
                            setActionAmount(Math.max(1, Math.floor(selectedItem.amount / 2)))
                          }
                        >
                          50%
                        </button>
                        {pendingAction === 'drop' && (
                          <button
                            type="button"
                            className="inv-qty-chip"
                            onClick={() => setActionAmount(selectedItem.amount)}
                          >
                            SEMUA
                          </button>
                        )}
                      </div>
                    </>
                  )}
                  <div className="inv-act-row">
                    <button
                      type="button"
                      className={`inv-act-btn ${pendingAction === 'drop' ? 'inv-act-btn--danger' : 'inv-act-btn--primary'}`}
                      onClick={confirmPendingAction}
                    >
                      {pendingAction === 'split' ? 'BAGI' : 'YA, BUANG'}
                    </button>
                    <button
                      type="button"
                      className="inv-act-btn inv-act-btn--subtle"
                      onClick={() => setPendingAction(null)}
                    >
                      BATAL
                    </button>
                  </div>
                </div>
              )}

              <button
                type="button"
                className="inv-act-btn inv-act-btn--primary"
                disabled={!selectedItem.useable}
                onClick={() =>
                  handleQuickUse(PLAYER_CONTAINER_ID, selectedItem.slot, selectedItem)
                }
              >
                {selectedItem.type.toLowerCase() === 'weapon'
                  ? selectedItem.equipped
                    ? 'SIMPAN'
                    : 'EQUIP'
                  : 'PAKAI'}
              </button>
              <div className="inv-act-row">
                <button
                  type="button"
                  className="inv-act-btn inv-act-btn--subtle"
                  disabled={selectedItem.unique || selectedItem.amount < 2}
                  onClick={() => openActionDrawer('split')}
                >
                  BAGI
                </button>
                <button
                  type="button"
                  className="inv-act-btn inv-act-btn--danger"
                  onClick={() => openActionDrawer('drop')}
                >
                  BUANG
                </button>
              </div>
            </div>
          </>
        ) : (
          <div className="inv-empty-state">Pilih item di grid untuk melihat detailnya.</div>
        )}
      </div>
    </>
  );

  return (
    <VisorStage
      left={leftWing}
      right={rightWing}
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
