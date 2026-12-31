import React, { useEffect, useState } from 'react';

export interface ItemIconProps {
  icon: string;
  label: string;
  size?: 'sm' | 'md' | 'lg';
}

export const ItemIcon = React.memo<ItemIconProps>(({ icon, label, size = 'md' }) => {
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    setFailed(false);
  }, [icon]);

  if (failed || !icon) {
    const initials = (label || '?')
      .split(/\s+/)
      .slice(0, 2)
      .map((w) => w[0]?.toUpperCase() ?? '')
      .join('');
    return <span className={`inv-icon-fallback inv-icon-fallback--${size}`}>{initials || '?'}</span>;
  }

  return (
    <img
      src={`./icons/inventory/${icon}.png`}
      alt={label}
      className={`inv-icon-img inv-icon-img--${size}`}
      draggable={false}
      onError={() => setFailed(true)}
    />
  );
});
