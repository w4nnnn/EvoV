import React, { useEffect, useRef } from 'react';
import type {
  OverlayPhoneState,
  PhoneAccentTone,
  PhoneBankState,
  PhoneCallState,
  PhoneComposeState,
  PhoneContactDetailState,
  PhoneContactsState,
  PhoneDetailState,
  PhoneGangsHubState,
  PhoneHomeState,
  PhoneInboxState,
  PhonePropertyDetailState,
  PhonePropertyListState,
  PhoneRetailPortalState,
  PhoneSettingsState,
} from '../types/phone';

interface PhoneOverlayProps {
  phone: OverlayPhoneState | null;
  onSendCommand?: (cmd: Record<string, unknown>) => void;
}

const ACCENT_HEX: Record<PhoneAccentTone, string> = {
  pink: '#34d399',
  success: '#30d158',
  warning: '#ff9f0a',
  matcha: '#38bdf8',
  cyan: '#5ac8fa',
  danger: '#ff453a',
  slate: '#94a3b8',
};

const APP_GRADIENTS: Record<string, string> = {
  messages: 'linear-gradient(155deg, #4ade80 0%, #16a34a 100%)',
  bank: 'linear-gradient(155deg, #34d399 0%, #0f766e 100%)',
  settings: 'linear-gradient(155deg, #94a3b8 0%, #475569 100%)',
  property: 'linear-gradient(155deg, #38bdf8 0%, #2563eb 100%)',
  contacts: 'linear-gradient(155deg, #38bdf8 0%, #0284c7 100%)',
  retail: 'linear-gradient(155deg, #818cf8 0%, #4f46e5 100%)',
  gangs: 'linear-gradient(155deg, #fb7185 0%, #e11d48 100%)',
};

function formatCash(amount: number): string {
  const safe = Math.max(0, Math.round(amount || 0));
  return '$' + safe.toLocaleString('en-US');
}

function initialsFrom(name: string): string {
  const parts = (name || 'U').trim().split(/\s+/).filter(Boolean);
  if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase();
  return (parts[0] || 'U').slice(0, 2).toUpperCase();
}

const AVATAR_GRADIENTS = [
  'linear-gradient(145deg, #38bdf8, #0284c7)',
  'linear-gradient(145deg, #a78bfa, #6d28d9)',
  'linear-gradient(145deg, #34d399, #059669)',
  'linear-gradient(145deg, #fbbf24, #d97706)',
  'linear-gradient(145deg, #fb7185, #e11d48)',
  'linear-gradient(145deg, #818cf8, #4f46e5)',
];

function avatarGradient(name: string, isContact?: boolean): string {
  if (isContact) return AVATAR_GRADIENTS[0];
  let hash = 0;
  for (let i = 0; i < name.length; i++) {
    hash = (hash * 31 + name.charCodeAt(i)) | 0;
  }
  return AVATAR_GRADIENTS[Math.abs(hash) % AVATAR_GRADIENTS.length];
}

const AppIconSvg: React.FC<{ id: string; size?: number }> = ({ id, size }) => {
  const common = {
    className: size ? undefined : 'phone-app-svg',
    width: size,
    height: size,
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 2,
    strokeLinecap: 'round' as const,
    strokeLinejoin: 'round' as const,
  };

  switch (id) {
    case 'messages':
      return (
        <svg {...common}>
          <path d="M21 11.5a8.5 8.5 0 0 1-8.5 8.5 8.4 8.4 0 0 1-3.8-.9L3 21l1.9-5.7A8.4 8.4 0 0 1 4 11.5 8.5 8.5 0 0 1 12.5 3 8.5 8.5 0 0 1 21 11.5Z" />
        </svg>
      );
    case 'bank':
      return (
        <svg {...common}>
          <rect x="2.5" y="5.5" width="19" height="13" rx="3" />
          <path d="M2.5 10h19M6.5 14.5h4" />
        </svg>
      );
    case 'settings':
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="3" />
          <path d="M19.4 15a1.6 1.6 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.6 1.6 0 0 0-1.8-.3 1.6 1.6 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.6 1.6 0 0 0-1-1.5 1.6 1.6 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.6 1.6 0 0 0 .3-1.8 1.6 1.6 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.6 1.6 0 0 0 1.5-1 1.6 1.6 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.6 1.6 0 0 0 1.8.3h.1a1.6 1.6 0 0 0 .9-1.5V3a2 2 0 1 1 4 0v.1a1.6 1.6 0 0 0 1 1.5 1.6 1.6 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.6 1.6 0 0 0-.3 1.8v.1a1.6 1.6 0 0 0 1.5.9H21a2 2 0 1 1 0 4h-.1a1.6 1.6 0 0 0-1.5 1Z" />
        </svg>
      );
    case 'property':
    case 'dynasty':
      return (
        <svg {...common}>
          <path d="M3 10.5 12 3l9 7.5" />
          <path d="M5 9.5V20h14V9.5" />
          <path d="M9.5 20v-6h5v6" />
        </svg>
      );
    case 'contacts':
      return (
        <svg {...common}>
          <circle cx="12" cy="8" r="4" />
          <path d="M4 20a8 8 0 0 1 16 0" />
        </svg>
      );
    case 'retail':
      return (
        <svg {...common}>
          <path d="M3 9h18l-1.5-5h-15L3 9Z" />
          <path d="M5 9v11h14V9" />
          <path d="M9.5 20v-5h5v5" />
        </svg>
      );
    case 'pin':
      return (
        <svg {...common}>
          <path d="M12 21s-6-5.6-6-10a6 6 0 1 1 12 0c0 4.4-6 10-6 10Z" />
          <circle cx="12" cy="11" r="2.2" />
        </svg>
      );
    case 'send':
      return (
        <svg {...common}>
          <path d="M12 19V5M6 11l6-6 6 6" />
        </svg>
      );
    case 'bell':
      return (
        <svg {...common}>
          <path d="M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9M13.7 21a2 2 0 0 1-3.4 0" />
        </svg>
      );
    case 'plane':
      return (
        <svg {...common}>
          <path d="M17.8 19.2 16 11l3.5-3.5C21 6 21.5 4 21 3c-1-.5-3 0-4.5 1.5L13 8 4.8 6.2c-.5-.1-.9.1-1.1.5l-.3.5c-.2.5-.1 1 .3 1.3L9 12l-2 3H4l-1 1 3 2 2 3 1-1v-3l3-2 3.5 5.3c.3.4.8.5 1.3.3l.5-.2c.4-.3.6-.7.5-1.2Z" />
        </svg>
      );
    case 'palette':
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="9" />
          <circle cx="9.5" cy="9.5" r="1" />
          <circle cx="14.5" cy="9.5" r="1" />
          <circle cx="15.5" cy="14" r="1" />
        </svg>
      );
    case 'music':
      return (
        <svg {...common}>
          <path d="M9 18V5l12-2v13" />
          <circle cx="6" cy="18" r="3" />
          <circle cx="18" cy="16" r="3" />
        </svg>
      );
    default:
      return (
        <svg {...common}>
          <path d="M12 2 4 6v6c0 5 3.4 8.7 8 10 4.6-1.3 8-5 8-10V6l-8-4Z" />
          <path d="m9 12 2 2 4-4" />
        </svg>
      );
  }
};

type WeatherIconKind = 'sun' | 'moon' | 'cloud' | 'rain' | 'thunder' | 'fog' | 'snow';

const resolveGtaWeather = (
  rawWeather: string | undefined,
  clock: string,
): { label: string; tempC: number; icon: WeatherIconKind; color: string } => {
  const hourMatch = /^(\d{1,2}):/.exec(clock);
  const hour = hourMatch ? Number(hourMatch[1]) : 12;
  const isNight = hour < 6 || hour >= 19;
  const key = (rawWeather ?? 'Clear').trim().toLowerCase();

  switch (key) {
    case 'extrasunny':
      return {
        label: isNight ? 'Cerah Malam' : 'Terik',
        tempC: isNight ? 22 : 31,
        icon: isNight ? 'moon' : 'sun',
        color: isNight ? '#c4b5fd' : '#fbbf24',
      };
    case 'clear':
    case 'neutral':
      return {
        label: isNight ? 'Cerah Malam' : 'Cerah',
        tempC: isNight ? 20 : 28,
        icon: isNight ? 'moon' : 'sun',
        color: isNight ? '#c4b5fd' : '#fcd34d',
      };
    case 'clouds':
      return {
        label: 'Berawan',
        tempC: isNight ? 18 : 25,
        icon: 'cloud',
        color: '#cbd5e1',
      };
    case 'overcast':
      return {
        label: 'Mendung',
        tempC: isNight ? 17 : 23,
        icon: 'cloud',
        color: '#94a3b8',
      };
    case 'smog':
    case 'foggy':
      return {
        label: key === 'smog' ? 'Berasap' : 'Berkabut',
        tempC: isNight ? 16 : 22,
        icon: 'fog',
        color: '#cbd5e1',
      };
    case 'clearing':
      return {
        label: 'Gerimis',
        tempC: isNight ? 17 : 21,
        icon: 'rain',
        color: '#7dd3fc',
      };
    case 'raining':
      return {
        label: 'Hujan',
        tempC: isNight ? 16 : 20,
        icon: 'rain',
        color: '#38bdf8',
      };
    case 'thunderstorm':
    case 'halloween':
      return {
        label: 'Badai Petir',
        tempC: isNight ? 15 : 18,
        icon: 'thunder',
        color: '#facc15',
      };
    case 'snowing':
    case 'snowlight':
    case 'christmas':
    case 'blizzard':
      return {
        label: key === 'blizzard' ? 'Badai Salju' : 'Bersalju',
        tempC: key === 'blizzard' ? -3 : 1,
        icon: 'snow',
        color: '#e0f2fe',
      };
    default:
      return {
        label: isNight ? 'Cerah Malam' : 'Cerah',
        tempC: isNight ? 20 : 27,
        icon: isNight ? 'moon' : 'sun',
        color: isNight ? '#c4b5fd' : '#fcd34d',
      };
  }
};

const WeatherIconSvg: React.FC<{ kind: WeatherIconKind; color: string }> = ({ kind, color }) => {
  const base = {
    width: 28,
    height: 28,
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: color,
    strokeWidth: 1.9,
    strokeLinecap: 'round' as const,
    strokeLinejoin: 'round' as const,
    className: 'phone-weather-svg',
  };
  switch (kind) {
    case 'sun':
      return (
        <svg {...base}>
          <circle cx="12" cy="12" r="4.2" fill={color} fillOpacity="0.22" />
          <path d="M12 2.5v2.2M12 19.3v2.2M4.9 4.9l1.6 1.6M17.5 17.5l1.6 1.6M2.5 12h2.2M19.3 12h2.2M4.9 19.1l1.6-1.6M17.5 6.5l1.6-1.6" />
        </svg>
      );
    case 'moon':
      return (
        <svg {...base}>
          <path d="M20 14.5A8 8 0 1 1 9.5 4a6.4 6.4 0 0 0 10.5 10.5z" fill={color} fillOpacity="0.2" />
        </svg>
      );
    case 'rain':
      return (
        <svg {...base}>
          <path d="M6.5 15.5h11a4 4 0 0 0 .6-7.95A5.5 5.5 0 0 0 7.4 6.8 3.8 3.8 0 0 0 6.5 15.5z" fill={color} fillOpacity="0.16" />
          <path d="M8.5 18.5l-1 2.5M12.5 18.5l-1 2.5M16.5 18.5l-1 2.5" />
        </svg>
      );
    case 'thunder':
      return (
        <svg {...base}>
          <path d="M6.5 14.5h11a4 4 0 0 0 .6-7.95A5.5 5.5 0 0 0 7.4 5.8 3.8 3.8 0 0 0 6.5 14.5z" stroke="#cbd5e1" fill="#cbd5e1" fillOpacity="0.16" />
          <path d="M13 13l-2.5 4.5h3L11.5 22" stroke={color} />
        </svg>
      );
    case 'fog':
      return (
        <svg {...base}>
          <path d="M6 12h12a3.5 3.5 0 0 0 .4-6.95A5 5 0 0 0 8.5 4.8 3.5 3.5 0 0 0 6 12z" fill={color} fillOpacity="0.16" />
          <path d="M4.5 16h15M6.5 19.5h11" />
        </svg>
      );
    case 'snow':
      return (
        <svg {...base}>
          <path d="M6.5 14.5h11a4 4 0 0 0 .6-7.95A5.5 5.5 0 0 0 7.4 5.8 3.8 3.8 0 0 0 6.5 14.5z" fill={color} fillOpacity="0.18" />
          <circle cx="8.5" cy="18.5" r="0.9" fill={color} />
          <circle cx="12.5" cy="20" r="0.9" fill={color} />
          <circle cx="16.2" cy="18.5" r="0.9" fill={color} />
        </svg>
      );
    case 'cloud':
    default:
      return (
        <svg {...base}>
          <path d="M6.5 17h11a4.2 4.2 0 0 0 .6-8.35A5.8 5.8 0 0 0 7.2 7.8 4 4 0 0 0 6.5 17z" fill={color} fillOpacity="0.18" />
        </svg>
      );
  }
};

const HomeScreenView: React.FC<{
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

const InboxScreenView: React.FC<{ inbox: PhoneInboxState; unreadCount: number }> = ({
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

const MessageDetailView: React.FC<{ detail: PhoneDetailState }> = ({ detail }) => (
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

const SmsComposeView: React.FC<{ compose: PhoneComposeState }> = ({ compose }) => (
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

const BankScreenView: React.FC<{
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

const SettingsScreenView: React.FC<{ settings: PhoneSettingsState }> = ({ settings }) => (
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

const ContactsScreenView: React.FC<{ contacts: PhoneContactsState }> = ({ contacts }) => (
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

const ContactDetailScreenView: React.FC<{ detail: PhoneContactDetailState }> = ({ detail }) => {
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

const ActiveCallScreenView: React.FC<{ call: PhoneCallState }> = ({ call }) => {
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

const PropertyListScreenView: React.FC<{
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

const PropertyDetailScreenView: React.FC<{ detail: PhonePropertyDetailState }> = ({ detail }) => (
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

const RetailPortalScreenView: React.FC<{ portal: PhoneRetailPortalState }> = ({ portal }) => (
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

const GangsHubScreenView: React.FC<{ gangs: PhoneGangsHubState }> = ({ gangs }) => (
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


export const PhoneOverlay: React.FC<PhoneOverlayProps> = ({ phone }) => {
  if (!phone || !phone.sandbox) {
    return null;
  }

  const isOpen = Boolean(phone.visible);
  const isDynastyLight =
    isOpen && (phone.screen === 'property_list' || phone.screen === 'property_detail');
  const banner = !isOpen ? phone.banner : null;
  const wallpaper = phone.wallpaper ?? 'matcha_noir';
  const clock = phone.clock ?? '--:--';
  const day = phone.day ?? 'Los Santos';
  const statusFlag = phone.airplaneMode ? 'AIR' : phone.silentMode ? 'MUTE' : '5G';
  const statusClass = phone.airplaneMode
    ? 'phone-status-flag--airplane'
    : phone.silentMode
      ? 'phone-status-flag--silent'
      : 'phone-status-flag--normal';

  return (
    <>
      {banner && (
        <div className="phone-banner">
          <div className="phone-banner-icon">
            <AppIconSvg id="messages" size={20} />
          </div>
          <div className="phone-banner-main">
            <div className="phone-banner-top">
              <span className="phone-banner-sender">{banner.sender}</span>
              <span className="phone-banner-time">sekarang</span>
            </div>
            <div className="phone-banner-preview">{banner.preview}</div>
            <div className="phone-banner-hint">Tekan [P] untuk membuka</div>
          </div>
        </div>
      )}

      <div className="phone-anchor">
        <div className={`phone-shell ${isOpen ? 'phone-shell--open' : ''}`}>
          <div
            className={`phone-screen phone-screen--${wallpaper} ${isDynastyLight ? 'phone-screen--d8-light' : ''}`}
          >
            <div className="phone-statusbar">
              <span>{clock}</span>
              <div className="phone-island">
                <span className="phone-island-lens" />
              </div>
              <div className={`phone-status-right ${statusClass}`}>
                <span>{statusFlag}</span>
                <span className="phone-battery">
                  <span className="phone-battery-fill" />
                </span>
              </div>
            </div>

            <div className="phone-body">
              {phone.screen === 'home' && phone.home && (
                <HomeScreenView
                  home={phone.home}
                  clock={clock}
                  day={day}
                  weather={phone.weather ?? 'Clear'}
                  street={phone.street ?? 'Los Santos'}
                  zone={phone.zone ?? 'San Andreas'}
                />
              )}
              {phone.screen === 'messages_inbox' && phone.inbox && (
                <InboxScreenView inbox={phone.inbox} unreadCount={phone.unreadCount ?? 0} />
              )}
              {phone.screen === 'message_detail' && phone.detail && (
                <MessageDetailView detail={phone.detail} />
              )}
              {phone.screen === 'sms_compose' && phone.compose && (
                <SmsComposeView compose={phone.compose} />
              )}
              {phone.screen === 'bank' && phone.bank && (
                <BankScreenView
                  bank={phone.bank}
                  bankBalance={phone.bankBalance ?? 0}
                  cashBalance={phone.cashBalance ?? 0}
                />
              )}
              {phone.screen === 'settings' && phone.settings && (
                <SettingsScreenView settings={phone.settings} />
              )}
              {phone.screen === 'contacts_list' && phone.contacts && (
                <ContactsScreenView contacts={phone.contacts} />
              )}
              {phone.screen === 'contact_detail' && phone.contactDetail && (
                <ContactDetailScreenView detail={phone.contactDetail} />
              )}
              {phone.screen === 'active_call' && phone.call && (
                <ActiveCallScreenView call={phone.call} />
              )}
              {phone.screen === 'property_list' && phone.propertyList && (
                <PropertyListScreenView
                  propertyList={phone.propertyList}
                  totalFunds={(phone.bankBalance ?? 0) + (phone.cashBalance ?? 0)}
                />
              )}
              {phone.screen === 'property_detail' && phone.propertyDetail && (
                <PropertyDetailScreenView detail={phone.propertyDetail} />
              )}
              {phone.screen === 'retail_portal' && phone.retailPortal && (
                <RetailPortalScreenView portal={phone.retailPortal} />
              )}
              {phone.screen === 'gangs_hub' && phone.gangsHub && (
                <GangsHubScreenView gangs={phone.gangsHub} />
              )}
            </div>

            <div className="phone-homebar-wrap">
              <div className="phone-homebar" />
            </div>
          </div>
        </div>
      </div>
    </>
  );
};
