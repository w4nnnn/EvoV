import React, { useEffect, useMemo, useState } from 'react';
import type { OverlayNpcTrade, OverlayNpcTradeItem } from '../types/npc';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface NpcTradeOverlayProps {
  trade: OverlayNpcTrade;
  onSendCommand: (cmd: Record<string, unknown>) => void;
}

type TradeTabKey = 'SELL' | 'BUY';

const MIN_GRID_SLOTS = 24;
const GRID_COLS = 6;

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.max(0, Math.round(amount)) : 0;
  return `$${safe.toLocaleString('en-US')}`;
}

function formatKg(grams: number): string {
  const kg = Math.max(0, grams) / 1000;
  return kg >= 10 ? `${kg.toFixed(1)} kg` : `${kg.toFixed(2)} kg`;
}

function resolvePayMethodLabel(method: string): string {
  if (method === 'dirty') return 'UANG KOTOR';
  if (method === 'bank') return 'TRANSFER BANK';
  return 'TUNAI';
}

export const NpcTradeOverlay: React.FC<NpcTradeOverlayProps> = ({ trade, onSendCommand }) => {
  const allItems = trade.items || [];
  const buyItems = useMemo(() => allItems.filter((it) => it.isBuy), [allItems]);
  const sellItems = useMemo(() => allItems.filter((it) => !it.isBuy), [allItems]);

  const [tradeTab, setTradeTab] = useState<TradeTabKey>(() =>
    sellItems.length > 0 ? 'SELL' : 'BUY'
  );
  const [localSelectedIdx, setLocalSelectedIdx] = useState<number>(trade.selectedIndex);
  const [selectedQty, setSelectedQty] = useState<number>(1);
  const [customCash, setCustomCash] = useState<number>(50);

  useEffect(() => {
    setLocalSelectedIdx(trade.selectedIndex);
    if (trade.mode === 'picker') {
      const sel = allItems.find((it) => it.index === trade.selectedIndex);
      if (sel) {
        setTradeTab(sel.isBuy ? 'BUY' : 'SELL');
      } else if (sellItems.length === 0 && buyItems.length > 0) {
        setTradeTab('BUY');
      } else if (buyItems.length === 0 && sellItems.length > 0) {
        setTradeTab('SELL');
      }
    }
  }, [trade.mode, trade.selectedIndex, allItems.length, buyItems.length, sellItems.length]);

  const selectedItem: OverlayNpcTradeItem | null = useMemo(() => {
    const found = allItems.find((it) => it.index === localSelectedIdx);
    if (found) return found;
    if (trade.mode === 'picker') {
      const pool = tradeTab === 'BUY' ? buyItems : sellItems;
      return pool[0] || allItems[0] || null;
    }
    return sellItems[0] || buyItems[0] || null;
  }, [allItems, localSelectedIdx, trade.mode, tradeTab, buyItems, sellItems]);

  useEffect(() => {
    setSelectedQty(1);
    if (trade.mode === 'give' && selectedItem?.isBuy) {
      const clamped = Math.max(1, Math.min(trade.playerCash, selectedItem.price || 50));
      setCustomCash(clamped);
    }
  }, [selectedItem?.index, trade.mode]);

  const moodToneClass =
    trade.badgeTone === 'success'
      ? 'npc-menu-badge--success'
      : trade.badgeTone === 'warning'
        ? 'npc-menu-badge--warning'
        : '';

  const handleBack = () => {
    onSendCommand({ type: 'npc_cmd', action: 'back' });
  };

  const npcSlotsUsed = trade.npcPocketSlotsUsed ?? 0;
  const npcSlotsMax = trade.npcPocketSlotsMax ?? 10;
  const npcWeightGrams = trade.npcPocketWeightGrams ?? 0;
  const npcMaxWeightGrams = trade.npcPocketMaxWeightGrams ?? 12000;

  // ==================== 1. GIVE MODE (SPLIT INVENTORY GRID + CASH DOCK) ====================
  if (trade.mode === 'give') {
    const bagItems = sellItems;
    const cashItems = buyItems;
    const totalSlots = Math.max(MIN_GRID_SLOTS, Math.ceil(bagItems.length / GRID_COLS) * GRID_COLS);
    const emptySlots = Math.max(0, totalSlots - bagItems.length);

    const handleSelectGive = (it: OverlayNpcTradeItem) => {
      setLocalSelectedIdx(it.index);
      setSelectedQty(1);
      if (it.isBuy) {
        setCustomCash(Math.max(1, Math.min(trade.playerCash, it.price || 50)));
      }
      onSendCommand({ type: 'npc_cmd', action: 'focus_give', index: it.index });
    };

    const handleQuickGive = (it: OverlayNpcTradeItem) => {
      setLocalSelectedIdx(it.index);
      onSendCommand({ type: 'npc_cmd', action: 'give', index: it.index, quantity: 1 });
    };

    const selectedMaxGive = selectedItem
      ? Math.max(0, selectedItem.maxQty ?? selectedItem.quantity)
      : 0;
    const clampedGiveQty =
      selectedMaxGive > 0 ? Math.min(Math.max(1, selectedQty), selectedMaxGive) : 0;
    const isSelectedCash = Boolean(selectedItem?.isBuy);
    const clampedCash = Math.max(0, Math.min(trade.playerCash, customCash));
    const isGiveBlocked = isSelectedCash ? clampedCash <= 0 : selectedMaxGive <= 0;

    const handleConfirmGive = () => {
      if (!selectedItem || isGiveBlocked) return;
      if (isSelectedCash) {
        onSendCommand({ type: 'npc_cmd', action: 'give_cash', amount: clampedCash });
      } else {
        onSendCommand({
          type: 'npc_cmd',
          action: 'give',
          index: selectedItem.index,
          quantity: clampedGiveQty,
        });
      }
    };

    const adjustCash = (delta: number) => {
      setCustomCash((prev) => Math.max(1, Math.min(trade.playerCash, prev + delta)));
    };

    const leftWing = (
      <>
        <div className="inv-panel inv-wing-topbar">
          <div className="inv-topbar-group">
            <button type="button" className="inv-back-btn" onClick={handleBack}>
              <span className="inv-keycap">ESC</span>
              <span>KEMBALI</span>
            </button>
            <span className="npc-deal-pill npc-deal-pill--buy">BERI</span>
            <span className="npc-deal-title">{trade.npcName || 'NPC'}</span>
            {trade.badge && (
              <span className={`npc-menu-badge ${moodToneClass}`}>{trade.badge}</span>
            )}
          </div>
          <span className="inv-slot-badge">
            SAKU NPC <strong>{npcSlotsUsed}/{npcSlotsMax}</strong> · {formatKg(npcWeightGrams)}/{Math.round(npcMaxWeightGrams / 1000)}kg
          </span>
        </div>

        <div className="inv-panel inv-grid-panel">
          <div className="inv-panel-head">
            <span className="inv-panel-title">TAS KAMU · PILIH BARANG UNTUK DIBERIKAN</span>
            <span className="inv-panel-hint">Klik pilih jumlah · Klik 2x / Klik Kanan beri x1</span>
          </div>

          <div className="inv-grid-scroll-wrap">
            <div className="inv-grid-scroll">
              {bagItems.length === 0 ? (
                <div className="npc-cockpit-empty">
                  Tidak ada barang di tas yang bisa diberikan ke {trade.npcName || 'NPC'}.
                </div>
              ) : (
                <div className="inv-grid">
                  {bagItems.map((it) => {
                    const isSelected = selectedItem?.index === it.index;
                    const itemMax = it.maxQty ?? it.quantity;
                    return (
                      <button
                        key={`give-bag-${it.index}-${it.icon}`}
                        type="button"
                        className={`inv-slot inv-slot--filled npc-inv-slot ${
                          isSelected ? 'inv-slot--selected' : ''
                        } ${itemMax <= 0 ? 'npc-inv-slot--blocked' : ''}`}
                        title={itemMax <= 0 ? it.blockReason || 'Saku NPC penuh' : it.label}
                        onClick={() => handleSelectGive(it)}
                        onDoubleClick={() => {
                          if (itemMax > 0) handleQuickGive(it);
                        }}
                        onContextMenu={(e) => {
                          e.preventDefault();
                          if (itemMax > 0) handleQuickGive(it);
                        }}
                      >
                        {it.price > 0 && <span className="npc-inv-tag npc-inv-tag--hp">+HP</span>}
                        {it.quantity > 1 && <span className="inv-slot-qty">x{it.quantity}</span>}
                        <div className="inv-slot-icon-wrap">
                          <ItemIcon icon={it.icon} label={it.label} size="md" />
                        </div>
                        <span className="npc-inv-slot-label">{it.label}</span>
                      </button>
                    );
                  })}
                  {Array.from({ length: emptySlots }).map((_, idx) => (
                    <div
                      key={`give-empty-${idx}`}
                      className="inv-slot inv-slot--empty npc-inv-slot"
                      aria-hidden="true"
                    />
                  ))}
                </div>
              )}
            </div>
          </div>
        </div>

        {/* Bottom Dock: Quick Cash Give */}
        <div className="inv-panel npc-cash-dock">
          <div className="npc-cash-dock-head">
            <span className="inv-panel-title">BERI UANG TUNAI CEPAT</span>
            <span className="inv-panel-hint">Klik untuk atur nominal · Klik 2x / Kanan kirim</span>
          </div>
          {cashItems.length === 0 ? (
            <div className="npc-cash-dock-empty">Tunai di dompet kurang dari $20.</div>
          ) : (
            <div className="npc-cash-dock-row">
              {cashItems.map((it) => {
                const isSelected = selectedItem?.index === it.index;
                return (
                  <button
                    key={`give-cash-${it.index}`}
                    type="button"
                    className={`npc-cash-dock-btn ${
                      isSelected ? 'npc-cash-dock-btn--selected' : ''
                    }`}
                    onClick={() => handleSelectGive(it)}
                    onDoubleClick={() => handleQuickGive(it)}
                    onContextMenu={(e) => {
                      e.preventDefault();
                      handleQuickGive(it);
                    }}
                  >
                    <ItemIcon icon={it.icon || 'cash'} label={it.label} size="sm" />
                    <div className="npc-cash-dock-meta">
                      <span className="npc-cash-dock-amt">{formatUsd(it.price)}</span>
                      <span className="npc-cash-dock-sub">TUNAI</span>
                    </div>
                  </button>
                );
              })}
            </div>
          )}
        </div>
      </>
    );

    const giveUnitWeight = selectedItem?.unitWeightGrams ?? 0;
    const giveTotalWeight = giveUnitWeight * Math.max(1, clampedGiveQty);

    const rightWing = (
      <>
        <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
          <span className="inv-meta-label">DOMPET &amp; KAS</span>
          <div className="inv-cash-pill">
            <span className="inv-cash-val">{formatUsd(trade.playerCash)}</span>
            <span className="inv-cash-sep">|</span>
            <span className="inv-cash-val inv-cash-val--bank">NPC {formatUsd(trade.npcCash)}</span>
          </div>
        </div>

        <div className="inv-panel inv-inspector">
          {selectedItem ? (
            <>
              <div className="inv-hero">
                <span className="inv-type-badge">
                  {isSelectedCash
                    ? 'UANG TUNAI'
                    : selectedItem.price > 0
                      ? 'KONSUMSI'
                      : 'BARANG TAS'}
                </span>
                <ItemIcon
                  icon={isSelectedCash ? selectedItem.icon || 'cash' : selectedItem.icon}
                  label={selectedItem.label}
                  size="lg"
                />
              </div>

              <div className="inv-insp-body">
                <div className="inv-insp-title-row">
                  <h2 className="inv-insp-name">{selectedItem.label}</h2>
                  {!isSelectedCash && selectedItem.quantity <= 1 && (
                    <span className="npc-qty-single-badge">x1</span>
                  )}
                </div>
                <p className="inv-insp-desc">
                  {isSelectedCash
                    ? `Berikan uang tunai sebesar ${formatUsd(clampedCash)} langsung ke ${trade.npcName || 'NPC'}.`
                    : `Berikan ${Math.max(1, clampedGiveQty)}x ${selectedItem.label} dari tas kamu kepada ${trade.npcName || 'NPC'}.`}
                </p>

                <div className="inv-stat-grid">
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">PENERIMA</span>
                    <span className="inv-stat-v">{trade.npcName || 'NPC'}</span>
                  </div>
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">
                      {isSelectedCash ? 'NOMINAL' : 'STOK / MAKS'}
                    </span>
                    <span className="inv-stat-v">
                      {isSelectedCash
                        ? formatUsd(clampedCash)
                        : `x${selectedItem.quantity} (maks ${selectedMaxGive})`}
                    </span>
                  </div>
                  {!isSelectedCash && giveUnitWeight > 0 && (
                    <div className="inv-stat-pill">
                      <span className="inv-stat-k">TOTAL BERAT</span>
                      <span className="inv-stat-v">{formatKg(giveTotalWeight)}</span>
                    </div>
                  )}
                  {!isSelectedCash && selectedItem.price > 0 && (
                    <div className="inv-stat-pill">
                      <span className="inv-stat-k">EFEK PULIH</span>
                      <span className="inv-stat-v npc-stat-v--sell">
                        +{selectedItem.price * Math.max(1, clampedGiveQty)} HP
                      </span>
                    </div>
                  )}
                </div>

                {/* Custom Cash Stepper */}
                {isSelectedCash && trade.playerCash > 0 && (
                  <div className="npc-qty-box">
                    <div className="npc-qty-head">
                      <span className="npc-qty-label">ATUR NOMINAL</span>
                      <span className="npc-qty-max">SALDO {formatUsd(trade.playerCash)}</span>
                    </div>
                    <div className="npc-qty-presets">
                      <button
                        type="button"
                        className="npc-qty-preset-btn"
                        onClick={() => adjustCash(-50)}
                      >
                        -$50
                      </button>
                      <button
                        type="button"
                        className="npc-qty-preset-btn"
                        onClick={() => adjustCash(-10)}
                      >
                        -$10
                      </button>
                      <button
                        type="button"
                        className="npc-qty-preset-btn"
                        onClick={() => adjustCash(10)}
                      >
                        +$10
                      </button>
                      <button
                        type="button"
                        className="npc-qty-preset-btn"
                        onClick={() => adjustCash(50)}
                      >
                        +$50
                      </button>
                    </div>
                  </div>
                )}

                {/* Stackable Item Quantity Stepper */}
                {!isSelectedCash && selectedItem.quantity > 1 && selectedMaxGive > 0 && (
                  <div className="npc-qty-box">
                    <div className="npc-qty-head">
                      <span className="npc-qty-label">JUMLAH DIBERIKAN</span>
                      <span className="npc-qty-max">MAKS {selectedMaxGive}</span>
                    </div>
                    <div className="npc-qty-stepper">
                      <button
                        type="button"
                        className="npc-qty-step-btn"
                        disabled={clampedGiveQty <= 1}
                        onClick={() => setSelectedQty(Math.max(1, clampedGiveQty - 1))}
                      >
                        -
                      </button>
                      <span className="npc-qty-val">
                        {clampedGiveQty} / {selectedMaxGive}
                      </span>
                      <button
                        type="button"
                        className="npc-qty-step-btn"
                        disabled={clampedGiveQty >= selectedMaxGive}
                        onClick={() =>
                          setSelectedQty(Math.min(selectedMaxGive, clampedGiveQty + 1))
                        }
                      >
                        +
                      </button>
                    </div>
                    <div className="npc-qty-presets">
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedGiveQty === 1 ? 'npc-qty-preset-btn--active' : ''
                        }`}
                        onClick={() => setSelectedQty(1)}
                      >
                        1
                      </button>
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedGiveQty === Math.max(1, Math.floor(selectedMaxGive / 2)) &&
                          selectedMaxGive > 1
                            ? 'npc-qty-preset-btn--active'
                            : ''
                        }`}
                        onClick={() => setSelectedQty(Math.max(1, Math.floor(selectedMaxGive / 2)))}
                      >
                        ½
                      </button>
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedGiveQty === selectedMaxGive ? 'npc-qty-preset-btn--active' : ''
                        }`}
                        onClick={() => setSelectedQty(selectedMaxGive)}
                      >
                        MAX ({selectedMaxGive})
                      </button>
                    </div>
                  </div>
                )}
              </div>

              <div className="npc-insp-actions">
                <button
                  type="button"
                  disabled={isGiveBlocked}
                  className={`npc-cockpit-btn npc-cockpit-btn--primary ${
                    isGiveBlocked ? 'npc-cockpit-btn--disabled' : ''
                  }`}
                  onClick={handleConfirmGive}
                >
                  {isGiveBlocked
                    ? selectedItem.blockReason || 'SAKU NPC PENUH'
                    : isSelectedCash
                      ? `BERI ${formatUsd(clampedCash)}`
                      : clampedGiveQty > 1
                        ? `BERIKAN ITEM (x${clampedGiveQty})`
                        : 'BERIKAN ITEM'}
                </button>
                <button
                  type="button"
                  className="npc-cockpit-btn npc-cockpit-btn--ghost"
                  onClick={handleBack}
                >
                  BATAL
                </button>
              </div>
            </>
          ) : (
            <div className="npc-cockpit-empty">Pilih uang atau barang di sebelah kiri.</div>
          )}
        </div>
      </>
    );

    return <VisorStage left={leftWing} right={rightWing} />;
  }

  // ==================== 2. TRADE PICKER MODE (SPLIT INVENTORY GRID + TABS) ====================
  if (trade.mode === 'picker') {
    const activeList = tradeTab === 'BUY' ? buyItems : sellItems;
    const totalSlots = Math.max(
      MIN_GRID_SLOTS,
      Math.ceil(activeList.length / GRID_COLS) * GRID_COLS
    );
    const emptySlots = Math.max(0, totalSlots - activeList.length);

    const handleSwitchTab = (next: TradeTabKey) => {
      setTradeTab(next);
      setSelectedQty(1);
      const list = next === 'BUY' ? buyItems : sellItems;
      if (list.length > 0) {
        setLocalSelectedIdx(list[0].index);
        onSendCommand({ type: 'npc_cmd', action: 'focus_trade', index: list[0].index });
      }
    };

    const handleSelectTrade = (it: OverlayNpcTradeItem) => {
      setLocalSelectedIdx(it.index);
      setSelectedQty(1);
      onSendCommand({ type: 'npc_cmd', action: 'focus_trade', index: it.index });
    };

    const handlePickTrade = (it: OverlayNpcTradeItem, qty: number) => {
      setLocalSelectedIdx(it.index);
      onSendCommand({ type: 'npc_cmd', action: 'pick_trade', index: it.index, quantity: qty });
    };

    const selectedMaxTrade = selectedItem
      ? Math.max(0, selectedItem.maxQty ?? selectedItem.quantity)
      : 0;
    const clampedTradeQty =
      selectedMaxTrade > 0 ? Math.min(Math.max(1, selectedQty), selectedMaxTrade) : 0;
    const unitPrice = selectedItem?.price ?? 0;
    const totalOpeningPrice = unitPrice * Math.max(1, clampedTradeQty);
    const unitWeight = selectedItem?.unitWeightGrams ?? 0;
    const totalTradeWeight = unitWeight * Math.max(1, clampedTradeQty);

    const livePayMethod: string = (() => {
      if (!selectedItem) return 'cash';
      if (!selectedItem.isBuy && selectedItem.isIllegal) return 'dirty';
      if (selectedItem.isBuy && totalOpeningPrice > trade.playerCash) return 'bank';
      if (!selectedItem.isBuy && totalOpeningPrice > trade.npcCash) return 'bank';
      return 'cash';
    })();

    const isTradeBlocked = selectedMaxTrade <= 0;

    const leftWing = (
      <>
        <div className="inv-panel inv-wing-topbar">
          <div className="inv-topbar-group">
            <button type="button" className="inv-back-btn" onClick={handleBack}>
              <span className="inv-keycap">ESC</span>
              <span>KEMBALI</span>
            </button>
            <div className="inv-tabs">
              <button
                type="button"
                className={`inv-tab ${tradeTab === 'SELL' ? 'inv-tab--active' : ''}`}
                onClick={() => handleSwitchTab('SELL')}
              >
                JUAL · TAS ({sellItems.length})
              </button>
              <button
                type="button"
                className={`inv-tab ${tradeTab === 'BUY' ? 'inv-tab--active' : ''}`}
                onClick={() => handleSwitchTab('BUY')}
              >
                BELI · {trade.npcName || 'NPC'} ({buyItems.length})
              </button>
            </div>
          </div>
          {trade.badge && (
            <span className={`npc-menu-badge ${moodToneClass}`}>{trade.badge}</span>
          )}
        </div>

        <div className="inv-panel inv-grid-panel">
          <div className="inv-panel-head">
            <span className="inv-panel-title">
              {tradeTab === 'BUY'
                ? `BARANG BAWAAN ${trade.npcName || 'NPC'}`
                : 'BARANG DI TAS KAMU YANG BISA DIJUAL'}
            </span>
            <span className="inv-panel-hint">Klik atur jumlah · Klik 2x / Kanan tawar x1</span>
          </div>

          <div className="inv-grid-scroll-wrap">
            <div className="inv-grid-scroll">
              {activeList.length === 0 ? (
                <div className="npc-cockpit-empty">
                  {tradeTab === 'BUY'
                    ? `${trade.npcName || 'NPC'} tidak membawa barang untuk dijual.`
                    : 'Tidak ada barang di tas yang bisa dijual saat ini.'}
                </div>
              ) : (
                <div className="inv-grid">
                  {activeList.map((it) => {
                    const isSelected = selectedItem?.index === it.index;
                    const itemMax = it.maxQty ?? it.quantity;
                    const itemPay = it.payMethod || (it.useTransfer ? 'bank' : 'cash');
                    return (
                      <button
                        key={`trade-${it.index}-${it.icon}`}
                        type="button"
                        className={`inv-slot inv-slot--filled npc-inv-slot ${
                          isSelected ? 'inv-slot--selected' : ''
                        } ${itemMax <= 0 ? 'npc-inv-slot--blocked' : ''}`}
                        title={
                          itemMax <= 0
                            ? it.blockReason || 'Tidak bisa diproses'
                            : `${it.label} (${it.isBuy ? formatUsd(it.price) : `+${formatUsd(it.price)}`})`
                        }
                        onClick={() => handleSelectTrade(it)}
                        onDoubleClick={() => {
                          if (itemMax > 0) handlePickTrade(it, 1);
                        }}
                        onContextMenu={(e) => {
                          e.preventDefault();
                          if (itemMax > 0) handlePickTrade(it, 1);
                        }}
                      >
                        {it.isIllegal && (
                          <span className="npc-inv-tag npc-inv-tag--illegal">
                            {!it.isBuy ? 'KTR' : 'ILG'}
                          </span>
                        )}
                        {!it.isIllegal && itemPay === 'bank' && (
                          <span className="npc-inv-tag npc-inv-tag--bank">TF</span>
                        )}
                        {it.quantity > 1 && <span className="inv-slot-qty">x{it.quantity}</span>}
                        <div className="inv-slot-icon-wrap">
                          <ItemIcon icon={it.icon} label={it.label} size="md" />
                        </div>
                        <span
                          className={`npc-inv-slot-price ${
                            it.isBuy
                              ? ''
                              : it.isIllegal
                                ? 'npc-inv-slot-price--dirty'
                                : 'npc-inv-slot-price--sell'
                          }`}
                        >
                          {it.isBuy ? formatUsd(it.price) : `+${formatUsd(it.price)}`}
                        </span>
                      </button>
                    );
                  })}
                  {Array.from({ length: emptySlots }).map((_, idx) => (
                    <div
                      key={`trade-empty-${idx}`}
                      className="inv-slot inv-slot--empty npc-inv-slot"
                      aria-hidden="true"
                    />
                  ))}
                </div>
              )}
            </div>
          </div>
        </div>
      </>
    );

    const rightWing = (
      <>
        <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
          <div className="inv-cash-pill">
            <span className="inv-cash-val">{formatUsd(trade.playerCash)}</span>
            {trade.playerBank > 0 && (
              <>
                <span className="inv-cash-sep">|</span>
                <span className="inv-cash-val inv-cash-val--bank">
                  {formatUsd(trade.playerBank)}
                </span>
              </>
            )}
          </div>
          <span className="inv-slot-badge">
            KAS NPC <strong>{formatUsd(trade.npcCash)}</strong>
          </span>
        </div>

        <div className="inv-panel inv-inspector">
          {selectedItem ? (
            <>
              <div className="inv-hero">
                <span className="inv-type-badge">
                  {selectedItem.isBuy ? 'BELI DARI NPC' : 'JUAL KE NPC'}
                </span>
                {selectedItem.isIllegal && (
                  <span className="inv-hero-equipped">ILEGAL</span>
                )}
                <ItemIcon icon={selectedItem.icon} label={selectedItem.label} size="lg" />
              </div>

              <div className="inv-insp-body">
                <div className="inv-insp-title-row">
                  <h2 className="inv-insp-name">{selectedItem.label}</h2>
                  {selectedItem.quantity <= 1 && <span className="npc-qty-single-badge">x1</span>}
                </div>
                <p className="inv-insp-desc">
                  {selectedItem.isBuy
                    ? `Beli ${Math.max(1, clampedTradeQty)}x dari ${trade.npcName || 'NPC'} (harga buka ${formatUsd(totalOpeningPrice)}).`
                    : livePayMethod === 'dirty'
                      ? `Jual ${Math.max(1, clampedTradeQty)}x barang ilegal ke ${trade.npcName || 'NPC'} — dibayar tunai sebagai Uang Kotor.`
                      : `Jual ${Math.max(1, clampedTradeQty)}x ke ${trade.npcName || 'NPC'} (harga buka ${formatUsd(totalOpeningPrice)}).`}
                </p>

                <div className="inv-stat-grid">
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">
                      {clampedTradeQty > 1 ? `TOTAL (x${clampedTradeQty})` : 'HARGA BUKA'}
                    </span>
                    <span
                      className={`inv-stat-v ${
                        selectedItem.isBuy
                          ? ''
                          : livePayMethod === 'dirty'
                            ? 'npc-stat-v--dirty'
                            : 'npc-stat-v--sell'
                      }`}
                    >
                      {selectedItem.isBuy
                        ? formatUsd(totalOpeningPrice)
                        : `+${formatUsd(totalOpeningPrice)}`}
                    </span>
                  </div>
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">PEMBAYARAN</span>
                    <span
                      className={`inv-stat-v ${
                        livePayMethod === 'dirty'
                          ? 'npc-stat-v--dirty'
                          : livePayMethod === 'bank'
                            ? 'npc-stat-v--bank'
                            : ''
                      }`}
                    >
                      {resolvePayMethodLabel(livePayMethod)}
                    </span>
                  </div>
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">STOK / MAKS</span>
                    <span className="inv-stat-v">
                      x{selectedItem.quantity} (maks {selectedMaxTrade})
                    </span>
                  </div>
                  <div className="inv-stat-pill">
                    <span className="inv-stat-k">
                      {unitWeight > 0 ? 'TOTAL BERAT' : 'SAKU NPC'}
                    </span>
                    <span className="inv-stat-v">
                      {unitWeight > 0
                        ? formatKg(totalTradeWeight)
                        : `${npcSlotsUsed}/${npcSlotsMax} slot`}
                    </span>
                  </div>
                </div>

                {/* Stackable Quantity Stepper */}
                {selectedItem.quantity > 1 && selectedMaxTrade > 0 && (
                  <div className="npc-qty-box">
                    <div className="npc-qty-head">
                      <span className="npc-qty-label">JUMLAH TRANSAKSI</span>
                      <span className="npc-qty-max">
                        {formatUsd(unitPrice)} / unit · MAKS {selectedMaxTrade}
                      </span>
                    </div>
                    <div className="npc-qty-stepper">
                      <button
                        type="button"
                        className="npc-qty-step-btn"
                        disabled={clampedTradeQty <= 1}
                        onClick={() => setSelectedQty(Math.max(1, clampedTradeQty - 1))}
                      >
                        -
                      </button>
                      <span className="npc-qty-val">
                        {clampedTradeQty} / {selectedMaxTrade}
                      </span>
                      <button
                        type="button"
                        className="npc-qty-step-btn"
                        disabled={clampedTradeQty >= selectedMaxTrade}
                        onClick={() =>
                          setSelectedQty(Math.min(selectedMaxTrade, clampedTradeQty + 1))
                        }
                      >
                        +
                      </button>
                    </div>
                    <div className="npc-qty-presets">
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedTradeQty === 1 ? 'npc-qty-preset-btn--active' : ''
                        }`}
                        onClick={() => setSelectedQty(1)}
                      >
                        1
                      </button>
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedTradeQty === Math.max(1, Math.floor(selectedMaxTrade / 2)) &&
                          selectedMaxTrade > 1
                            ? 'npc-qty-preset-btn--active'
                            : ''
                        }`}
                        onClick={() =>
                          setSelectedQty(Math.max(1, Math.floor(selectedMaxTrade / 2)))
                        }
                      >
                        ½
                      </button>
                      <button
                        type="button"
                        className={`npc-qty-preset-btn ${
                          clampedTradeQty === selectedMaxTrade ? 'npc-qty-preset-btn--active' : ''
                        }`}
                        onClick={() => setSelectedQty(selectedMaxTrade)}
                      >
                        MAX ({selectedMaxTrade})
                      </button>
                    </div>
                  </div>
                )}
              </div>

              <div className="npc-insp-actions">
                <button
                  type="button"
                  disabled={isTradeBlocked}
                  className={`npc-cockpit-btn npc-cockpit-btn--primary ${
                    isTradeBlocked ? 'npc-cockpit-btn--disabled' : ''
                  }`}
                  onClick={() => {
                    if (!isTradeBlocked) handlePickTrade(selectedItem, clampedTradeQty);
                  }}
                >
                  {isTradeBlocked
                    ? selectedItem.blockReason || 'TIDAK DAPAT DIPROSES'
                    : selectedItem.isBuy
                      ? clampedTradeQty > 1
                        ? `TAWAR & BELI (x${clampedTradeQty})`
                        : 'TAWAR & BELI'
                      : clampedTradeQty > 1
                        ? `TAWAR & JUAL (x${clampedTradeQty})`
                        : 'TAWAR & JUAL'}
                </button>
                <button
                  type="button"
                  className="npc-cockpit-btn npc-cockpit-btn--ghost"
                  onClick={handleBack}
                >
                  KEMBALI
                </button>
              </div>
            </>
          ) : (
            <div className="npc-cockpit-empty">Pilih barang di sebelah kiri untuk mulai menawar.</div>
          )}
        </div>
      </>
    );

    return <VisorStage left={leftWing} right={rightWing} />;
  }

  // ==================== 3. HAGGLE & AI CONFIRM MODE (3D COCKPIT WITH MOUSE) ====================
  const isConfirm = trade.mode === 'ai_confirm';
  const showOpeningDiff =
    !isConfirm && trade.openingPrice > 0 && trade.currentPrice !== trade.openingPrice;
  const pctDiff = showOpeningDiff
    ? Math.round(((trade.currentPrice - trade.openingPrice) / trade.openingPrice) * 100)
    : 0;
  const patienceTone =
    trade.patience <= 1
      ? 'danger'
      : trade.patience * 2 <= trade.maxPatience
        ? 'warning'
        : 'good';

  const activePayMethod =
    trade.activePayMethod ||
    (trade.activeUseTransfer ? 'bank' : !trade.activeIsBuy && trade.activeIsIllegal ? 'dirty' : 'cash');

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button type="button" className="inv-back-btn" onClick={handleBack}>
            <span className="inv-keycap">ESC</span>
            <span>KEMBALI</span>
          </button>
          <span
            className={`npc-deal-pill ${
              trade.activeIsBuy ? 'npc-deal-pill--buy' : 'npc-deal-pill--sell'
            }`}
          >
            {trade.activeIsBuy ? 'BELI' : 'JUAL'}
          </span>
          <span className="npc-deal-title">{trade.npcName || 'NPC'}</span>
          {trade.badge && (
            <span className={`npc-menu-badge ${moodToneClass}`}>{trade.badge}</span>
          )}
        </div>
        <span
          className={`npc-deal-pay-tag ${
            activePayMethod === 'dirty'
              ? 'npc-deal-pay-tag--dirty'
              : activePayMethod === 'bank'
                ? 'npc-deal-pay-tag--transfer'
                : ''
          }`}
        >
          {resolvePayMethodLabel(activePayMethod)}
        </span>
      </div>

      <div className="inv-panel npc-haggle-stage-panel">
        <div className="npc-haggle-hero-box">
          <ItemIcon icon={trade.activeIcon} label={trade.activeLabel} size="lg" />
          <div className="npc-haggle-hero-info">
            <div className="npc-haggle-item-name">
              {trade.activeQty > 1 ? `${trade.activeQty}x ` : ''}
              {trade.activeLabel}
            </div>
            <div className="npc-deal-hero-sub">
              <span>{trade.activeIsBuy ? 'Beli dari NPC' : 'Jual ke NPC'}</span>
              {trade.activeIsIllegal && <span className="npc-deal-illegal">ILEGAL</span>}
            </div>
          </div>
        </div>

        <div className="npc-deal-price-block">
          <span className="npc-deal-price-label">
            {isConfirm
              ? 'TAWARAN DEAL AI'
              : trade.activeQty > 1
                ? `HARGA PAKET (${trade.activeQty}x) SAAT INI`
                : 'HARGA NPC SAAT INI'}
          </span>
          <div className="npc-deal-price-row">
            <span className="npc-deal-price-big">{formatUsd(trade.currentPrice)}</span>
            {showOpeningDiff && (
              <>
                <span className="npc-deal-price-old">{formatUsd(trade.openingPrice)}</span>
                <span className="npc-deal-price-delta">
                  {pctDiff > 0 ? `+${pctDiff}%` : `${pctDiff}%`}
                </span>
              </>
            )}
          </div>
        </div>

        {trade.maxPatience > 0 && (
          <div className="npc-deal-patience">
            <div className="npc-deal-patience-head">
              <span>KESABARAN NPC</span>
              <span>
                {trade.patience}/{trade.maxPatience}
              </span>
            </div>
            <div className="npc-deal-pips">
              {Array.from({ length: trade.maxPatience }).map((_, idx) => (
                <span
                  key={idx}
                  className={`npc-deal-pip ${
                    idx < trade.patience ? `npc-deal-pip--${patienceTone}` : ''
                  }`}
                />
              ))}
            </div>
          </div>
        )}
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <span className="inv-meta-label">SALDO</span>
        <div className="inv-cash-pill">
          <span className="inv-cash-val">{formatUsd(trade.playerCash)}</span>
          <span className="inv-cash-sep">|</span>
          <span className="inv-cash-val inv-cash-val--bank">NPC {formatUsd(trade.npcCash)}</span>
        </div>
      </div>

      <div className="inv-panel inv-inspector npc-haggle-actions-panel">
        <div className="inv-panel-head">
          <span className="inv-panel-title">
            {isConfirm ? 'KONFIRMASI DEAL' : 'PILIH TAWARAN'}
          </span>
          <span className="inv-panel-hint">Klik opsi untuk langsung eksekusi</span>
        </div>

        <div className="npc-haggle-opt-list">
          {(trade.options || []).map((opt, idx) => {
            const selected = idx === trade.selectedIndex;
            const cls = [
              'npc-haggle-opt-btn',
              selected ? 'npc-haggle-opt-btn--selected' : '',
              opt.isRisky ? 'npc-haggle-opt-btn--risky' : '',
            ]
              .filter(Boolean)
              .join(' ');
            return (
              <button
                key={`${opt.key}-${idx}`}
                type="button"
                className={cls}
                onClick={() =>
                  onSendCommand({
                    type: 'npc_cmd',
                    action: isConfirm ? 'ai_confirm' : 'haggle',
                    index: idx,
                  })
                }
              >
                <span className="npc-row-key">{opt.key}</span>
                <span className="npc-deal-opt-label">{opt.label}</span>
                <div className="npc-deal-opt-right">
                  {opt.priceTag && <span className="npc-deal-opt-price">{opt.priceTag}</span>}
                  {opt.deltaTag && <span className="npc-deal-opt-delta">{opt.deltaTag}</span>}
                </div>
              </button>
            );
          })}
        </div>
      </div>
    </>
  );

  return <VisorStage left={leftWing} right={rightWing} />;
};
