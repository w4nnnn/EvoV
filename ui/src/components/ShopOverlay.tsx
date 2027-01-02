import React, { useEffect, useMemo, useState } from 'react';
import type {
  OverlayInventoryState,
  OverlayRetailShopOffer,
  OverlayRetailShopState,
} from '../types/inventory';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface ShopOverlayProps {
  inventory: OverlayInventoryState;
  shop: OverlayRetailShopState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
}

type ShopTabKey = 'ALL' | 'FOOD' | 'MEDICAL' | 'UTILITY';
type PayMethod = 'cash' | 'bank';

const RETAIL_TABS: { key: ShopTabKey; label: string }[] = [
  { key: 'ALL', label: 'SEMUA' },
  { key: 'FOOD', label: 'MAKANAN' },
  { key: 'MEDICAL', label: 'MEDIS' },
  { key: 'UTILITY', label: 'UTILITAS' },
];

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  return `${safe < 0 ? '-' : ''}$${Math.abs(safe).toLocaleString('en-US')}`;
}

function formatKg(grams: number): string {
  if (!Number.isFinite(grams) || grams <= 0) return '0.0';
  return (grams / 1000).toFixed(1);
}

export const ShopOverlay: React.FC<ShopOverlayProps> = ({
  inventory,
  shop,
  onSendCommand,
}) => {
  const [activeTab, setActiveTab] = useState<ShopTabKey>(shop.isPharmacy ? 'MEDICAL' : 'ALL');
  const [paymentMethod, setPaymentMethod] = useState<PayMethod>('cash');
  const [cart, setCart] = useState<Record<string, number>>({});

  useEffect(() => {
    setActiveTab(shop.isPharmacy ? 'MEDICAL' : 'ALL');
    setCart({});
  }, [shop.storeId, shop.isPharmacy]);

  const offerByName = useMemo(() => {
    const map = new Map<string, OverlayRetailShopOffer>();
    for (const o of shop.offers) {
      map.set(o.itemName, o);
    }
    return map;
  }, [shop.offers]);

  const filteredOffers = useMemo(() => {
    if (shop.isPharmacy || activeTab === 'ALL') return shop.offers;
    return shop.offers.filter((o) => o.category === activeTab);
  }, [shop.offers, shop.isPharmacy, activeTab]);

  const cartEntries = useMemo(() => {
    const list: { offer: OverlayRetailShopOffer; qty: number }[] = [];
    for (const [name, qty] of Object.entries(cart)) {
      if (qty <= 0) continue;
      const offer = offerByName.get(name);
      if (offer) list.push({ offer, qty });
    }
    return list;
  }, [cart, offerByName]);

  const addToCart = (offer: OverlayRetailShopOffer, delta: number) => {
    setCart((prev) => {
      const cur = prev[offer.itemName] || 0;
      const maxAllowed =
        offer.stock >= 0 ? Math.min(offer.maxPerPurchase, offer.stock) : offer.maxPerPurchase;
      const next = Math.max(0, Math.min(maxAllowed, cur + delta));
      const copy = { ...prev };
      if (next <= 0) delete copy[offer.itemName];
      else copy[offer.itemName] = next;
      return copy;
    });
  };

  const subtotal = useMemo(
    () => cartEntries.reduce((sum, e) => sum + e.offer.price * e.qty, 0),
    [cartEntries],
  );
  const cartWeightGrams = useMemo(
    () => cartEntries.reduce((sum, e) => sum + e.offer.weightGrams * e.qty, 0),
    [cartEntries],
  );

  const availableFunds = paymentMethod === 'bank' ? inventory.bank : inventory.cash;
  const remainingFunds = availableFunds - subtotal;
  const overBudget = subtotal > availableFunds;
  const projectedGrams = inventory.weightGrams + cartWeightGrams;
  const overWeight = !inventory.infiniteMode && inventory.maxWeightGrams > 0 && projectedGrams > inventory.maxWeightGrams;
  const curWeightPct =
    inventory.maxWeightGrams > 0
      ? Math.min(100, Math.round((inventory.weightGrams / inventory.maxWeightGrams) * 100))
      : 0;
  const projWeightPct =
    inventory.maxWeightGrams > 0
      ? Math.min(100, Math.round((projectedGrams / inventory.maxWeightGrams) * 100))
      : 0;

  const validationError = overBudget
    ? paymentMethod === 'bank'
      ? 'Saldo bank tidak cukup'
      : 'Uang tunai tidak cukup'
    : overWeight
      ? 'Melebihi batas berat tas'
      : '';

  const canCheckout = cartEntries.length > 0 && !validationError;

  const handleCheckout = () => {
    if (!canCheckout) return;
    const cartSpec = cartEntries.map((e) => `${e.offer.itemName}:${e.qty}`).join(',');
    onSendCommand({
      type: 'shop_cmd',
      action: 'checkout',
      paymentMethod,
      cart: cartSpec,
    });
    setCart({});
  };

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button
            type="button"
            className="inv-back-btn"
            onClick={() => onSendCommand({ type: 'shop_cmd', action: 'close' })}
          >
            <span className="inv-keycap">ESC</span>
            <span>TUTUP</span>
          </button>
          <span className="shop-store-title">{shop.title}</span>
        </div>

        {!shop.isPharmacy ? (
          <div className="inv-tabs">
            {RETAIL_TABS.map((t) => (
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
        ) : (
          <span className="inv-slot-badge">APOTEK MEDIS</span>
        )}
      </div>

      <div className="inv-panel shop-catalog-panel">
        <div className="shop-catalog-scroll">
          <div className="shop-grid">
            {filteredOffers.map((offer) => {
              const inCart = cart[offer.itemName] || 0;
              const outOfStock = offer.stock === 0;
              const maxAllowed =
                offer.stock >= 0 ? Math.min(offer.maxPerPurchase, offer.stock) : offer.maxPerPurchase;
              const atLimit = outOfStock || inCart >= maxAllowed;
              return (
                <div
                  key={offer.itemName}
                  className={`shop-card ${inCart > 0 ? 'shop-card--active' : ''} ${outOfStock ? 'shop-card--disabled' : ''}`}
                >
                  <div className="shop-card-top">
                    <span className="shop-price-pill">{formatUsd(offer.price)}</span>
                    {offer.stock >= 0 ? (
                      <span className={`shop-stock-pill ${outOfStock ? 'shop-stock-pill--empty' : ''}`}>
                        {outOfStock ? 'HABIS' : `${offer.stock}/${offer.capacity}`}
                      </span>
                    ) : (
                      <span className="shop-weight-tag">
                        {offer.weightGrams >= 1000
                          ? `${formatKg(offer.weightGrams)} kg`
                          : `${Math.round(offer.weightGrams)} g`}
                      </span>
                    )}
                  </div>

                  <div className="shop-card-icon">
                    <ItemIcon icon={offer.icon} label={offer.label} size="md" />
                    {inCart > 0 && <span className="shop-cart-badge">×{inCart}</span>}
                  </div>

                  <div className="shop-card-name">{offer.label}</div>
                  <div className="shop-card-sub">{offer.effects || offer.description || '\u00A0'}</div>

                  <div className="shop-card-actions">
                    <button
                      type="button"
                      className="shop-add-btn"
                      disabled={atLimit}
                      onClick={() => addToCart(offer, 1)}
                    >
                      +1
                    </button>
                    <button
                      type="button"
                      className="shop-add-btn"
                      disabled={atLimit}
                      onClick={() => addToCart(offer, 5)}
                    >
                      +5
                    </button>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <div className="shop-funds-row">
          <span className="ctr-cash-pill">TUNAI {formatUsd(inventory.cash)}</span>
          <span className="shop-bank-pill">BANK {formatUsd(inventory.bank)}</span>
        </div>
        {cartEntries.length > 0 && (
          <button type="button" className="shop-clear-btn" onClick={() => setCart({})}>
            KOSONGKAN
          </button>
        )}
      </div>

      <div className="inv-panel shop-checkout-panel">
        <div className="shop-section-head">
          <span>KERANJANG BELANJA</span>
          <span className="inv-slot-badge">
            <strong>{cartEntries.reduce((s, e) => s + e.qty, 0)}</strong> ITEM
          </span>
        </div>

        <div className="shop-cart-list">
          {cartEntries.length === 0 ? (
            <div className="shop-cart-empty">
              Pilih barang di katalog kiri dengan tombol +1 atau +5.
            </div>
          ) : (
            cartEntries.map(({ offer, qty }) => (
              <div key={offer.itemName} className="shop-cart-row">
                <div className="shop-cart-info">
                  <div className="shop-cart-name">{offer.label}</div>
                  <div className="shop-cart-sub">
                    {formatUsd(offer.price)} × {qty} = {formatUsd(offer.price * qty)}
                  </div>
                </div>
                <div className="shop-cart-step">
                  <button
                    type="button"
                    className="ctr-qty-btn"
                    onClick={() => addToCart(offer, -1)}
                  >
                    -
                  </button>
                  <button
                    type="button"
                    className="ctr-qty-btn"
                    onClick={() => addToCart(offer, 1)}
                  >
                    +
                  </button>
                </div>
              </div>
            ))
          )}
        </div>

        {shop.notice && (
          <div className={`shop-notice ${shop.noticeIsError ? 'shop-notice--err' : 'shop-notice--ok'}`}>
            {shop.notice}
          </div>
        )}

        <div className="shop-pay-toggle">
          <button
            type="button"
            className={`shop-pay-opt ${paymentMethod === 'cash' ? 'shop-pay-opt--cash' : ''}`}
            onClick={() => setPaymentMethod('cash')}
          >
            TUNAI
          </button>
          <button
            type="button"
            className={`shop-pay-opt ${paymentMethod === 'bank' ? 'shop-pay-opt--bank' : ''}`}
            onClick={() => setPaymentMethod('bank')}
          >
            TRANSFER BANK
          </button>
        </div>

        <div className={`shop-summary ${overBudget || overWeight ? 'shop-summary--warn' : ''}`}>
          <div className="shop-sum-row">
            <span>SUBTOTAL</span>
            <strong>{formatUsd(subtotal)}</strong>
          </div>
          <div className="shop-sum-row">
            <span>{paymentMethod === 'bank' ? 'SISA BANK' : 'SISA TUNAI'}</span>
            <strong className={overBudget ? 'shop-text-err' : 'shop-text-ok'}>
              {formatUsd(remainingFunds)}
            </strong>
          </div>
          <div className="shop-sum-row">
            <span>MUATAN TAS</span>
            <span className={overWeight ? 'shop-text-err' : ''}>
              {inventory.infiniteMode
                ? 'DEV - INF'
                : `${formatKg(inventory.weightGrams)} -> ${formatKg(projectedGrams)} / ${formatKg(inventory.maxWeightGrams)} kg`}
            </span>
          </div>
          {!inventory.infiniteMode && (
            <div className="shop-weight-track">
              <span
                className={`shop-weight-proj ${overWeight ? 'shop-weight-proj--err' : ''}`}
                style={{ width: `${projWeightPct}%` }}
              />
              <span className="shop-weight-cur" style={{ width: `${curWeightPct}%` }} />
            </div>
          )}
        </div>

        <button
          type="button"
          className="shop-checkout-btn"
          disabled={!canCheckout}
          onClick={handleCheckout}
        >
          {validationError
            ? validationError
            : cartEntries.length === 0
              ? `BAYAR (${paymentMethod === 'bank' ? 'TRANSFER' : 'TUNAI'})`
              : `BAYAR ${formatUsd(subtotal)}`}
        </button>
      </div>
    </>
  );

  return <VisorStage left={leftWing} right={rightWing} initialCursor={inventory.cursor} />;
};
