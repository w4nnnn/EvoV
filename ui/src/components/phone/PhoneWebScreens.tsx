import React, { useEffect, useRef } from 'react';
import type {
  PhoneGangsHubState,
  PhonePropertyDetailState,
  PhonePropertyListState,
  PhoneRetailPortalState,
} from '../../types/phone';
import { formatCash, AppIconSvg } from './phoneShared';

const DynastyArchSvg: React.FC<{ isBusiness: boolean; variant: number }> = ({
  isBusiness,
  variant,
}) => {
  if (isBusiness) {
    return (
      <svg viewBox="0 0 120 48" width="108" height="44" fill="none" className="d8m-arch-svg">
        <path
          d="M18 42V20h84v22M14 20l8-10h76l8 10M14 20h92"
          stroke="currentColor"
          strokeWidth="1.6"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <rect x="28" y="26" width="22" height="16" rx="1.5" stroke="currentColor" strokeWidth="1.5" />
        <rect x="58" y="26" width="34" height="10" rx="1.5" stroke="currentColor" strokeWidth="1.5" />
        <line x1="10" y1="42" x2="110" y2="42" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
      </svg>
    );
  }
  if (variant % 3 === 0) {
    return (
      <svg viewBox="0 0 120 48" width="108" height="44" fill="none" className="d8m-arch-svg">
        <path
          d="M34 42V10h36v32M70 21h22v21M24 25h10v17"
          stroke="currentColor"
          strokeWidth="1.6"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <path
          d="M42 17h6M56 17h6M42 24h6M56 24h6M42 31h6M56 31h6M77 28h8M77 35h8"
          stroke="currentColor"
          strokeWidth="1.6"
          strokeLinecap="round"
        />
        <line x1="12" y1="42" x2="108" y2="42" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
      </svg>
    );
  }
  if (variant % 3 === 1) {
    return (
      <svg viewBox="0 0 120 48" width="108" height="44" fill="none" className="d8m-arch-svg">
        <path
          d="M20 26L56 10l36 16M28 23v19h56V23"
          stroke="currentColor"
          strokeWidth="1.6"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <rect x="49" y="29" width="14" height="13" rx="1.5" stroke="currentColor" strokeWidth="1.5" />
        <rect x="35" y="27" width="9" height="7" rx="1" stroke="currentColor" strokeWidth="1.4" />
        <rect x="68" y="27" width="9" height="7" rx="1" stroke="currentColor" strokeWidth="1.4" />
        <line x1="12" y1="42" x2="108" y2="42" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
      </svg>
    );
  }
  return (
    <svg viewBox="0 0 120 48" width="108" height="44" fill="none" className="d8m-arch-svg">
      <path
        d="M18 42V21h44v21M62 15h36v27M15 21h50M58 15h44"
        stroke="currentColor"
        strokeWidth="1.6"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <rect x="26" y="28" width="14" height="8" rx="1" stroke="currentColor" strokeWidth="1.4" />
      <rect x="45" y="28" width="10" height="14" rx="1" stroke="currentColor" strokeWidth="1.4" />
      <rect x="70" y="22" width="20" height="9" rx="1" stroke="currentColor" strokeWidth="1.4" />
      <line x1="10" y1="42" x2="110" y2="42" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
    </svg>
  );
};

export const PropertyListScreenView: React.FC<{
  propertyList: PhonePropertyListState;
  totalFunds: number;
}> = ({ propertyList, totalFunds }) => {
  const isBusiness = propertyList.tabIndex === 1;
  const feedRef = useRef<HTMLDivElement | null>(null);
  const selectedRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const feed = feedRef.current;
    const card = selectedRef.current;
    if (!feed || !card) return;
    const padTop = 10;
    const padBottom = 18;
    const cardTop = card.offsetTop;
    const cardBottom = cardTop + card.offsetHeight;
    const viewTop = feed.scrollTop;
    const viewBottom = viewTop + feed.clientHeight;

    if (cardTop - padTop < viewTop) {
      feed.scrollTop = Math.max(0, cardTop - padTop);
    } else if (cardBottom + padBottom > viewBottom) {
      feed.scrollTop = cardBottom + padBottom - feed.clientHeight;
    }
  }, [propertyList.tabIndex, propertyList.selectedIndex]);

  return (
    <div className="d8m-root">
      <header className="d8m-appbar">
        <div className="d8m-brand">
          <span className="d8m-logo">
            <AppIconSvg id="dynasty" size={14} />
          </span>
          <span className="d8m-brand-name">Dynasty 8</span>
        </div>
        <span className="d8m-funds-chip">{formatCash(totalFunds)}</span>
      </header>

      <div className="d8m-intro">
        <h1 className="d8m-headline">
          {isBusiness ? 'Kelola bisnis ritel Los Santos' : 'Cari hunian yang pas untuk Anda'}
        </h1>

        <div className="d8m-seg" role="tablist">
          <div className={`d8m-seg-item ${!isBusiness ? 'd8m-seg-item--active' : ''}`}>
            Hunian
          </div>
          <div className={`d8m-seg-item ${isBusiness ? 'd8m-seg-item--active' : ''}`}>
            Bisnis Ritel
          </div>
        </div>

        <div className="d8m-stats-strip">
          <div className="d8m-stat-box">
            <span className="d8m-stat-label">Milik</span>
            <span className="d8m-stat-val">{propertyList.ownedProperties ?? 0} unit</span>
          </div>
          <div className="d8m-stat-box">
            <span className="d8m-stat-label">Sewa</span>
            <span className="d8m-stat-val">{propertyList.rentedProperties ?? 0} unit</span>
          </div>
          <div className="d8m-stat-box">
            <span className="d8m-stat-label">Ritel</span>
            <span className="d8m-stat-val">{propertyList.managedBusinesses ?? 0} toko</span>
          </div>
        </div>
      </div>

      <div className="d8m-feed-head">
        <span className="d8m-feed-title">
          {isBusiness ? 'Daftar Bisnis Ritel' : 'Rekomendasi Properti'}
        </span>
        <span className="d8m-feed-count">
          {propertyList.totalCount} {isBusiness ? 'toko' : 'hunian'}
        </span>
      </div>

      <div className="d8m-feed" ref={feedRef}>
        {propertyList.items.length === 0 ? (
          <div className="d8m-empty">Belum ada daftar tersedia.</div>
        ) : (
          propertyList.items.map((item) => {
            const selected = item.index === propertyList.selectedIndex;
            const isAlert = item.badgeTone === 'danger' || Boolean(item.hasEvent);
            const bannerVariant = isAlert
              ? 'alert'
              : isBusiness
                ? 'biz'
                : `v${item.index % 3}`;
            return (
              <div
                key={`${propertyList.tabIndex}-${item.index}-${item.title}`}
                ref={selected ? selectedRef : null}
                className={`d8m-card ${selected ? 'd8m-card--selected' : ''} ${isAlert ? 'd8m-card--alert' : ''}`}
              >
                <div className="d8m-card-media-wrap">
                  <div className={`d8m-card-banner d8m-card-banner--${bannerVariant}`}>
                    <DynastyArchSvg isBusiness={isBusiness} variant={item.index} />
                    {item.badge && (
                      <span className={`d8m-badge d8m-badge--${item.badgeTone}`}>{item.badge}</span>
                    )}
                    <span className="d8m-code-pill">
                      {item.code || `${isBusiness ? 'RT' : 'D8'}-${String(item.index + 1).padStart(2, '0')}`}
                    </span>
                  </div>
                </div>

                <div className="d8m-card-body">
                  <div className="d8m-price-row">
                    <span className="d8m-price">{item.priceLabel || item.bottomLine}</span>
                    {item.pillText && (
                      <span className={`d8m-pill ${isAlert ? 'd8m-pill--alert' : ''}`}>
                        {item.pillText}
                      </span>
                    )}
                  </div>
                  <div className="d8m-card-title">{item.title}</div>
                  <div className="d8m-card-sub">{item.subLine}</div>
                </div>
              </div>
            );
          })
        )}
      </div>
    </div>
  );
};

export const PropertyDetailScreenView: React.FC<{ detail: PhonePropertyDetailState }> = ({ detail }) => (
  <div className="d8m-root">
    <header className="d8m-appbar">
      <div className="d8m-brand">
        <span className="d8m-logo">
          <AppIconSvg id="dynasty" size={14} />
        </span>
        <span className="d8m-brand-name">Dynasty 8</span>
      </div>
      {detail.statusBadge && (
        <span className={`d8m-badge d8m-badge--inline d8m-badge--${detail.statusTone}`}>
          {detail.statusBadge}
        </span>
      )}
    </header>

    {!detail.found ? (
      <div className="d8m-empty">Properti tidak ditemukan.</div>
    ) : (
      <div className="d8m-detail-body">
        <div className="d8m-detail-card">
          <div className="d8m-detail-banner d8m-card-banner--v0">
            <DynastyArchSvg isBusiness={false} variant={0} />
          </div>
          <div className="d8m-detail-content">
            <div className="d8m-detail-kicker">HUNIAN LOS SANTOS</div>
            <div className="d8m-detail-name">{detail.name}</div>
            <div className="d8m-detail-specs">
              <div className="d8m-spec-row">
                <span className="d8m-spec-k">Kapasitas Stash</span>
                <span className="d8m-spec-v">{detail.stashText}</span>
              </div>
              {detail.rentText && (
                <div className="d8m-spec-row">
                  <span className="d8m-spec-k">Tarif Sewa</span>
                  <span className="d8m-spec-v d8m-spec-v--warm">{detail.rentText}</span>
                </div>
              )}
              {detail.buyText && (
                <div className="d8m-spec-row">
                  <span className="d8m-spec-k">Beli Permanen</span>
                  <span className="d8m-spec-v d8m-spec-v--primary">{detail.buyText}</span>
                </div>
              )}
            </div>
          </div>
        </div>

        <div className="d8m-actions">
          {detail.actions.map((act, idx) => {
            const selected = detail.selectedActionIndex === idx;
            return (
              <div
                key={act.label}
                className={`d8m-action-btn d8m-action-btn--${act.tone} ${selected ? 'd8m-action-btn--selected' : ''}`}
              >
                {act.label}
              </div>
            );
          })}
        </div>
      </div>
    )}
  </div>
);

export const RetailPortalScreenView: React.FC<{ portal: PhoneRetailPortalState }> = ({ portal }) => (
  <>
    <div className="phone-ios-header">
      <span className="phone-ios-title">EvoBiz</span>
      <span className="phone-ios-pill">Portal</span>
    </div>

    <div className="phone-url-bar lg-surface-dark">https://evobiz.ls/toko-saya</div>

    <div className="phone-list-wrap">
      <div className="phone-card-list lg-surface-dark">
        {portal.items.length === 0 ? (
          <div className="phone-empty-stack">
            <div className="phone-empty-title">Belum ada toko aktif.</div>
            <div className="phone-empty-sub">
              Buka Dynasty 8 &rarr; Bisnis Ritel untuk sewa atau beli toko pertama.
            </div>
          </div>
        ) : (
          portal.items.map((item) => {
            const selected = item.index === portal.selectedIndex;
            return (
              <div
                key={`${item.index}-${item.title}`}
                className={`phone-info-row ${selected ? 'phone-info-row--selected' : ''}`}
              >
                <div className="phone-info-top">
                  <span className="phone-info-title">{item.title}</span>
                  {item.badge && (
                    <span className={`phone-chip phone-chip--${item.badgeTone}`}>{item.badge}</span>
                  )}
                </div>
                <div className="phone-info-sub">{item.subLine}</div>
                <div
                  className={`phone-info-bottom ${item.bottomTone === 'success' ? 'phone-info-bottom--success' : ''}`}
                >
                  {item.bottomLine}
                </div>
              </div>
            );
          })
        )}
      </div>
    </div>
  </>
);

export const GangsHubScreenView: React.FC<{ gangs: PhoneGangsHubState }> = ({ gangs }) => (
  <>
    <div className="phone-ios-header">
      <span className="phone-ios-title">TurfNet</span>
      {gangs.gangName && <span className="phone-ios-pill">{gangs.gangName}</span>}
    </div>

    {!gangs.available ? (
      <div className="phone-empty">Modul Gang belum aktif.</div>
    ) : !gangs.hasGang ? (
      <div className="phone-list-wrap">
        <div className="phone-card-list lg-surface-dark">
          {(gangs.rows ?? []).map((row) => {
            const selected = row.index === gangs.selectedIndex;
            return (
              <div
                key={`${row.index}-${row.title}`}
                className={`phone-info-row ${selected ? 'phone-info-row--selected' : ''}`}
              >
                <div className="phone-info-top">
                  <span className="phone-info-title">{row.title}</span>
                  {row.badge && (
                    <span className={`phone-chip phone-chip--${row.tone}`}>{row.badge}</span>
                  )}
                </div>
                <div className="phone-info-sub">{row.subtitle}</div>
              </div>
            );
          })}
        </div>
      </div>
    ) : (
      <>
        <div className="phone-segmented lg-surface-dark">
          <div className={`phone-seg-tab ${gangs.tabIndex === 0 ? 'phone-seg-tab--active' : ''}`}>
            Kelola
          </div>
          <div className={`phone-seg-tab ${gangs.tabIndex === 1 ? 'phone-seg-tab--active' : ''}`}>
            Peta Area
          </div>
        </div>

        {gangs.tabIndex === 1 && gangs.map ? (
          <div className="phone-gang-map-wrap">
            <div className="phone-turf-viewport lg-surface-dark">
              <div className="phone-turf-grid" />
              {gangs.map.zones.map((z, idx) => (
                <div
                  key={idx}
                  className={`phone-turf-zone ${z.selected ? 'phone-turf-zone--selected' : ''}`}
                  style={{
                    left: `${z.x}%`,
                    top: `${z.y}%`,
                    width: `${z.w}%`,
                    height: `${z.h}%`,
                    backgroundColor: z.color,
                  }}
                />
              ))}
              {gangs.map.zones.map((z, idx) =>
                z.marker ? (
                  <span
                    key={`m-${idx}`}
                    className={`phone-turf-marker phone-turf-marker--${z.marker.toLowerCase()}`}
                    style={{ left: `${z.cx}%`, top: `${z.cy}%` }}
                  >
                    {z.marker === 'ATK' ? '' : z.marker}
                  </span>
                ) : null,
              )}
              {gangs.map.playerPos && (
                <span
                  className="phone-turf-player"
                  style={{
                    left: `${gangs.map.playerPos.x}%`,
                    top: `${gangs.map.playerPos.y}%`,
                  }}
                />
              )}
            </div>

            <div className="phone-turf-detail lg-surface-dark">
              <div className="phone-info-top">
                <span className={`phone-info-title ${gangs.map.isHq ? 'phone-title--hq' : ''}`}>
                  {gangs.map.selectedTitle}
                </span>
                <span className="phone-ios-pill">
                  {gangs.map.selectedIdx + 1}/{gangs.map.totalCount}
                </span>
              </div>
              <div className="phone-info-sub">
                {gangs.map.ownerName} &bull; Lv.{gangs.map.level} &bull;{' '}
                {formatCash(gangs.map.incomePerCycle)}/siklus
              </div>
              <div className={`phone-turf-status phone-text--${gangs.map.statusTone}`}>
                {gangs.map.statusLine}
              </div>
              <div className="phone-turf-action">{gangs.map.actionLabel}</div>
            </div>
          </div>
        ) : (
          <div className="phone-list-wrap">
            {gangs.summary && (
              <div className="phone-gang-summary lg-surface">
                <span>{gangs.summary.zonesCount} Zona</span>
                <span className="phone-text--success">
                  {formatCash(gangs.summary.netIncome)}
                </span>
                <span>Heat {gangs.summary.heat}%</span>
                <span>{gangs.summary.modeLabel}</span>
              </div>
            )}
            <div className="phone-card-list lg-surface-dark">
              {(gangs.rows ?? []).map((row) => {
                const selected = row.index === gangs.selectedIndex;
                return (
                  <div
                    key={`${row.index}-${row.title}`}
                    className={`phone-info-row phone-info-row--compact ${selected ? 'phone-info-row--selected' : ''}`}
                  >
                    <div className="phone-info-top">
                      <span className="phone-info-title">{row.title}</span>
                      {row.badge && (
                        <span className={`phone-chip phone-chip--${row.tone}`}>{row.badge}</span>
                      )}
                    </div>
                    <div className="phone-info-sub">{row.subtitle}</div>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </>
    )}
  </>
);

