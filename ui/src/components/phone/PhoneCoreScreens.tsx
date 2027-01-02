import React, { useEffect, useRef } from 'react';
import type {
  PhoneBankState,
  PhoneCallState,
  PhoneComposeState,
  PhoneContactDetailState,
  PhoneContactsState,
  PhoneDetailState,
  PhoneHomeState,
  PhoneInboxState,
  PhoneSettingsState,
} from '../../types/phone';
import { APP_GRADIENTS, formatCash, initialsFrom, avatarGradient, AppIconSvg, resolveGtaWeather, WeatherIconSvg } from './phoneShared';

export const HomeScreenView: React.FC<{
  home: PhoneHomeState;
  clock: string;
  day: string;
  weather: string;
  street: string;
  zone: string;
}> = ({ home, clock, day, weather, street, zone }) => {
  const gridApps = [
    { index: 3, id: 'property', label: 'Dynasty 8', badge: 0 },
    { index: 5, id: 'retail', label: 'EvoBiz', badge: 0 },
    { index: 6, id: 'gangs', label: 'TurfNet', badge: 0 },
  ];

  const dockApps = [
    { index: 0, id: 'messages', label: 'Pesan', badge: home.badges.messages },
    { index: 4, id: 'contacts', label: 'Kontak', badge: 0 },
    { index: 1, id: 'bank', label: 'Maze Bank', badge: 0 },
    { index: 2, id: 'settings', label: 'Pengaturan', badge: 0 },
  ];

  const wx = resolveGtaWeather(weather, clock);

  return (
    <div className="phone-home">
      <div className={`phone-glass-widget phone-glass-widget--wx-${wx.icon} lg-surface`}>
        <div className="phone-wx-left">
          <span className="phone-wx-city">Los Santos</span>
          <span className="phone-wx-temp">{wx.tempC}&deg;</span>
        </div>
        <div className="phone-wx-right">
          <WeatherIconSvg kind={wx.icon} color={wx.color} />
          <span className="phone-wx-cond">{wx.label}</span>
          <span className="phone-wx-day">{day}</span>
        </div>
      </div>

      <div className="phone-location-card lg-surface">
        <span className="phone-loc-pin" aria-hidden="true">
          <svg
            width="15"
            height="15"
            viewBox="0 0 24 24"
            fill="none"
            stroke="#38bdf8"
            strokeWidth="2.1"
            strokeLinecap="round"
            strokeLinejoin="round"
          >
            <path d="M12 21s-6-5.3-6-10a6 6 0 1 1 12 0c0 4.7-6 10-6 10z" fill="#38bdf8" fillOpacity="0.18" />
            <circle cx="12" cy="11" r="2.2" fill="#38bdf8" />
          </svg>
        </span>
        <div className="phone-loc-text">
          <span className="phone-loc-street">{street}</span>
          <span className="phone-loc-zone">{zone} &bull; San Andreas</span>
        </div>
        <span className="phone-loc-badge">GPS</span>
      </div>

      <div className="phone-app-grid">
        {gridApps.map((app) => {
          const selected = home.selectedIndex === app.index;
          return (
            <div
              key={app.id}
              className={`phone-app-tile ${selected ? 'phone-app-tile--selected' : ''}`}
              style={{ '--tile-grad': APP_GRADIENTS[app.id] } as React.CSSProperties}
            >
              <div className="phone-app-iconbox">
                <AppIconSvg id={app.id} />
                {app.badge > 0 && (
                  <span className="phone-app-badge">{app.badge > 9 ? '9+' : app.badge}</span>
                )}
              </div>
              <span className="phone-app-label">{app.label}</span>
            </div>
          );
        })}
      </div>

      <div className="phone-ios-dock lg-surface">
        {dockApps.map((app) => {
          const selected = home.selectedIndex === app.index;
          return (
            <div
              key={app.id}
              className={`phone-ios-dock-item ${selected ? 'phone-ios-dock-item--selected' : ''}`}
              style={{ '--tile-grad': APP_GRADIENTS[app.id] } as React.CSSProperties}
              title={app.label}
            >
              <div className="phone-ios-dock-iconbox">
                <AppIconSvg id={app.id} />
                {app.badge > 0 && (
                  <span className="phone-app-badge">{app.badge > 9 ? '9+' : app.badge}</span>
                )}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
};

export const InboxScreenView: React.FC<{ inbox: PhoneInboxState; unreadCount: number }> = ({
  inbox,
  unreadCount,
}) => {
  const tag =
    unreadCount > 0
      ? `${unreadCount} Baru`
      : inbox.totalCount > 0
        ? `${inbox.totalCount} Chat`
        : '';

  return (
    <>
      <div className="phone-ios-header">
        <span className="phone-ios-title">Pesan</span>
        {tag && <span className="phone-ios-pill">{tag}</span>}
      </div>
      <div className="phone-inbox-wrap">
        <div className="phone-inbox-card lg-surface-dark">
          {inbox.threads.length === 0 ? (
            <div className="phone-empty">Belum ada pesan masuk.</div>
          ) : (
            inbox.threads.map((t) => {
              const selected = t.index === inbox.selectedIndex;
              const unread = t.unreadCount > 0;
              return (
                <div
                  key={`${t.index}-${t.displayName}`}
                  className={`phone-thread-row ${selected ? 'phone-thread-row--selected' : ''} ${unread ? 'phone-thread-row--unread' : ''}`}
                >
                  <div
                    className="phone-avatar"
                    style={{ background: avatarGradient(t.displayName, t.isContact) }}
                  >
                    {t.initials}
                    {unread && <span className="phone-unread-dot" />}
                  </div>
                  <div className="phone-thread-main">
                    <div className="phone-thread-top">
                      <span className="phone-thread-name">{t.displayName}</span>
                      <span className="phone-thread-time">{t.timestamp} &rsaquo;</span>
                    </div>
                    <div className="phone-thread-bottom">
                      <span className="phone-thread-preview">{t.preview}</span>
                      {unread ? (
                        <span className="phone-unread-pill">{t.unreadCount > 9 ? '9+' : t.unreadCount}</span>
                      ) : t.hasWaypoint ? (
                        <span className="phone-gps-pill">GPS</span>
                      ) : null}
                    </div>
                  </div>
                </div>
              );
            })
          )}
        </div>
      </div>
    </>
  );
};

export const MessageDetailView: React.FC<{ detail: PhoneDetailState }> = ({ detail }) => (
  <>
    <div className="phone-chat-header lg-surface">
      <div
        className="phone-avatar"
        style={{ background: avatarGradient(detail.title, detail.canReply) }}
      >
        {initialsFrom(detail.title)}
      </div>
      <div className="phone-chat-header-info">
        <div className="phone-chat-header-name">{detail.title}</div>
        {detail.tag && <div className="phone-chat-header-sub">{detail.tag}</div>}
      </div>
    </div>

    {!detail.found ? (
      <div className="phone-empty">Pesan tidak ditemukan.</div>
    ) : (
      <div className="phone-detail">
        <div className="phone-chat-list lg-surface-dark">
          {detail.messages.map((m) => (
            <div
              key={m.id}
              className={`phone-bubble ${m.outgoing ? 'phone-bubble--out' : 'phone-bubble--in'}`}
            >
              <div>{m.body}</div>
              {m.timestamp && <div className="phone-bubble-time">{m.timestamp}</div>}
            </div>
          ))}
        </div>

        {detail.hasWaypoint && (
          <div className="phone-waypoint-card">
            <div className="phone-waypoint-pin">
              <AppIconSvg id="pin" size={16} />
            </div>
            <div className="phone-waypoint-info">
              <div className="phone-waypoint-kicker">LOKASI GPS</div>
              <div className="phone-waypoint-label">{detail.waypointLabel}</div>
            </div>
            <span className="phone-waypoint-key">ENTER</span>
          </div>
        )}

        {detail.canReply && (
          <div className="phone-input-pill lg-surface">
            <div className="phone-input-text">
              {detail.inputBuffer.length === 0 ? (
                <>
                  <span className="phone-caret phone-caret--leading" />
                  <span className="phone-input-placeholder">Ketik pesan...</span>
                </>
              ) : (
                <>
                  {detail.inputBuffer}
                  <span className="phone-caret" />
                </>
              )}
            </div>
            <span className="phone-send-orb">
              <AppIconSvg id="send" size={13} />
            </span>
          </div>
        )}
      </div>
    )}
  </>
);

export const SmsComposeView: React.FC<{ compose: PhoneComposeState }> = ({ compose }) => (
  <>
    <div className="phone-ios-header">
      <span className="phone-ios-title">Pesan Baru</span>
      {compose.targetNumber && <span className="phone-ios-pill">{compose.targetNumber}</span>}
    </div>
    <div className="phone-compose">
      <div className="phone-compose-to lg-surface">
        <span className="phone-compose-to-label">Kepada:</span>
        <span className="phone-compose-to-pill">{compose.targetName}</span>
      </div>

      {compose.latestMessage && (
        <div className="phone-compose-prev lg-surface-dark">
          <div className="phone-compose-prev-meta">
            {compose.latestMessage.sender} &bull; {compose.latestMessage.timestamp}
          </div>
          <div className="phone-compose-prev-body">{compose.latestMessage.body}</div>
        </div>
      )}

      <div className="phone-compose-editor lg-surface">
        <div className="phone-input-text">
          {compose.inputBuffer.length === 0 ? (
            <>
              <span className="phone-caret phone-caret--leading" />
              <span className="phone-input-placeholder">Tulis pesan singkat...</span>
            </>
          ) : (
            <>
              {compose.inputBuffer}
              <span className="phone-caret" />
            </>
          )}
        </div>
        <span className="phone-input-count">
          {compose.inputBuffer.length}/{compose.maxInputLength}
        </span>
      </div>
    </div>
  </>
);

type BankTxCategory = 'turf' | 'shop' | 'property' | 'in' | 'out';

const UPPER_TOKENS = new Set(['ltd', 'ls', 'lsc', 'bc', 'mc', 'pd', 'atm', 'vip', 'gps', 'fib', 'iaa']);

function formatTxDetail(raw: string): string {
  const trimmed = raw.trim();
  if (!trimmed.includes('_')) return trimmed;
  return trimmed
    .split('_')
    .filter(Boolean)
    .map((part) => {
      const lower = part.toLowerCase();
      if (UPPER_TOKENS.has(lower)) return lower.toUpperCase();
      return lower.charAt(0).toUpperCase() + lower.slice(1);
    })
    .join(' ');
}

function parseBankTxTitle(raw: string): { title: string; detail: string | null } {
  const match = raw.match(/^(.*?)\s*\(([^)]+)\)\s*$/);
  if (match && match[1].trim().length > 0) {
    return { title: match[1].trim(), detail: formatTxDetail(match[2]) };
  }
  return { title: raw.trim(), detail: null };
}

function getBankTxCategory(rawTitle: string, positive: boolean): BankTxCategory {
  if (/turf|geng|gang|wilayah/i.test(rawTitle)) return 'turf';
  if (/kasir|toko|gaji|bisnis|restok|suplai|shift|evobiz|ltd|24\/7/i.test(rawTitle)) return 'shop';
  if (/properti|apartemen|apartment|rumah|sewa|dynasty|garasi|penthouse|unit/i.test(rawTitle)) return 'property';
  return positive ? 'in' : 'out';
}

const BankTxIconSvg: React.FC<{ category: BankTxCategory }> = ({ category }) => {
  switch (category) {
    case 'turf':
      return (
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
          <path d="M12 3l7 3v5c0 4.6-2.9 8.4-7 10-4.1-1.6-7-5.4-7-10V6l7-3z" />
          <path d="M9.5 12.2l1.8 1.8 3.6-3.8" />
        </svg>
      );
    case 'shop':
      return (
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 9l1.5-5h15L21 9" />
          <path d="M3 9a3 3 0 0 0 6 0 3 3 0 0 0 6 0 3 3 0 0 0 6 0" />
          <path d="M5 12v8h14v-8" />
        </svg>
      );
    case 'property':
      return (
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 10.5L12 3l9 7.5" />
          <path d="M5.5 9.5V20h13V9.5" />
          <path d="M10 20v-5.5h4V20" />
        </svg>
      );
    case 'in':
      return (
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M17 7L7 17" />
          <path d="M15 17H7V9" />
        </svg>
      );
    default:
      return (
        <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M7 17L17 7" />
          <path d="M9 7h8v8" />
        </svg>
      );
  }
};

export const BankScreenView: React.FC<{
  bank: PhoneBankState;
  bankBalance: number;
  cashBalance: number;
}> = ({ bank, bankBalance, cashBalance }) => {
  const totalCount = Math.max(bank.totalCount, bank.transactions.length);
  const visibleRows = Math.max(1, bank.visibleRows || 6);
  const canScroll = totalCount > visibleRows && bank.transactions.length > 0;
  const maxScroll = Math.max(1, totalCount - visibleRows);
  const clampedOffset = Math.max(0, Math.min(bank.scrollOffset, maxScroll));
  const thumbHeightPct = canScroll ? Math.max(18, (visibleRows / totalCount) * 100) : 100;
  const thumbTopPct = canScroll ? (clampedOffset / maxScroll) * (100 - thumbHeightPct) : 0;
  const rangeStart = clampedOffset + 1;
  const rangeEnd = Math.min(totalCount, clampedOffset + bank.transactions.length);

  return (
    <>
      <div className="phone-ios-header">
        <span className="phone-ios-title">Dompet</span>
        <span className="phone-ios-pill">Maze Bank</span>
      </div>
      <div className="phone-bank">
        <div className="phone-wallet-card">
          <div className="phone-wallet-card-top">
            <span className="phone-bank-label">KARTU MAZE BANK</span>
            <span className="phone-card-chip" />
          </div>
          <div className="phone-bank-amount">{formatCash(bankBalance)}</div>
          <div className="phone-bank-cashsub">Tunai di dompet &bull; {formatCash(cashBalance)}</div>
        </div>

        <div className="phone-section-row">
          <span className="phone-section-label">Transaksi Terbaru</span>
          {canScroll && (
            <span className="phone-section-count">
              {rangeStart}&ndash;{rangeEnd} / {totalCount}
            </span>
          )}
        </div>
        <div className={`phone-tx-card lg-surface-dark ${canScroll ? 'phone-tx-card--scrollable' : ''}`}>
          {bank.transactions.length === 0 ? (
            <div className="phone-empty">Belum ada transaksi tercatat.</div>
          ) : (
            <div className={`phone-tx-list ${bank.transactions.length >= visibleRows ? 'phone-tx-list--full' : ''}`}>
              {bank.transactions.map((tx) => {
                const positive = tx.delta >= 0;
                const { title, detail } = parseBankTxTitle(tx.title);
                const category = getBankTxCategory(tx.title, positive);
                return (
                  <div key={tx.id} className="phone-tx-row">
                    <span className={`phone-tx-orb phone-tx-orb--${category}`}>
                      <BankTxIconSvg category={category} />
                    </span>
                    <div className="phone-tx-info">
                      <div className="phone-tx-title">{title}</div>
                      <div className="phone-tx-meta">
                        {detail && (
                          <>
                            <span className="phone-tx-detail">{detail}</span>
                            <span className="phone-tx-dot">&bull;</span>
                          </>
                        )}
                        <span className="phone-tx-time">{tx.timestamp}</span>
                      </div>
                    </div>
                    <span className={`phone-tx-delta ${positive ? 'phone-tx-delta--pos' : 'phone-tx-delta--neg'}`}>
                      {positive ? '+' : '-'}
                      {formatCash(Math.abs(tx.delta))}
                    </span>
                  </div>
                );
              })}
            </div>
          )}
          {canScroll && (
            <div className="phone-tx-scrollbar" aria-hidden="true">
              <div
                className="phone-tx-scrollbar-thumb"
                style={{
                  height: `${thumbHeightPct.toFixed(1)}%`,
                  top: `${thumbTopPct.toFixed(1)}%`,
                }}
              />
            </div>
          )}
        </div>
      </div>
    </>
  );
};

export const SettingsScreenView: React.FC<{ settings: PhoneSettingsState }> = ({ settings }) => (
  <>
    <div className="phone-ios-header">
      <span className="phone-ios-title">Pengaturan</span>
      <span className="phone-ios-pill">EvoV OS</span>
    </div>
    <div className="phone-settings">
      <div className="phone-settings-group lg-surface-dark">
        <div
          className={`phone-setting-row ${settings.selectedIndex === 0 ? 'phone-setting-row--selected' : ''}`}
        >
          <span
            className="phone-setting-icon"
            style={{ background: 'linear-gradient(145deg, #f43f5e, #e11d48)' }}
          >
            <AppIconSvg id="bell" size={15} />
          </span>
          <div className="phone-setting-text">
            <div className="phone-setting-title">Mode Senyap</div>
            <div className="phone-setting-sub">Matikan suara notifikasi SMS</div>
          </div>
          <span className={`ios-switch ${settings.silentMode ? 'ios-switch--on' : ''}`}>
            <span className="ios-switch-knob" />
          </span>
        </div>

        <div
          className={`phone-setting-row ${settings.selectedIndex === 1 ? 'phone-setting-row--selected' : ''}`}
        >
          <span
            className="phone-setting-icon"
            style={{ background: 'linear-gradient(145deg, #fb923c, #f97316)' }}
          >
            <AppIconSvg id="plane" size={15} />
          </span>
          <div className="phone-setting-text">
            <div className="phone-setting-title">Mode Pesawat</div>
            <div className="phone-setting-sub">Tahan banner &amp; suara masuk</div>
          </div>
          <span className={`ios-switch ${settings.airplaneMode ? 'ios-switch--airplane' : ''}`}>
            <span className="ios-switch-knob" />
          </span>
        </div>
      </div>

      <div className="phone-settings-group lg-surface-dark">
        <div
          className={`phone-setting-row ${settings.selectedIndex === 2 ? 'phone-setting-row--selected' : ''}`}
        >
          <span
            className="phone-setting-icon"
            style={{ background: 'linear-gradient(145deg, #38bdf8, #0284c7)' }}
          >
            <AppIconSvg id="palette" size={15} />
          </span>
          <div className="phone-setting-text">
            <div className="phone-setting-title">Wallpaper</div>
            <div className="phone-setting-sub">Tema liquid glass layar</div>
          </div>
          <span className="phone-setting-val">{settings.wallpaperName} &rsaquo;</span>
        </div>

        <div
          className={`phone-setting-row ${settings.selectedIndex === 3 ? 'phone-setting-row--selected' : ''}`}
        >
          <span
            className="phone-setting-icon"
            style={{ background: 'linear-gradient(145deg, #a78bfa, #7c3aed)' }}
          >
            <AppIconSvg id="music" size={15} />
          </span>
          <div className="phone-setting-text">
            <div className="phone-setting-title">Nada Notifikasi</div>
            <div className="phone-setting-sub">Preview langsung saat diubah</div>
          </div>
          <span className="phone-setting-val">{settings.toneName} &rsaquo;</span>
        </div>
      </div>
    </div>
  </>
);

export const ContactsScreenView: React.FC<{ contacts: PhoneContactsState }> = ({ contacts }) => (
  <>
    <div className="phone-ios-header">
      <span className="phone-ios-title">Kontak</span>
      <span className="phone-ios-pill">{contacts.totalCount} tersimpan</span>
    </div>
    <div className="phone-list-wrap">
      <div className="phone-inbox-card lg-surface-dark">
        {contacts.items.length === 0 ? (
          <div className="phone-empty-stack">
            <div className="phone-empty-title">Belum ada kontak NPC.</div>
            <div className="phone-empty-sub">Ajak akrab NPC [E] lalu pilih Simpan Kontak.</div>
          </div>
        ) : (
          contacts.items.map((c) => {
            const selected = c.index === contacts.selectedIndex;
            const trustSign = c.trustScore > 0 ? '+' : '';
            const relTag = c.relationshipStage === 2 ? 'PACAR' : c.relationshipStage === 1 ? 'PDKT' : '';
            const statsText =
              c.affectionScore > 0
                ? `T:${trustSign}${c.trustScore} A:${c.affectionScore}`
                : `T:${trustSign}${c.trustScore}`;
            const subLine = c.memorySummary ? c.memorySummary : `Telp: ${c.phoneNumber}`;

            return (
              <div
                key={`${c.index}-${c.phoneNumber}`}
                className={`phone-thread-row ${selected ? 'phone-thread-row--selected' : ''}`}
              >
                <div
                  className="phone-avatar"
                  style={{ background: avatarGradient(c.name, c.relationshipStage === 0) }}
                >
                  {initialsFrom(c.name)}
                </div>
                <div className="phone-thread-main">
                  <div className="phone-thread-top">
                    <span className={`phone-thread-name ${c.relationshipStage === 2 ? 'phone-name--partner' : ''}`}>
                      {c.name}
                    </span>
                    <span
                      className={`phone-chip phone-chip--${c.relationshipStage === 2 ? 'danger' : c.trustScore >= 15 ? 'success' : 'muted'}`}
                    >
                      {statsText}
                    </span>
                  </div>
                  <div className="phone-thread-bottom">
                    <span className="phone-thread-preview">
                      {c.occupation} &bull; {subLine}
                    </span>
                    {relTag && (
                      <span className={`phone-chip phone-chip--${c.relationshipStage === 2 ? 'danger' : 'accent'}`}>
                        {relTag}
                      </span>
                    )}
                  </div>
                </div>
              </div>
            );
          })
        )}
      </div>
    </div>
  </>
);

export const ContactDetailScreenView: React.FC<{ detail: PhoneContactDetailState }> = ({ detail }) => {
  const trustSign = detail.trustScore > 0 ? '+' : '';
  const relLabel = detail.relationshipStage === 2 ? 'Pacar' : detail.relationshipStage === 1 ? 'PDKT' : 'Kenalan';
  const relTone = detail.relationshipStage === 2 ? 'danger' : detail.relationshipStage === 1 ? 'accent' : 'muted';

  return (
    <>
      <div className="phone-ios-header">
        <span className="phone-cd-back">&lsaquo; Kontak</span>
        <span className={`phone-chip phone-chip--${relTone}`}>{relLabel}</span>
      </div>
      <div className="phone-cd-wrap">
        <div className="phone-cd-hero">
          <div
            className="phone-cd-avatar"
            style={{ background: avatarGradient(detail.name, detail.relationshipStage === 0) }}
          >
            {initialsFrom(detail.name)}
          </div>
          <div className={`phone-cd-name ${detail.relationshipStage === 2 ? 'phone-name--partner' : ''}`}>
            {detail.name}
          </div>
          <div className="phone-cd-occ">{detail.occupation}</div>
        </div>

        <div className="phone-cd-actions">
          <div
            className={`phone-cd-action lg-surface-dark ${detail.selectedActionIndex === 0 ? 'phone-cd-action--selected phone-cd-action--call' : ''}`}
          >
            <span className="phone-cd-action-ico phone-cd-action-ico--call">
              <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                <path d="M22 16.92v3a2 2 0 0 1-2.18 2 19.79 19.79 0 0 1-8.63-3.07 19.5 19.5 0 0 1-6-6 19.79 19.79 0 0 1-3.07-8.67A2 2 0 0 1 4.11 2h3a2 2 0 0 1 2 1.72c.12.96.36 1.9.7 2.81a2 2 0 0 1-.45 2.11L8.09 9.91a16 16 0 0 0 6 6l1.27-1.27a2 2 0 0 1 2.11-.45c.91.34 1.85.58 2.81.7A2 2 0 0 1 22 16.92z" />
              </svg>
            </span>
            <span className="phone-cd-action-label">Telepon</span>
          </div>

          <div
            className={`phone-cd-action lg-surface-dark ${detail.selectedActionIndex === 1 ? 'phone-cd-action--selected phone-cd-action--msg' : ''}`}
          >
            <span className="phone-cd-action-ico phone-cd-action-ico--msg">
              <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                <path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z" />
              </svg>
            </span>
            <span className="phone-cd-action-label">Pesan</span>
          </div>
        </div>

        <div className="phone-cd-card lg-surface-dark">
          <div className="phone-cd-row">
            <span className="phone-cd-row-label">Nomor Telepon</span>
            <span className="phone-cd-row-val phone-cd-row-val--num">{detail.phoneNumber}</span>
          </div>
          <div className="phone-cd-row">
            <span className="phone-cd-row-label">Kedekatan</span>
            <span className="phone-cd-row-val">
              Trust {trustSign}{detail.trustScore}
              {detail.affectionScore > 0 ? ` • Afeksi ${detail.affectionScore}` : ''}
            </span>
          </div>
          {detail.memorySummary && (
            <div className="phone-cd-row phone-cd-row--note">
              <span className="phone-cd-row-label">Catatan</span>
              <span className="phone-cd-row-note">{detail.memorySummary}</span>
            </div>
          )}
        </div>
      </div>
    </>
  );
};

export const ActiveCallScreenView: React.FC<{ call: PhoneCallState }> = ({ call }) => {
  const phaseTone =
    call.phase === 'connected'
      ? 'success'
      : call.phase === 'ringing'
        ? 'warning'
        : call.phase === 'busy'
          ? 'danger'
          : 'muted';

  const callActions = [
    {
      label: call.meetRequested ? 'Ajak Ketemu (Sedang OTW)' : 'Ajak Ketemu di Sini',
      tone: 'success',
    },
    { label: 'Ketik Obrolan Telepon', tone: 'cyan' },
    { label: 'Tutup Telepon', tone: 'danger' },
  ];

  return (
    <div className="phone-call">
      <div className="phone-call-hero lg-surface">
        <div
          className="phone-call-avatar"
          style={{ background: avatarGradient(call.contactName, true) }}
        >
          {initialsFrom(call.contactName)}
        </div>
        <div className="phone-call-name">{call.contactName}</div>
        <div className="phone-call-sub">
          {call.occupation} &bull; {call.phoneNumber}
        </div>
        <span className={`phone-chip phone-chip--${phaseTone} phone-call-status`}>
          {call.statusText}
        </span>
      </div>

      <div className="phone-call-transcript lg-surface-dark">
        {call.lastPlayerLine && (
          <div className="phone-call-you">Kamu: {call.lastPlayerLine}</div>
        )}
        <div className={`phone-call-npc ${call.waitingAi ? 'phone-call-npc--waiting' : ''}`}>
          {call.npcLine}
        </div>
      </div>

      <div className="phone-call-actions">
        {call.phase === 'connected' ? (
          call.isTyping ? (
            <div className="phone-call-input lg-surface">
              <div className="phone-call-input-label">KATAKAN DI TELEPON</div>
              <div className="phone-input-text">
                {call.inputBuffer.length === 0 ? (
                  <>
                    <span className="phone-caret phone-caret--leading" />
                    <span className="phone-input-placeholder">Ketik ucapan...</span>
                  </>
                ) : (
                  <>
                    {call.inputBuffer}
                    <span className="phone-caret" />
                  </>
                )}
              </div>
              <span className="phone-input-count">
                {call.inputBuffer.length}/{call.maxInputLength}
              </span>
            </div>
          ) : (
            callActions.map((act, idx) => (
              <div
                key={act.label}
                className={`phone-action-btn phone-action-btn--${act.tone} ${call.actionIndex === idx ? 'phone-action-btn--selected' : ''}`}
              >
                {act.label}
              </div>
            ))
          )
        ) : (
          <div className="phone-action-btn phone-action-btn--cyan phone-action-btn--selected">
            Kembali ke Kontak
          </div>
        )}
      </div>
    </div>
  );
};

