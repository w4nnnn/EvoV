export type NpcPromptTone = 'primary' | 'warning' | 'safehouse' | string;
export type NpcBadgeTone = 'success' | 'warning' | 'muted' | string;
export type NpcMenuCategoryKey =
  | 'root'
  | 'social'
  | 'profession'
  | 'tactical'
  | 'give'
  | 'trade'
  | 'haggle'
  | 'ai_trade'
  | string;

export interface OverlayNpcPrompt {
  key: string;
  title: string;
  subtitle: string;
  tone: NpcPromptTone;
  x: number;
  y: number;
}

export interface OverlayNpcMenuItem {
  key: string;
  label: string;
  isSubmenu: boolean;
  isBack: boolean;
  isHostile: boolean;
  rightTag: string;
}

export interface OverlayNpcMenu {
  title: string;
  badge: string;
  badgeTone: NpcBadgeTone;
  category: NpcMenuCategoryKey;
  selectedIndex: number;
  hasAnchor: boolean;
  x: number;
  y: number;
  subLine?: string;
  subTone?: NpcBadgeTone;
  footerHint?: string;
  items: OverlayNpcMenuItem[];
}

export interface OverlayNpcDialogue {
  speaker: string;
  text: string;
  tag: string;
  isHostile: boolean;
  isThinking: boolean;
}

export interface OverlayNpcQuest {
  giver: string;
  rewardTag: string;
  description: string;
  subText: string;
}

export interface OverlayNpcChatTurn {
  isPlayer: boolean;
  text: string;
}

export interface OverlayNpcChat {
  speaker: string;
  moodBadge: string;
  moodTone: NpcBadgeTone;
  providerBadge: string;
  isLiveAi: boolean;
  buffer: string;
  maxLength: number;
  history: OverlayNpcChatTurn[];
}

export type NpcTradeMode = 'picker' | 'haggle' | 'ai_confirm' | 'give' | string;

export type NpcTradePayMethod = 'cash' | 'bank' | 'dirty' | string;

export interface OverlayNpcTradeItem {
  key: string;
  index: number;
  isBuy: boolean;
  icon: string;
  label: string;
  quantity: number;
  maxQty?: number;
  unitWeightGrams?: number;
  price: number;
  isIllegal: boolean;
  useTransfer: boolean;
  payMethod?: NpcTradePayMethod;
  blockReason?: string;
}

export interface OverlayNpcTradeOption {
  key: string;
  label: string;
  priceTag: string;
  deltaTag: string;
  isRisky: boolean;
}

export interface OverlayNpcTrade {
  mode: NpcTradeMode;
  npcName: string;
  badge: string;
  badgeTone: NpcBadgeTone;
  playerCash: number;
  playerBank: number;
  npcCash: number;
  selectedIndex: number;
  activeIsBuy: boolean;
  activeIcon: string;
  activeLabel: string;
  activeQty: number;
  openingPrice: number;
  currentPrice: number;
  activeIsIllegal: boolean;
  activeUseTransfer: boolean;
  activePayMethod?: NpcTradePayMethod;
  patience: number;
  maxPatience: number;
  npcTransferRemaining?: number;
  npcPocketSlotsUsed?: number;
  npcPocketSlotsMax?: number;
  npcPocketWeightGrams?: number;
  npcPocketMaxWeightGrams?: number;
  playerWeightGrams?: number;
  playerMaxWeightGrams?: number;
  items: OverlayNpcTradeItem[];
  options: OverlayNpcTradeOption[];
}

export interface OverlayNpcState {
  type: 'npc_state';
  sandbox: boolean;
  prompt: OverlayNpcPrompt | null;
  menu: OverlayNpcMenu | null;
  dialogue: OverlayNpcDialogue | null;
  quest: OverlayNpcQuest | null;
  chat?: OverlayNpcChat | null;
  trade?: OverlayNpcTrade | null;
}

export const PREVIEW_NPC_STATE: OverlayNpcState = {
  type: 'npc_state',
  sandbox: true,
  prompt: {
    key: 'E',
    title: 'Budi Santoso',
    subtitle: 'Pendamping',
    tone: 'safehouse',
    x: 0.44,
    y: 0.44,
  },
  menu: {
    title: 'BUDI SANTOSO',
    badge: 'PENDAMPING | +42',
    badgeTone: 'success',
    category: 'root',
    selectedIndex: 0,
    hasAnchor: true,
    x: 0.56,
    y: 0.48,
    items: [
      { key: '1', label: 'Ngobrol Bebas (Chat AI)', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '2', label: 'Dagang / Barter', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '3', label: 'Beri Barang / Uang', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '4', label: 'Tunggu di Sini', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '5', label: 'Sosial & Relasi', isSubmenu: true, isBack: false, isHostile: false, rightTag: '4 >' },
      { key: '6', label: 'Profesi & Misi', isSubmenu: true, isBack: false, isHostile: false, rightTag: '2 >' },
      { key: '7', label: 'Taktis & Aksi', isSubmenu: true, isBack: false, isHostile: true, rightTag: '3 >' },
      { key: '8', label: 'Bubarkan Pendamping', isSubmenu: false, isBack: false, isHostile: true, rightTag: '' },
    ],
  },
  dialogue: {
    speaker: 'BUDI SANTOSO',
    text: 'Hati-hati kalau lewat Del Perro malam ini, anak-anak geng lagi ramai jaga perbatasan.',
    tag: 'AI:GEMINI',
    isHostile: false,
    isThinking: false,
  },
  quest: {
    giver: 'BUDI SANTOSO',
    rewardTag: '+$1,200',
    description: 'Antar paket cadangan ke kontak di Vespucci',
    subText: 'Antar ke Vespucci Beach (340m)',
  },
};

export const PREVIEW_NPC_SUBMENU_STATE: OverlayNpcState = {
  ...PREVIEW_NPC_STATE,
  prompt: null,
  menu: {
    title: 'SOSIAL & RELASI',
    badge: 'RAMAH | +42',
    badgeTone: 'success',
    category: 'social',
    selectedIndex: 1,
    hasAnchor: true,
    x: 0.56,
    y: 0.48,
    items: [
      { key: '1', label: 'Sapa Hangat', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '2', label: 'Puji Penampilan', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '3', label: 'Ajak Nongkrong', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '4', label: 'Simpan Kontak HP', isSubmenu: false, isBack: false, isHostile: false, rightTag: '' },
      { key: '<', label: 'Kembali', isSubmenu: false, isBack: true, isHostile: false, rightTag: '' },
    ],
  },
  dialogue: {
    speaker: 'BUDI SANTOSO',
    text: 'Sedang menanggapi',
    tag: 'AI:GEMINI',
    isHostile: false,
    isThinking: true,
  },
};

export const PREVIEW_NPC_HOSTILE_STATE: OverlayNpcState = {
  ...PREVIEW_NPC_STATE,
  prompt: {
    key: 'E',
    title: 'Anggota Ballas',
    subtitle: 'Menyerah',
    tone: 'warning',
    x: 0.48,
    y: 0.46,
  },
  menu: null,
  dialogue: {
    speaker: 'ANGGOTA BALLAS',
    text: 'Jangan nembak! Ambil aja dompetku, jangan apa-apain aku!',
    tag: 'TERANCAM',
    isHostile: true,
    isThinking: false,
  },
  chat: null,
};

export const PREVIEW_NPC_CHAT_STATE: OverlayNpcState = {
  type: 'npc_state',
  sandbox: true,
  prompt: null,
  menu: null,
  dialogue: null,
  quest: null,
  chat: {
    speaker: 'KARTIKA MORGAN',
    moodBadge: 'RAMAH | +18',
    moodTone: 'success',
    providerBadge: 'AI:GEMINI',
    isLiveAi: true,
    buffer: 'Kamu tau tempat cari kerja sambilan malam ini?',
    maxLength: 110,
    history: [
      { isPlayer: true, text: 'Halo, malam ini daerah sini aman?' },
      { isPlayer: false, text: 'Lumayan sepi sih, cuma di dekat dermaga tadi agak ramai.' },
    ],
  },
};

export const PREVIEW_NPC_TRADE_STATE: OverlayNpcState = {
  type: 'npc_state',
  sandbox: true,
  prompt: null,
  menu: null,
  dialogue: null,
  quest: null,
  chat: null,
  trade: {
    mode: 'picker',
    npcName: 'TIARA CHEN',
    badge: 'RAMAH | +12',
    badgeTone: 'success',
    playerCash: 1250,
    playerBank: 9400,
    npcCash: 340,
    selectedIndex: 0,
    activeIsBuy: true,
    activeIcon: '',
    activeLabel: '',
    activeQty: 1,
    openingPrice: 0,
    currentPrice: 0,
    activeIsIllegal: false,
    activeUseTransfer: false,
    patience: 0,
    maxPatience: 0,
    items: [
      { key: '1', index: 0, isBuy: true, icon: 'medkit', label: 'Medkit', quantity: 1, price: 240, isIllegal: false, useTransfer: false },
      { key: '2', index: 1, isBuy: true, icon: 'coffee', label: 'Kopi Panas', quantity: 2, price: 35, isIllegal: false, useTransfer: false },
      { key: '3', index: 2, isBuy: true, icon: 'lockpick', label: 'Lockpick', quantity: 1, price: 420, isIllegal: true, useTransfer: false },
      { key: '4', index: 3, isBuy: false, icon: 'water', label: 'Air Mineral', quantity: 3, price: 28, isIllegal: false, useTransfer: false },
      { key: '5', index: 4, isBuy: false, icon: 'fish_tuna', label: 'Ikan Tuna', quantity: 1, price: 480, isIllegal: false, useTransfer: true },
    ],
    options: [],
  },
};

export const PREVIEW_NPC_HAGGLE_STATE: OverlayNpcState = {
  type: 'npc_state',
  sandbox: true,
  prompt: null,
  menu: null,
  dialogue: {
    speaker: 'TIARA CHEN',
    text: 'Waduh jangan terlalu murah dong, ini barang bagus. $240 deh paling mentok sekarang.',
    tag: 'TAWAR',
    isHostile: false,
    isThinking: false,
  },
  quest: null,
  chat: null,
  trade: {
    mode: 'haggle',
    npcName: 'TIARA CHEN',
    badge: 'SABAR 2/3',
    badgeTone: 'success',
    playerCash: 1250,
    playerBank: 9400,
    npcCash: 340,
    selectedIndex: 1,
    activeIsBuy: true,
    activeIcon: 'medkit',
    activeLabel: 'Medkit',
    activeQty: 1,
    openingPrice: 280,
    currentPrice: 240,
    activeIsIllegal: false,
    activeUseTransfer: false,
    patience: 2,
    maxPatience: 3,
    items: [],
    options: [
      { key: '1', label: 'Setuju', priceTag: '$240', deltaTag: 'DEAL', isRisky: false },
      { key: '2', label: 'Tawar Tipis', priceTag: '$211', deltaTag: '-12%', isRisky: false },
      { key: '3', label: 'Tawar Sadis', priceTag: '$173', deltaTag: '-28%', isRisky: true },
      { key: '4', label: 'Lanjut Tawar di Chat AI', priceTag: '', deltaTag: 'AI', isRisky: false },
    ],
  },
};
