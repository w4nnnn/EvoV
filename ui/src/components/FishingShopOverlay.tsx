import React, { useEffect, useState } from 'react';
import type {
  OverlayFishingShopState,
  OverlayInventoryState,
} from '../types/inventory';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface FishingShopOverlayProps {
  inventory: OverlayInventoryState;
  fishingShop: OverlayFishingShopState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
}

type FishingTab = 'sell' | 'bait' | 'upgrade';
type FishingPay = 'cash' | 'bank' | 'dirty';

const BAIT_PRESETS = [1, 5, 10, 20];

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  return `$${Math.abs(safe).toLocaleString('en-US')}`;
}

export const FishingShopOverlay: React.FC<FishingShopOverlayProps> = ({
  inventory,
  fishingShop,
  onSendCommand,
}) => {
  const isFence = fishingShop.isIllegalFence;
  const [tab, setTab] = useState<FishingTab>('sell');
  const [selectedIdx, setSelectedIdx] = useState<number>(0);
  const [baitQty, setBaitQty] = useState<number>(5);
  const [payMethod, setPayMethod] = useState<FishingPay>(isFence ? 'dirty' : 'cash');

  useEffect(() => {
    setPayMethod(isFence ? 'dirty' : 'cash');
    setSelectedIdx(0);
  }, [isFence, fishingShop.buyerName]);

  useEffect(() => {
    const len =
      tab === 'sell'
        ? fishingShop.fish.length
        : tab === 'bait'
          ? fishingShop.baits.length
          : fishingShop.upgrades.length;
    if (selectedIdx >= len) {
      setSelectedIdx(0);
    }
  }, [tab, fishingShop.fish.length, fishingShop.baits.length, fishingShop.upgrades.length, selectedIdx]);

  const activeFish = fishingShop.fish[selectedIdx] ?? null;
  const activeBait = fishingShop.baits[selectedIdx] ?? null;
  const activeUpgrade = fishingShop.upgrades[selectedIdx] ?? null;

  const canAfford = (cost: number, method: FishingPay): boolean => {
    if (cost <= 0) return true;
    if (method === 'dirty') return fishingShop.dirtyMoney >= cost;
    if (method === 'bank') return inventory.bank >= cost;
    return inventory.cash >= cost;
  };

  const resolvePay = (dirtyOnly: boolean): FishingPay => {
    if (isFence) {
      if (dirtyOnly) return 'dirty';
      return payMethod === 'dirty' ? 'dirty' : 'cash';
    }
    return payMethod === 'bank' ? 'bank' : 'cash';
  };

  const renderPayToggle = (dirtyOnly: boolean, label: string) => {
    if (isFence && dirtyOnly) {
      return (
        <div className="shop-pay-readonly">
          <span>{label}</span>
          <strong className="shop-dirty-tag">DIRTY MONEY WAJIB</strong>
        </div>
      );
    }
    return (
      <div className="shop-pay-block">
        <div className="shop-pay-label">{label}</div>
        <div className="shop-pay-toggle">
          <button
            type="button"
            className={`shop-pay-opt ${payMethod === 'cash' ? 'shop-pay-opt--cash' : ''}`}
            onClick={() => setPayMethod('cash')}
          >
            TUNAI
          </button>
          {isFence ? (
            <button
              type="button"
              className={`shop-pay-opt ${payMethod === 'dirty' ? 'shop-pay-opt--dirty' : ''}`}
              onClick={() => setPayMethod('dirty')}
            >
              DIRTY MONEY
            </button>
          ) : (
            <button
              type="button"
              className={`shop-pay-opt ${payMethod === 'bank' ? 'shop-pay-opt--bank' : ''}`}
              onClick={() => setPayMethod('bank')}
            >
              TRANSFER BANK
            </button>
          )}
        </div>
      </div>
    );
  };

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button
            type="button"
            className="inv-back-btn"
            onClick={() => onSendCommand({ type: 'fishing_shop_cmd', action: 'close' })}
          >
            <span className="inv-keycap">ESC</span>
            <span>TUTUP</span>
          </button>
          <span className="shop-store-title">{fishingShop.buyerName}</span>
        </div>

        <div className="inv-tabs">
          <button
            type="button"
            className={`inv-tab ${tab === 'sell' ? 'inv-tab--active' : ''}`}
            onClick={() => { setTab('sell'); setSelectedIdx(0); }}
          >
            JUAL IKAN
          </button>
          <button
            type="button"
            className={`inv-tab ${tab === 'bait' ? 'inv-tab--active' : ''}`}
            onClick={() => { setTab('bait'); setSelectedIdx(0); }}
          >
            BELI UMPAN
          </button>
          <button
            type="button"
            className={`inv-tab ${tab === 'upgrade' ? 'inv-tab--active' : ''}`}
            onClick={() => { setTab('upgrade'); setSelectedIdx(0); }}
          >
            UPGRADE ALAT
          </button>
        </div>
      </div>

      <div className="inv-panel shop-catalog-panel">
        <div className="shop-catalog-scroll">
          {tab === 'sell' && (
            fishingShop.fish.length === 0 ? (
              <div className="shop-cart-empty">
                {isFence
                  ? 'Tidak ada ikan dilindungi (Stingray / Sea Turtle / Hiu) di tas.'
                  : 'Tidak ada ikan legal di tas. Memancing dulu di pinggir air.'}
              </div>
            ) : (
              <div className="shop-grid">
                {fishingShop.fish.map((f, idx) => (
                  <button
                    key={f.itemName}
                    type="button"
                    className={`shop-card shop-card--clickable ${idx === selectedIdx ? 'shop-card--active' : ''}`}
                    onClick={() => setSelectedIdx(idx)}
                  >
                    <div className="shop-card-top">
                      <span className="shop-price-pill">{formatUsd(f.unitPrice)}</span>
                      <span className="shop-stock-pill">×{f.quantity}</span>
                    </div>
                    <div className="shop-card-icon">
                      <ItemIcon icon={f.icon} label={f.label} size="md" />
                    </div>
                    <div className="shop-card-name">{f.label}</div>
                    <div className="shop-card-sub">
                      Total {formatUsd(f.totalPayout)}
                      {f.trophyCount > 0 ? ` · ${f.trophyCount} Trophy` : ''}
                    </div>
                  </button>
                ))}
              </div>
            )
          )}

          {tab === 'bait' && (
            <div className="shop-grid">
              {fishingShop.baits.map((b, idx) => (
                <button
                  key={b.itemName}
                  type="button"
                  className={`shop-card shop-card--clickable ${idx === selectedIdx ? 'shop-card--active' : ''}`}
                  onClick={() => setSelectedIdx(idx)}
                >
                  <div className="shop-card-top">
                    <span className="shop-price-pill">
                      {formatUsd(b.unitPrice)}{b.dirtyOnly ? ' DIRTY' : ''}
                    </span>
                    <span className="shop-stock-pill">Tas: {b.ownedQuantity}</span>
                  </div>
                  <div className="shop-card-icon">
                    <ItemIcon icon={b.icon} label={b.label} size="md" />
                  </div>
                  <div className="shop-card-name">{b.label}</div>
                  <div className="shop-card-sub">{b.description}</div>
                </button>
              ))}
            </div>
          )}

          {tab === 'upgrade' && (
            <div className="shop-upgrade-grid">
              {fishingShop.upgrades.map((u, idx) => (
                <button
                  key={u.kind}
                  type="button"
                  className={`shop-upgrade-card ${idx === selectedIdx ? 'shop-card--active' : ''}`}
                  onClick={() => setSelectedIdx(idx)}
                >
                  <div className="shop-card-top">
                    <span className="shop-upg-kind">{u.displayName.toUpperCase()}</span>
                    <span className="shop-price-pill">
                      {u.isMax ? 'MAX' : `${formatUsd(u.cost)}${u.dirtyOnly ? ' DIRTY' : ''}`}
                    </span>
                  </div>
                  <div className="shop-upg-title">{u.tierName}</div>
                  <div className="shop-upg-lv">Level {u.currentLevel} / {u.displayMaxLevel}</div>
                  <div className="shop-pips">
                    {Array.from({ length: u.displayMaxLevel }, (_, lv) => (
                      <span
                        key={lv}
                        className={`shop-pip ${lv < u.currentLevel ? (lv >= 3 ? 'shop-pip--dirty' : 'shop-pip--on') : ''}`}
                      />
                    ))}
                  </div>
                  <div className="shop-card-sub">
                    {u.isMax ? 'Level maksimal tercapai' : `Berikutnya: ${u.nextTierName}`}
                  </div>
                </button>
              ))}
            </div>
          )}
        </div>
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <div className="shop-funds-row">
          <span className="ctr-cash-pill">TUNAI {formatUsd(inventory.cash)}</span>
          {isFence ? (
            <span className="shop-dirty-pill">DIRTY {formatUsd(fishingShop.dirtyMoney)}</span>
          ) : (
            <span className="shop-bank-pill">BANK {formatUsd(inventory.bank)}</span>
          )}
        </div>
      </div>

      <div className="inv-panel shop-checkout-panel">
        {tab === 'sell' && (
          <>
            {activeFish ? (
              <div className="shop-detail-body">
                <div className="shop-detail-hero">
                  <ItemIcon icon={activeFish.icon} label={activeFish.label} size="lg" />
                  <div>
                    <div className="shop-detail-title">{activeFish.label}</div>
                    <div className="shop-detail-sub">
                      {activeFish.tier} · {activeFish.isIllegal ? 'Ilegal (Dirty Money)' : 'Legal'}
                    </div>
                  </div>
                </div>
                <div className="shop-stat-grid">
                  <div>
                    <span>HARGA</span>
                    <strong>{formatUsd(activeFish.unitPrice)}</strong>
                  </div>
                  <div>
                    <span>TROPHY</span>
                    <strong>{activeFish.trophyCount > 0 ? `${activeFish.trophyCount} (+40%)` : '-'}</strong>
                  </div>
                  <div>
                    <span>TOTAL</span>
                    <strong className="shop-text-ok">{formatUsd(activeFish.totalPayout)}</strong>
                  </div>
                </div>
                <div className="shop-detail-desc">{activeFish.description}</div>
              </div>
            ) : (
              <div className="shop-cart-empty">Tidak ada tangkapan untuk dijual.</div>
            )}

            {fishingShop.notice && (
              <div className={`shop-notice ${fishingShop.noticeIsError ? 'shop-notice--err' : 'shop-notice--ok'}`}>
                {fishingShop.notice}
              </div>
            )}

            {!isFence && renderPayToggle(false, 'TERIMA PEMBAYARAN VIA')}

            <div className="shop-action-stack">
              <button
                type="button"
                className="shop-secondary-btn"
                disabled={!activeFish}
                onClick={() => {
                  if (!activeFish) return;
                  onSendCommand({
                    type: 'fishing_shop_cmd',
                    action: 'sell_species',
                    itemName: activeFish.itemName,
                    paymentMethod: isFence ? 'dirty' : resolvePay(false),
                  });
                }}
              >
                {activeFish ? `JUAL ${activeFish.label} (${formatUsd(activeFish.totalPayout)})` : 'JUAL SPESIES'}
              </button>
              <button
                type="button"
                className="shop-checkout-btn"
                disabled={fishingShop.totalFishCount <= 0}
                onClick={() =>
                  onSendCommand({
                    type: 'fishing_shop_cmd',
                    action: 'sell_all',
                    paymentMethod: isFence ? 'dirty' : resolvePay(false),
                  })
                }
              >
                {fishingShop.totalFishCount > 0
                  ? `JUAL SEMUA ${fishingShop.totalFishCount} EKOR (${formatUsd(fishingShop.totalFishPayout)})`
                  : 'JUAL SEMUA'}
              </button>
            </div>
          </>
        )}

        {tab === 'bait' && activeBait && (() => {
          const method = resolvePay(activeBait.dirtyOnly);
          const totalCost = activeBait.unitPrice * baitQty;
          const affordable = canAfford(totalCost, method);
          return (
            <>
              <div className="shop-detail-body">
                <div className="shop-detail-hero">
                  <ItemIcon icon={activeBait.icon} label={activeBait.label} size="lg" />
                  <div>
                    <div className="shop-detail-title">{activeBait.label}</div>
                    <div className="shop-detail-sub">
                      {formatUsd(activeBait.unitPrice)} / pcs · Di tas: {activeBait.ownedQuantity}
                    </div>
                  </div>
                </div>
                <div className="shop-detail-desc">{activeBait.description}</div>
                <div className="shop-preset-row">
                  {BAIT_PRESETS.map((n) => (
                    <button
                      key={n}
                      type="button"
                      className={`shop-preset-btn ${baitQty === n ? 'shop-preset-btn--active' : ''}`}
                      onClick={() => setBaitQty(n)}
                    >
                      ×{n}
                    </button>
                  ))}
                </div>
              </div>

              {fishingShop.notice && (
                <div className={`shop-notice ${fishingShop.noticeIsError ? 'shop-notice--err' : 'shop-notice--ok'}`}>
                  {fishingShop.notice}
                </div>
              )}

              {renderPayToggle(activeBait.dirtyOnly, 'METODE BAYAR')}

              <button
                type="button"
                className="shop-checkout-btn"
                disabled={!affordable}
                onClick={() =>
                  onSendCommand({
                    type: 'fishing_shop_cmd',
                    action: 'buy_bait',
                    itemName: activeBait.itemName,
                    qty: baitQty,
                    paymentMethod: method,
                  })
                }
              >
                {affordable
                  ? `BELI ×${baitQty} (${formatUsd(totalCost)})`
                  : 'SALDO TIDAK CUKUP'}
              </button>
            </>
          );
        })()}

        {tab === 'upgrade' && activeUpgrade && (() => {
          const method = resolvePay(activeUpgrade.dirtyOnly);
          const affordable = !activeUpgrade.isMax && canAfford(activeUpgrade.cost, method);
          return (
            <>
              <div className="shop-detail-body">
                <div className="shop-detail-title">{activeUpgrade.tierName}</div>
                <div className="shop-detail-sub">
                  {activeUpgrade.displayName} · Level {activeUpgrade.currentLevel}/{activeUpgrade.displayMaxLevel}
                </div>
                <div className="shop-upg-box">
                  <span>BONUS AKTIF</span>
                  <p>{activeUpgrade.currentBonus}</p>
                </div>
                {!activeUpgrade.isMax && (
                  <div className="shop-upg-box shop-upg-box--next">
                    <span>BERIKUTNYA: {activeUpgrade.nextTierName}</span>
                    <p>{activeUpgrade.nextBonus}</p>
                  </div>
                )}
              </div>

              {fishingShop.notice && (
                <div className={`shop-notice ${fishingShop.noticeIsError ? 'shop-notice--err' : 'shop-notice--ok'}`}>
                  {fishingShop.notice}
                </div>
              )}

              {!activeUpgrade.isMax && renderPayToggle(activeUpgrade.dirtyOnly, 'METODE BAYAR')}

              <button
                type="button"
                className="shop-checkout-btn"
                disabled={activeUpgrade.isMax || !affordable}
                onClick={() =>
                  onSendCommand({
                    type: 'fishing_shop_cmd',
                    action: 'upgrade_gear',
                    upgradeKind: activeUpgrade.kind,
                    paymentMethod: method,
                  })
                }
              >
                {activeUpgrade.isMax
                  ? 'LEVEL MAKSIMAL'
                  : affordable
                    ? `UPGRADE (${formatUsd(activeUpgrade.cost)})`
                    : 'SALDO TIDAK CUKUP'}
              </button>
            </>
          );
        })()}
      </div>
    </>
  );

  return <VisorStage left={leftWing} right={rightWing} initialCursor={inventory.cursor} />;
};
