import React from 'react';
import type { PhoneAccentTone } from '../../types/phone';

export const ACCENT_HEX: Record<PhoneAccentTone, string> = {
  pink: '#34d399',
  success: '#30d158',
  warning: '#ff9f0a',
  matcha: '#38bdf8',
  cyan: '#5ac8fa',
  danger: '#ff453a',
  slate: '#94a3b8',
};

export const APP_GRADIENTS: Record<string, string> = {
  messages: 'linear-gradient(155deg, #4ade80 0%, #16a34a 100%)',
  bank: 'linear-gradient(155deg, #34d399 0%, #0f766e 100%)',
  settings: 'linear-gradient(155deg, #94a3b8 0%, #475569 100%)',
  property: 'linear-gradient(155deg, #38bdf8 0%, #2563eb 100%)',
  contacts: 'linear-gradient(155deg, #38bdf8 0%, #0284c7 100%)',
  retail: 'linear-gradient(155deg, #818cf8 0%, #4f46e5 100%)',
  gangs: 'linear-gradient(155deg, #fb7185 0%, #e11d48 100%)',
};

export function formatCash(amount: number): string {
  const safe = Math.max(0, Math.round(amount || 0));
  return '$' + safe.toLocaleString('en-US');
}

export function initialsFrom(name: string): string {
  const parts = (name || 'U').trim().split(/\s+/).filter(Boolean);
  if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase();
  return (parts[0] || 'U').slice(0, 2).toUpperCase();
}

export const AVATAR_GRADIENTS = [
  'linear-gradient(145deg, #38bdf8, #0284c7)',
  'linear-gradient(145deg, #a78bfa, #6d28d9)',
  'linear-gradient(145deg, #34d399, #059669)',
  'linear-gradient(145deg, #fbbf24, #d97706)',
  'linear-gradient(145deg, #fb7185, #e11d48)',
  'linear-gradient(145deg, #818cf8, #4f46e5)',
];

export function avatarGradient(name: string, isContact?: boolean): string {
  if (isContact) return AVATAR_GRADIENTS[0];
  let hash = 0;
  for (let i = 0; i < name.length; i++) {
    hash = (hash * 31 + name.charCodeAt(i)) | 0;
  }
  return AVATAR_GRADIENTS[Math.abs(hash) % AVATAR_GRADIENTS.length];
}

export const AppIconSvg: React.FC<{ id: string; size?: number }> = ({ id, size }) => {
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

export type WeatherIconKind = 'sun' | 'moon' | 'cloud' | 'rain' | 'thunder' | 'fog' | 'snow';

export const resolveGtaWeather = (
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

export const WeatherIconSvg: React.FC<{ kind: WeatherIconKind; color: string }> = ({ kind, color }) => {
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

