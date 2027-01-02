import type { OverlayCashierShiftHudState } from './cashier';

export interface HudVitals {
  health: number;
  armor: number;
  hunger: number;
  thirst: number;
  energy: number;
}

export interface HudMoney {
  cash: number;
  bank: number;
}

export interface HudLocation {
  street: string;
  zone: string;
  compass: string;
}

export interface HudVehicle {
  inVehicle: boolean;
  speedKmh: number;
  gear: string;
  engine: number;
  fuel: number;
  enginePercent: number;
  fuelPercent: number;
}

export interface HudBolo {
  tag: string;
  text: string;
  severity: 'none' | 'pursuit' | 'warning' | 'info' | string;
}

export interface HudAlpha {
  vitals: number;
  money: number;
  street: number;
}

export type OverlayToastTone = 'info' | 'success' | 'warning' | 'danger' | 'accent' | string;

export interface OverlayToastEntry {
  id: string;
  title: string;
  message: string;
  badge: string;
  tone: OverlayToastTone;
  remaining: number;
  alpha: number;
  important: boolean;
}

export type OverlayItemToastKind =
  | 'used'
  | 'equipped'
  | 'holstered'
  | 'dropped'
  | 'received'
  | 'cancelled'
  | string;

export interface OverlayItemToastEntry {
  id: string;
  defName: string;
  label: string;
  icon: string;
  kind: OverlayItemToastKind;
  actionBadge: string;
  detailText: string;
  count: number;
  alpha: number;
}

export interface OverlayActionProgressState {
  active: boolean;
  label: string;
  icon: string;
  progress: number;
  durationMs?: number;
}

export interface OverlayHotbarPeekSlot {
  key: number;
  defName: string;
  label: string;
  icon: string;
  badge: string;
  isMoney: boolean;
  isEquipped: boolean;
}

export interface OverlayHotbarPeekState {
  alpha: number;
  slots: OverlayHotbarPeekSlot[];
}

export interface OverlayHudState {
  type: 'hud_state';
  visible: boolean;
  sandbox: boolean;
  wantedLevel?: number;
  vitals: HudVitals;
  money: HudMoney;
  location: HudLocation;
  vehicle: HudVehicle;
  bolo: HudBolo;
  alpha: HudAlpha;
  itemToastLift?: number;
  toasts?: OverlayToastEntry[];
  itemToasts?: OverlayItemToastEntry[];
  actionProgress?: OverlayActionProgressState | null;
  hotbarPeek?: OverlayHotbarPeekState | null;
  contextPrompt?: string;
  cashierShiftHud?: OverlayCashierShiftHudState | null;
}

export const PREVIEW_HUD_STATE: OverlayHudState = {
  type: 'hud_state',
  visible: true,
  sandbox: true,
  wantedLevel: 0,
  vitals: {
    health: 0.88,
    armor: 0.62,
    hunger: 0.74,
    thirst: 0.58,
    energy: 0.91,
  },
  money: {
    cash: 4250,
    bank: 28900,
  },
  location: {
    street: 'VINEWOOD BLVD',
    zone: 'DOWNTOWN VINEWOOD',
    compass: 'NE',
  },
  vehicle: {
    inVehicle: true,
    speedKmh: 94,
    gear: '4',
    engine: 0.86,
    fuel: 0.64,
    enginePercent: 86,
    fuelPercent: 64,
  },
  bolo: {
    tag: '',
    text: '',
    severity: 'none',
  },
  alpha: {
    vitals: 1,
    money: 1,
    street: 1,
  },
};
