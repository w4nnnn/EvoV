import React, { useEffect, useRef, useState } from 'react';
import type { OverlayHudState } from '../types/hud';
import { BottomFeedbackDock, NotificationToastStack } from './ToastOverlay';

interface SurvivalHudProps {
  hud: OverlayHudState;
}

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  const sign = safe < 0 ? '-' : '';
  return `${sign}$${Math.abs(safe).toLocaleString('en-US')}`;
}

function clampPct(v: number): number {
  if (!Number.isFinite(v)) return 0;
  return Math.max(0, Math.min(100, Math.round(v * 100)));
}

export const SurvivalHud: React.FC<SurvivalHudProps> = ({ hud }) => {
  const { vitals, money, location, vehicle, bolo, alpha } = hud;
  const wantedLevel = hud.wantedLevel ?? 0;
  const isPoliceActive = wantedLevel > 0 || bolo.severity === 'pursuit';

  const hpPct = clampPct(vitals.health);
  const armorPct = clampPct(vitals.armor);
  const energyPct = clampPct(vitals.energy);
  const hungerPct = clampPct(vitals.hunger);
  const thirstPct = clampPct(vitals.thirst);
  const fuelPct = clampPct(vehicle.fuel);

  // Smooth ghost damage bars for HP & Armor
  const [ghostHp, setGhostHp] = useState(hpPct);
  const [ghostArmor, setGhostArmor] = useState(armorPct);
  const ghostTimerRef = useRef<number | null>(null);

  useEffect(() => {
    if (hpPct > ghostHp) setGhostHp(hpPct);
    if (armorPct > ghostArmor) setGhostArmor(armorPct);
    if (hpPct < ghostHp || armorPct < ghostArmor) {
      if (ghostTimerRef.current !== null) {
        window.clearTimeout(ghostTimerRef.current);
      }
      ghostTimerRef.current = window.setTimeout(() => {
        setGhostHp(hpPct);
        setGhostArmor(armorPct);
      }, 360);
    }
    return () => {
      if (ghostTimerRef.current !== null) {
        window.clearTimeout(ghostTimerRef.current);
      }
    };
  }, [hpPct, armorPct, ghostHp, ghostArmor]);

  // Auto-hide Money & Bank HUD (shows on balance change for 5.5s, then fades out)
  const [moneyAutoVisible, setMoneyAutoVisible] = useState(true);
  const [moneyDelta, setMoneyDelta] = useState<{ text: string; positive: boolean } | null>(null);
  const prevMoneyRef = useRef<{ cash: number; bank: number } | null>(null);
  const hideTimerRef = useRef<number | null>(null);
  const deltaTimerRef = useRef<number | null>(null);

  useEffect(() => {
    const prev = prevMoneyRef.current;
    if (prev === null) {
      prevMoneyRef.current = { cash: money.cash, bank: money.bank };
      // Brief initial peek when entering Sandbox, then auto-hide
      hideTimerRef.current = window.setTimeout(() => {
        setMoneyAutoVisible(false);
      }, 4500);
      return;
    }

    const dCash = Math.trunc(money.cash) - Math.trunc(prev.cash);
    const dBank = Math.trunc(money.bank) - Math.trunc(prev.bank);
    if (dCash !== 0 || dBank !== 0) {
      prevMoneyRef.current = { cash: money.cash, bank: money.bank };
      const diff = dCash !== 0 ? dCash : dBank;
      setMoneyDelta({
        text: `${diff > 0 ? '+' : '-'}$${Math.abs(diff).toLocaleString('en-US')}`,
        positive: diff > 0,
      });
      setMoneyAutoVisible(true);

      if (hideTimerRef.current !== null) window.clearTimeout(hideTimerRef.current);
      hideTimerRef.current = window.setTimeout(() => {
        setMoneyAutoVisible(false);
      }, 5500);

      if (deltaTimerRef.current !== null) window.clearTimeout(deltaTimerRef.current);
      deltaTimerRef.current = window.setTimeout(() => {
        setMoneyDelta(null);
      }, 2400);
    }
  }, [money.cash, money.bank]);

  useEffect(() => {
    return () => {
      if (hideTimerRef.current !== null) window.clearTimeout(hideTimerRef.current);
      if (deltaTimerRef.current !== null) window.clearTimeout(deltaTimerRef.current);
    };
  }, []);

  const hpCrit = hpPct <= 25;
  const hpColor = hpCrit ? '#ff1f6d' : '#4ade80';
  const armorColor = '#38bdf8';
  const energyColor = energyPct <= 15 ? '#ff1f6d' : '#fbbf24';
  const hungerColor = hungerPct <= 20 ? '#ff1f6d' : '#fb923c';
  const thirstColor = thirstPct <= 20 ? '#ff1f6d' : '#60a5fa';
  const fuelLow = fuelPct <= 18;
  const fuelColor = fuelLow ? '#ff1f6d' : '#fbbf24';

  const showBolo = hud.visible && Boolean(bolo.text && bolo.tag);
  const boloTagClass =
    bolo.severity === 'pursuit'
      ? 'bolo-tag--pursuit'
      : bolo.severity === 'warning'
        ? 'bolo-tag--warning'
        : 'bolo-tag--info';

  // Estimate RPM bar segments (16 rounded pills) from speed & gear
  const rpmSegments = 16;
  const speedNorm = Math.min(1, Math.max(0, vehicle.speedKmh / 240));
  const activeRpm = vehicle.speedKmh <= 1 ? 2 : Math.max(2, Math.round(speedNorm * rpmSegments));

  const showLeftHud = hud.visible && (alpha.street > 0.02 || alpha.vitals > 0.02);
  const showMoneyCard = hud.visible && moneyAutoVisible;

  return (
    <div className="visor-root">
      {/* Subtle GTA VI-style police pursuit lights along screen edges */}
      {hud.visible && isPoliceActive && <div className="police-edge-glow" />}

      {/* Top-Right: Rounded Borderless Auto-Hide Cash & Bank + Contextual BOLO */}
      <div className="hud-topright-cluster">
        <div
          className={`finance-card ${showMoneyCard ? 'finance-card--visible' : 'finance-card--hidden'}`}
        >
          <div className="fin-row">
            <span className="fin-icon fin-icon--cash">
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M2 6h20v12H2V6zm2 2v8h16V8H4zm8 1.5A2.5 2.5 0 1 1 9.5 12 2.5 2.5 0 0 1 12 9.5z" />
              </svg>
            </span>
            <span className="fin-val">{formatUsd(money.cash)}</span>
          </div>
          <div className="fin-row">
            <span className="fin-icon fin-icon--bank">
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M4 10v7h3v-7H4zm6 0v7h3v-7h-3zM2 22h19v-3H2v3zm14-12v7h3v-7h-3zm-4.5-9L2 6v2h19V6l-9.5-5z" />
              </svg>
            </span>
            <span className="fin-val fin-val--bank">{formatUsd(money.bank)}</span>
          </div>
          {moneyDelta && (
            <div
              className={`fin-delta ${moneyDelta.positive ? 'fin-delta--pos' : 'fin-delta--neg'}`}
            >
              {moneyDelta.text}
            </div>
          )}
        </div>

        <div className={`bolo-shard-row ${showBolo ? 'bolo-shard-row--visible' : 'bolo-shard-row--hidden'}`}>
          <div className={`bolo-tag ${boloTagClass}`}>{bolo.tag}</div>
          <div className={`bolo-body bolo-body--${bolo.severity}`}>{bolo.text}</div>
        </div>

        <NotificationToastStack toasts={hud.toasts} />
      </div>

      {/* Bottom-Left Unified Top Cap: GROVE ST / DAVIS (fused seamlessly above minimap, no pink divider) */}
      <div
        className="hud-minimap-header"
        style={{
          opacity: showLeftHud ? 1 : 0,
          transform: showLeftHud ? 'translateY(0)' : 'translateY(6px)',
        }}
      >
        <div className={`street-strip ${isPoliceActive ? 'street-strip--pursuit' : ''}`}>
          <div className="compass-chip">{location.compass}</div>
          <div className="street-name">{location.street || 'LOS SANTOS'}</div>
          <div className="zone-name">{location.zone || 'SAN ANDREAS'}</div>
        </div>
      </div>

      {/* Bottom-Left Unified Bottom Cap: Tactical Dock (icon-only rounded pill bars fused below minimap) */}
      <div
        className="hud-tactical-dock"
        style={{
          opacity: showLeftHud ? 1 : 0,
          transform: showLeftHud ? 'translateY(0)' : 'translateY(6px)',
        }}
      >
        <div className="dock-row dock-row--primary">
          <div className={`stat-item ${hpCrit ? 'stat-item--critical' : ''}`}>
            <span className="stat-icon" style={{ color: hpColor }}>
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M12 21.35l-1.45-1.32C5.4 15.36 2 12.28 2 8.5 2 5.42 4.42 3 7.5 3c1.74 0 3.41.81 4.5 2.09C13.09 3.81 14.76 3 16.5 3 19.58 3 22 5.42 22 8.5c0 3.78-3.4 6.86-8.55 11.54L12 21.35z" />
              </svg>
            </span>
            <div className="stat-track">
              <div className="stat-ghost" style={{ width: `${Math.max(hpPct, ghostHp)}%` }} />
              <div className="stat-fill" style={{ width: `${hpPct}%`, background: hpColor }} />
            </div>
          </div>

          <div className="stat-item">
            <span className="stat-icon" style={{ color: armorColor, opacity: armorPct > 0 ? 1 : 0.4 }}>
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M12 2L4 5v6.09c0 5.05 3.41 9.76 8 10.91 4.59-1.15 8-5.86 8-10.91V5l-8-3z" />
              </svg>
            </span>
            <div className="stat-track">
              <div className="stat-ghost" style={{ width: `${Math.max(armorPct, ghostArmor)}%` }} />
              <div className="stat-fill" style={{ width: `${armorPct}%`, background: armorColor }} />
            </div>
          </div>
        </div>

        <div className="dock-row dock-row--secondary">
          <div className={`stat-item ${energyPct <= 15 ? 'stat-item--critical' : ''}`}>
            <span className="stat-icon stat-icon--sm" style={{ color: energyColor }}>
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M13 2L4 14h6l-1 8 9-12h-6l1-8z" />
              </svg>
            </span>
            <div className="stat-track stat-track--sm">
              <div className="stat-fill" style={{ width: `${energyPct}%`, background: energyColor }} />
            </div>
          </div>

          <div className={`stat-item ${hungerPct <= 20 ? 'stat-item--critical' : ''}`}>
            <span className="stat-icon stat-icon--sm" style={{ color: hungerColor }}>
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M11 9H9V2H7v7H5V2H3v7c0 2.12 1.66 3.84 3.75 3.97V22h2.5v-9.03C11.34 12.84 13 11.12 13 9V2h-2v7zm5-3v8h2.5v8H21V2c-2.76 0-5 2.24-5 4z" />
              </svg>
            </span>
            <div className="stat-track stat-track--sm">
              <div className="stat-fill" style={{ width: `${hungerPct}%`, background: hungerColor }} />
            </div>
          </div>

          <div className={`stat-item ${thirstPct <= 20 ? 'stat-item--critical' : ''}`}>
            <span className="stat-icon stat-icon--sm" style={{ color: thirstColor }}>
              <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <path d="M12 2.69l5.66 5.66a8 8 0 1 1-11.31 0z" />
              </svg>
            </span>
            <div className="stat-track stat-track--sm">
              <div className="stat-fill" style={{ width: `${thirstPct}%`, background: thirstColor }} />
            </div>
          </div>
        </div>
      </div>

      {/* Bottom-Right: Rounded Borderless Vehicle Speedometer + RPM + Fuel Bar */}
      <div
        className={`hud-vehicle-card ${hud.visible && vehicle.inVehicle ? 'hud-vehicle-card--visible' : 'hud-vehicle-card--hidden'}`}
      >
        <div className="speed-top">
          <div className="speed-num">{vehicle.speedKmh}</div>
          <div className="speed-meta">
            <div className="speed-gear">GEAR {vehicle.gear}</div>
            <div className="speed-unit">KM/H</div>
          </div>
        </div>

        <div className="rpm-bar">
          {Array.from({ length: rpmSegments }).map((_, idx) => {
            let bg = 'rgba(255, 255, 255, 0.12)';
            if (idx < activeRpm) {
              bg = idx >= 13 ? '#ff1f6d' : idx >= 10 ? '#fbbf24' : '#4ade80';
            }
            return <span key={idx} className="rpm-seg" style={{ background: bg }} />;
          })}
        </div>

        <div className={`fuel-row ${fuelLow ? 'fuel-row--low' : ''}`}>
          <span className="fuel-icon" style={{ color: fuelColor }}>
            <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
              <path d="M19.77 7.23l.01-.01-3.72-3.72L15 4.56l2.11 2.11c-.94.36-1.61 1.26-1.61 2.33a2.5 2.5 0 0 0 2.5 2.5c.36 0 .69-.08 1-.21v7.21c0 .55-.45 1-1 1s-1-.45-1-1V14c0-1.1-.9-2-2-2h-1V5c0-1.1-.9-2-2-2H6c-1.1 0-2 .9-2 2v16h10v-7.5h1.5v5a2.5 2.5 0 0 0 5 0V9c0-.69-.28-1.32-.73-1.77zM12 10H6V5h6v5z" />
            </svg>
          </span>
          <div className="fuel-track">
            <div className="fuel-fill" style={{ width: `${fuelPct}%`, background: fuelColor }} />
          </div>
        </div>
      </div>

      {/* Bottom-Center: Context Prompt + Unified Item Toasts + Action Progress + Hotbar Peek */}
      {hud.visible && hud.cashierShiftHud && (
        <div className="cs-hud-dock">
          <div className="cs-hud-caption">
            <div className="cs-hud-store-group">
              <span className="cs-hud-store">{hud.cashierShiftHud.storeName}</span>
              {hud.cashierShiftHud.isNightShift && (
                <span className="cs-hud-night">MALAM +${hud.cashierShiftHud.nightBonus}</span>
              )}
            </div>
            <span className="cs-hud-status">
              {hud.cashierShiftHud.statusLine || 'Menunggu pelanggan...'}
            </span>
          </div>
          <div className="cs-hud-bar">
            <div className="cs-hud-metric">
              <span>UPAH SHIFT</span>
              <strong className="cs-hud-ok">{formatUsd(hud.cashierShiftHud.wagesEarned)}</strong>
            </div>
            <div className="cs-hud-div" />
            <div className="cs-hud-metric">
              <span>TIP JAR</span>
              <strong className={hud.cashierShiftHud.tipsEarned > 0 ? 'cs-hud-accent' : ''}>
                {formatUsd(hud.cashierShiftHud.tipsEarned)}
              </strong>
            </div>
            <div className="cs-hud-div" />
            <div className="cs-hud-metric">
              <span>PELANGGAN</span>
              <strong>{hud.cashierShiftHud.customersServed}</strong>
            </div>
            <div className="cs-hud-div" />
            <div className="cs-hud-metric">
              <span>STREAK</span>
              <strong>{hud.cashierShiftHud.currentStreak}x</strong>
            </div>
            <div className="cs-hud-exit">[X] Akhiri Shift</div>
          </div>
        </div>
      )}
      {hud.contextPrompt && (
        <div className="hud-context-prompt">{hud.contextPrompt}</div>
      )}
      <BottomFeedbackDock
        itemToasts={hud.itemToasts}
        actionProgress={hud.actionProgress}
        hotbarPeek={hud.hotbarPeek}
      />
    </div>
  );
};

