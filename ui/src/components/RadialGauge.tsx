import React from 'react';

export type GaugeIconKind =
  | 'health'
  | 'armor'
  | 'hunger'
  | 'thirst'
  | 'energy'
  | 'engine'
  | 'fuel';

interface RadialGaugeProps {
  value: number; // 0..1
  color: string;
  icon: GaugeIconKind;
  size?: number;
  strokeWidth?: number;
  mutedIcon?: boolean;
  critical?: boolean;
}

function renderIcon(icon: GaugeIconKind, color: string) {
  switch (icon) {
    case 'health':
      return (
        <path
          d="M12 20.4l-1.35-1.23C5.8 14.78 2.6 11.88 2.6 8.35 2.6 5.45 4.88 3.2 7.75 3.2c1.64 0 3.21.77 4.25 1.98C13.04 3.97 14.61 3.2 16.25 3.2c2.87 0 5.15 2.25 5.15 5.15 0 3.53-3.2 6.43-8.05 10.83L12 20.4z"
          fill={color}
        />
      );
    case 'armor':
      return (
        <path
          d="M12 2.4L4.2 5.7v5.4c0 4.95 3.33 9.57 7.8 10.9 4.47-1.33 7.8-5.95 7.8-10.9V5.7L12 2.4z"
          fill={color}
        />
      );
    case 'hunger':
      return (
        <path
          d="M7.2 3v7.4c0 1.4-1.05 2.55-2.4 2.75V21h2.1v-7.85c1.35-.2 2.4-1.35 2.4-2.75V3H7.8v5.2h-.6V3H7.2zm9.4 0c-1.85 0-3.35 1.85-3.35 4.65 0 2.05.9 3.7 2.2 4.35V21h2.25V3h-1.1z"
          fill={color}
        />
      );
    case 'thirst':
      return (
        <path
          d="M12 2.5C12 2.5 5.5 9.85 5.5 14.2 5.5 17.85 8.4 20.8 12 20.8s6.5-2.95 6.5-6.6C18.5 9.85 12 2.5 12 2.5zm-2.3 13.7c-.85-.6-1.45-1.55-1.55-2.7-.04-.45.32-.83.77-.83.39 0 .72.29.77.68.08.66.43 1.24.97 1.62.35.24.44.72.2 1.07-.24.35-.76.43-1.16.16z"
          fill={color}
        />
      );
    case 'energy':
      return (
        <path
          d="M13.3 2.4L5.6 13.1h5.1l-1.1 8.5 8.8-11.2h-5.3l.2-8z"
          fill={color}
        />
      );
    case 'engine':
      return (
        <path
          d="M7 5h6v2h-2v2h3.4l1.8 1.8H19V9h2v7h-2v-1.8h-1.8l-1.8 1.8H9.2l-1.8-1.8H5v1.8H3V9.5h2v1.8h1.8L8.6 9.5H10V7H7V5z"
          fill={color}
        />
      );
    case 'fuel':
      return (
        <path
          d="M18.6 6.8l-2.1-2.1-1.1 1.1 1.5 1.5v5.6c0 .55-.45 1-1 1s-1-.45-1-1V9.5c0-1.1-.9-2-2-2h-.9V4.8c0-1-.8-1.8-1.8-1.8H5.8C4.8 3 4 3.8 4 4.8V20h9.5v-9.5h.9v2.4c0 1.4 1.1 2.5 2.5 2.5s2.5-1.1 2.5-2.5V8.3c0-.55-.3-1.1-.8-1.5zM11.5 9.5h-5V5.2h5v4.3z"
          fill={color}
        />
      );
  }
}

export const RadialGauge: React.FC<RadialGaugeProps> = ({
  value,
  color,
  icon,
  size = 44,
  strokeWidth = 3.8,
  mutedIcon = false,
  critical = false,
}) => {
  const clamped = Math.max(0, Math.min(1, Number.isFinite(value) ? value : 0));
  const r = (size - strokeWidth) / 2;
  const cx = size / 2;
  const cy = size / 2;
  const circumference = 2 * Math.PI * r;
  const dashOffset = circumference * (1 - clamped);
  const iconColor = critical ? '#EF4444' : mutedIcon ? 'rgba(148, 163, 184, 0.58)' : '#F4F7FB';

  return (
    <div
      className={`radial-gauge ${critical ? 'radial-gauge--critical' : ''}`}
      style={{ width: size, height: size }}
    >
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`}>
        <circle
          cx={cx}
          cy={cy}
          r={r + strokeWidth * 0.45}
          fill="rgba(11, 14, 12, 0.88)"
        />
        <circle
          cx={cx}
          cy={cy}
          r={r}
          fill="none"
          stroke="rgba(140, 160, 142, 0.18)"
          strokeWidth={strokeWidth}
        />
        {clamped > 0.004 && (
          <circle
            cx={cx}
            cy={cy}
            r={r}
            fill="none"
            stroke={color}
            strokeWidth={strokeWidth}
            strokeLinecap="round"
            strokeDasharray={circumference}
            strokeDashoffset={dashOffset}
            transform={`rotate(-90 ${cx} ${cy})`}
            className="radial-gauge__arc"
          />
        )}
      </svg>
      <svg
        className="radial-gauge__icon"
        width={Math.round(size * 0.46)}
        height={Math.round(size * 0.46)}
        viewBox="0 0 24 24"
      >
        {renderIcon(icon, iconColor)}
      </svg>
    </div>
  );
};
