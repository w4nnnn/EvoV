export type MainMenuTab = 'characters' | 'settings';

export type SettingsCategoryKey =
  | 'general'
  | 'world_ai'
  | 'mechanics'
  | 'data_diagnostics'
  | 'dev_tools';

export interface OverlayCharacterProfile {
  id: string;
  name: string;
  gender: 'male' | 'female';
  cash: number;
  bank: number;
  metaLine: string;
  isActiveInSandbox: boolean;
  isLastPlayed: boolean;
}

export interface OverlayMainMenuConfig {
  toggleMenuKey: string;
  inventoryToggleKey: string;
  restrainKey: string;
  autoSaveIntervalSeconds: number;
  smartHudEnabled: boolean;

  pedDensity: number;
  vehicleDensity: number;
  enableWanted: boolean;
  enableWeaponIntimidation: boolean;
  threatRadiusMeters: number;
  npcMaxHealthMultiplier: number;
  enableAiNpcChat: boolean;
  aiProvider: string;
  aiModel: string;
  aiEnableThinking: boolean;
  aiTimeoutMs: number;
  maskedAiApiKey: string;

  enableBodyCarry: boolean;
  carryDistanceMeters: number;
  surrenderLockSeconds: number;
  robberyCooldownMinutes: number;
  woundedHealthFraction: number;
  woundedSurrenderLockSeconds: number;

  enableDebugLog: boolean;
  showDebugOverlay: boolean;
  maxLogFileSizeKb: number;

  devModeEnabled: boolean;
}

export interface OverlayMainMenuState {
  type: 'menu_state';
  visible: boolean;
  sandbox: boolean;
  initialTab?: MainMenuTab;
  toast?: string;
  profiles: OverlayCharacterProfile[];
  config: OverlayMainMenuConfig;
  cursor?: [number, number, number, number, number];
}

export const PREVIEW_MAIN_MENU_CONFIG: OverlayMainMenuConfig = {
  toggleMenuKey: 'F7',
  inventoryToggleKey: 'I',
  restrainKey: 'T',
  autoSaveIntervalSeconds: 30,
  smartHudEnabled: true,

  pedDensity: 0.8,
  vehicleDensity: 0.7,
  enableWanted: true,
  enableWeaponIntimidation: true,
  threatRadiusMeters: 3.0,
  npcMaxHealthMultiplier: 2.0,
  enableAiNpcChat: true,
  aiProvider: 'gemini',
  aiModel: 'gemma-4-26b-a4b-it',
  aiEnableThinking: false,
  aiTimeoutMs: 8000,
  maskedAiApiKey: 'AIza...8kQx',

  enableBodyCarry: true,
  carryDistanceMeters: 1.8,
  surrenderLockSeconds: 30,
  robberyCooldownMinutes: 5,
  woundedHealthFraction: 0.2,
  woundedSurrenderLockSeconds: 20,

  enableDebugLog: true,
  showDebugOverlay: false,
  maxLogFileSizeKb: 1024,

  devModeEnabled: false,
};

export const PREVIEW_MAIN_MENU_PROFILES: OverlayCharacterProfile[] = [
  {
    id: 'prof_raka',
    name: 'Raka Pratama',
    gender: 'male',
    cash: 1450,
    bank: 18200,
    metaLine: 'Pria • Paleto Bay • 14j main',
    isActiveInSandbox: true,
    isLastPlayed: false,
  },
  {
    id: 'prof_nadia',
    name: 'Nadia Kusuma',
    gender: 'female',
    cash: 320,
    bank: 4950,
    metaLine: 'Wanita • Vespucci • 6j main',
    isActiveInSandbox: false,
    isLastPlayed: true,
  },
  {
    id: 'prof_bima',
    name: 'Bima Santoso',
    gender: 'male',
    cash: 0,
    bank: 0,
    metaLine: 'Pria • Baru dibuat',
    isActiveInSandbox: false,
    isLastPlayed: false,
  },
  {
    id: 'prof_sari',
    name: 'Sari Wulandari',
    gender: 'female',
    cash: 890,
    bank: 31400,
    metaLine: 'Wanita • Mirror Park • 22j main',
    isActiveInSandbox: false,
    isLastPlayed: false,
  },
];

export const PREVIEW_MAIN_MENU_STATE: OverlayMainMenuState = {
  type: 'menu_state',
  visible: true,
  sandbox: true,
  initialTab: 'characters',
  profiles: PREVIEW_MAIN_MENU_PROFILES,
  config: PREVIEW_MAIN_MENU_CONFIG,
};
