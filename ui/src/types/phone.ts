export type PhoneScreenKey =
  | 'home'
  | 'messages_inbox'
  | 'message_detail'
  | 'sms_compose'
  | 'bank'
  | 'settings'
  | 'contacts_list'
  | 'contact_detail'
  | 'active_call'
  | 'property_list'
  | 'property_detail'
  | 'retail_portal'
  | 'gangs_hub'
  | 'browser_home'
  | 'legacy';

export type PhoneBadgeTone =
  | 'success'
  | 'warning'
  | 'accent'
  | 'cyan'
  | 'danger'
  | 'muted';

export type PhoneWallpaperKey =
  | 'matcha_noir'
  | 'midnight_pink'
  | 'carbon_slate'
  | 'deep_moss';

export type PhoneAccentTone =
  | 'pink'
  | 'success'
  | 'warning'
  | 'matcha'
  | 'cyan'
  | 'danger'
  | 'slate';

export interface PhoneBannerState {
  sender: string;
  preview: string;
}

export interface PhoneHomeBadges {
  messages: number;
  property: number;
  contacts: number;
  retail: number;
  gangs: number;
}

export interface PhoneHomeState {
  selectedIndex: number;
  selectedTitle: string;
  selectedSummary: string;
  selectedAccent: PhoneAccentTone;
  badges: PhoneHomeBadges;
}

export interface PhoneInboxThread {
  index: number;
  displayName: string;
  initials: string;
  preview: string;
  timestamp: string;
  unreadCount: number;
  isContact: boolean;
  hasWaypoint: boolean;
}

export interface PhoneInboxState {
  selectedIndex: number;
  scrollOffset: number;
  totalCount: number;
  visibleRows: number;
  threads: PhoneInboxThread[];
}

export interface PhoneChatMessage {
  id: number;
  sender: string;
  body: string;
  timestamp: string;
  outgoing: boolean;
}

export interface PhoneDetailState {
  found: boolean;
  title: string;
  tag: string;
  canReply: boolean;
  hasWaypoint: boolean;
  waypointLabel: string;
  inputBuffer: string;
  maxInputLength: number;
  messages: PhoneChatMessage[];
}

export interface PhoneComposeLatestMessage {
  sender: string;
  timestamp: string;
  body: string;
}

export interface PhoneComposeState {
  targetName: string;
  targetNumber: string;
  inputBuffer: string;
  maxInputLength: number;
  latestMessage: PhoneComposeLatestMessage | null;
}

export interface PhoneBankTransaction {
  id: number;
  title: string;
  delta: number;
  timestamp: string;
}

export interface PhoneBankState {
  scrollOffset: number;
  totalCount: number;
  visibleRows: number;
  transactions: PhoneBankTransaction[];
}

export interface PhoneSettingsState {
  selectedIndex: number;
  silentMode: boolean;
  airplaneMode: boolean;
  wallpaperName: string;
  toneName: string;
}

export interface PhoneContactItem {
  index: number;
  name: string;
  occupation: string;
  phoneNumber: string;
  relationshipStage: number;
  trustScore: number;
  affectionScore: number;
  memorySummary: string;
}

export interface PhoneContactsState {
  selectedIndex: number;
  totalCount: number;
  items: PhoneContactItem[];
}

export interface PhoneContactDetailState {
  selectedActionIndex: number;
  name: string;
  occupation: string;
  phoneNumber: string;
  relationshipStage: number;
  trustScore: number;
  affectionScore: number;
  memorySummary: string;
}

export interface PhoneCallState {
  contactName: string;
  occupation: string;
  phoneNumber: string;
  phase: 'ringing' | 'connected' | 'busy' | 'ended';
  statusText: string;
  elapsedSeconds: number;
  lastPlayerLine: string;
  waitingAi: boolean;
  npcLine: string;
  isTyping: boolean;
  inputBuffer: string;
  maxInputLength: number;
  actionIndex: number;
  meetRequested: boolean;
}

export interface PhoneListCardItem {
  index: number;
  title: string;
  badge: string;
  badgeTone: PhoneBadgeTone;
  subLine: string;
  bottomLine: string;
  bottomTone: 'success' | 'muted';
  price?: number;
  priceLabel?: string;
  pillText?: string;
  canRent?: boolean;
  canBuy?: boolean;
  owned?: boolean;
  rented?: boolean;
  hasEvent?: boolean;
  stashSlots?: number;
  code?: string;
}

export interface PhoneBrowserHomeState {
  ownedProperties: number;
  rentedProperties: number;
  totalProperties: number;
  managedBusinesses: number;
  totalBusinesses: number;
}

export interface PhoneDynastyAction {
  kind: 'view' | 'rent' | 'buy';
  label: string;
  tone: PhoneBadgeTone;
  canAfford: boolean;
}

export interface PhoneSelectedPropertyDetail {
  id: string;
  name: string;
  statusBadge: string;
  statusTone: PhoneBadgeTone;
  stashSlots: number;
  stashMaxWeightKg: number;
  rentText: string;
  buyText: string;
  canRent: boolean;
  canBuy: boolean;
  actions: PhoneDynastyAction[];
}

export interface PhoneSelectedBusinessDetail {
  index: number;
  storeId: string;
  name: string;
  tierLabel: string;
  statusBadge: string;
  statusTone: PhoneBadgeTone;
  managed: boolean;
  hasEvent: boolean;
  stockPercent: number;
  safeCash: number;
  safeCapacity: number;
  cycleSpeed: string;
  grossRevenue: number;
  weeklyLeasePrice: number;
  buyPrice: number;
  leaseRemaining: string;
}

export interface PhonePropertyListState {
  tabIndex: number;
  ownedProperties?: number;
  rentedProperties?: number;
  managedBusinesses?: number;
  selectedIndex: number;
  totalCount: number;
  items: PhoneListCardItem[];
  selectedProperty?: PhoneSelectedPropertyDetail | null;
  selectedBusiness?: PhoneSelectedBusinessDetail | null;
}

export interface PhonePropertyDetailAction {
  label: string;
  tone: PhoneBadgeTone;
}

export interface PhonePropertyDetailState {
  found: boolean;
  name: string;
  statusBadge: string;
  statusTone: PhoneBadgeTone;
  stashText: string;
  rentText: string;
  buyText: string;
  selectedActionIndex: number;
  actions: PhonePropertyDetailAction[];
}

export interface PhoneRetailPortalState {
  selectedIndex: number;
  totalCount: number;
  items: PhoneListCardItem[];
}

export interface PhoneGangSummary {
  zonesCount: number;
  netIncome: number;
  heat: number;
  modeLabel: string;
}

export interface PhoneGangRow {
  index: number;
  title: string;
  subtitle: string;
  badge: string;
  tone: PhoneBadgeTone;
}

export interface PhoneTurfMapZone {
  x: number;
  y: number;
  w: number;
  h: number;
  cx: number;
  cy: number;
  color: string;
  selected: boolean;
  marker: string;
}

export interface PhoneGangsMapState {
  selectedIdx: number;
  totalCount: number;
  selectedTitle: string;
  isHq: boolean;
  ownerName: string;
  level: number;
  incomePerCycle: number;
  statusLine: string;
  statusTone: PhoneBadgeTone;
  actionLabel: string;
  playerPos: { x: number; y: number } | null;
  zones: PhoneTurfMapZone[];
}

export interface PhoneGangsHubState {
  available: boolean;
  hasGang: boolean;
  gangName: string;
  tabIndex: number;
  selectedIndex: number;
  summary?: PhoneGangSummary;
  rows?: PhoneGangRow[];
  map?: PhoneGangsMapState;
}

export interface OverlayPhoneState {
  type: 'phone_state';
  sandbox: boolean;
  visible: boolean;
  landscape?: boolean;
  interactiveOpen?: boolean;
  screen?: PhoneScreenKey;
  clock?: string;
  day?: string;
  weather?: string;
  street?: string;
  zone?: string;
  wallpaper?: PhoneWallpaperKey;
  silentMode?: boolean;
  airplaneMode?: boolean;
  unreadCount?: number;
  bankBalance?: number;
  cashBalance?: number;
  banner: PhoneBannerState | null;
  home?: PhoneHomeState;
  inbox?: PhoneInboxState;
  detail?: PhoneDetailState;
  compose?: PhoneComposeState;
  bank?: PhoneBankState;
  settings?: PhoneSettingsState;
  contacts?: PhoneContactsState;
  contactDetail?: PhoneContactDetailState;
  call?: PhoneCallState;
  browserHome?: PhoneBrowserHomeState;
  propertyList?: PhonePropertyListState;
  propertyDetail?: PhonePropertyDetailState;
  retailPortal?: PhoneRetailPortalState;
  gangsHub?: PhoneGangsHubState;
}

const BASE_PREVIEW: Omit<OverlayPhoneState, 'visible' | 'screen' | 'banner'> = {
  type: 'phone_state',
  sandbox: true,
  clock: '19:42',
  day: 'Jumat',
  weather: 'Clear',
  street: 'Del Perro Fwy',
  zone: 'Del Perro',
  wallpaper: 'matcha_noir',
  silentMode: false,
  airplaneMode: false,
  unreadCount: 2,
  bankBalance: 18450,
  cashBalance: 1275,
};

export const PREVIEW_PHONE_HOME: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'home',
  banner: null,
  home: {
    selectedIndex: 0,
    selectedTitle: 'MESSAGES',
    selectedSummary: '2 pesan belum dibaca',
    selectedAccent: 'pink',
    badges: {
      messages: 2,
      property: 1,
      contacts: 4,
      retail: 1,
      gangs: 3,
    },
  },
};

export const PREVIEW_PHONE_INBOX: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'messages_inbox',
  banner: null,
  inbox: {
    selectedIndex: 0,
    scrollOffset: 0,
    totalCount: 4,
    visibleRows: 6,
    threads: [
      {
        index: 0,
        displayName: 'Budi Santoso',
        initials: 'BS',
        preview: 'Bro, stok barang baru sudah turun di Del Perro.',
        timestamp: '19:40',
        unreadCount: 2,
        isContact: true,
        hasWaypoint: true,
      },
      {
        index: 1,
        displayName: 'Maze Bank',
        initials: 'MB',
        preview: 'Transfer masuk +$1,450 dari Shift Kasir 24/7.',
        timestamp: '18:15',
        unreadCount: 0,
        isContact: false,
        hasWaypoint: false,
      },
      {
        index: 2,
        displayName: 'Siti Rahma',
        initials: 'SR',
        preview: 'Kamu: Oke, 10 menit lagi aku sampai sana.',
        timestamp: '16:50',
        unreadCount: 0,
        isContact: true,
        hasWaypoint: false,
      },
      {
        index: 3,
        displayName: 'Dynasty 8',
        initials: 'D8',
        preview: 'Pengingat: Sewa apartemen berakhir dalam 2 hari.',
        timestamp: '12:05',
        unreadCount: 0,
        isContact: false,
        hasWaypoint: true,
      },
    ],
  },
};

export const PREVIEW_PHONE_DETAIL: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'message_detail',
  banner: null,
  detail: {
    found: true,
    title: 'Budi Santoso',
    tag: '555-0194',
    canReply: true,
    hasWaypoint: true,
    waypointLabel: 'Del Perro Pier - Dermaga Selatan',
    inputBuffer: 'Siap, otw sekarang!',
    maxInputLength: 120,
    messages: [
      {
        id: 1,
        sender: 'Budi Santoso',
        body: 'Lagi kosong nggak malam ini? Ada titipan penting.',
        timestamp: '19:35',
        outgoing: false,
      },
      {
        id: 2,
        sender: 'Kamu',
        body: 'Kosong bro, ketemuan di mana?',
        timestamp: '19:37',
        outgoing: true,
      },
      {
        id: 3,
        sender: 'Budi Santoso',
        body: 'Stok barang baru sudah turun di Del Perro. Cek GPS yang aku kirim ya.',
        timestamp: '19:40',
        outgoing: false,
      },
    ],
  },
};

export const PREVIEW_PHONE_COMPOSE: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'sms_compose',
  banner: null,
  compose: {
    targetName: 'Siti Rahma',
    targetNumber: '555-0148',
    inputBuffer: 'Halo Siti, jadi ketemu di kafe Vinewood?',
    maxInputLength: 120,
    latestMessage: {
      sender: 'Siti Rahma',
      timestamp: '16:48',
      body: 'Kabari ya kalau sudah selesai shift di toko.',
    },
  },
};

export const PREVIEW_PHONE_BANK: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'bank',
  banner: null,
  bank: {
    scrollOffset: 0,
    totalCount: 5,
    visibleRows: 6,
    transactions: [
      { id: 1, title: 'Gaji Shift Kasir 24/7', delta: 1450, timestamp: '18:15' },
      { id: 2, title: 'Restok Gudang Toko #2', delta: -620, timestamp: '16:40' },
      { id: 3, title: 'Setor Tunai ATM', delta: 2000, timestamp: '14:10' },
      { id: 4, title: 'Sewa Apartemen Eclipse', delta: -1200, timestamp: '09:00' },
      { id: 5, title: 'Jual Hasil Pancing', delta: 485, timestamp: '07:25' },
    ],
  },
};

export const PREVIEW_PHONE_SETTINGS: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'settings',
  banner: null,
  settings: {
    selectedIndex: 2,
    silentMode: false,
    airplaneMode: false,
    wallpaperName: 'Matcha Noir',
    toneName: 'Soft Chime',
  },
};

export const PREVIEW_PHONE_BANNER: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: false,
  screen: 'home',
  banner: {
    sender: 'Budi Santoso',
    preview: 'Bro, stok barang baru sudah turun di Del Perro.',
  },
};

export const PREVIEW_PHONE_CONTACTS: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'contacts_list',
  banner: null,
  contacts: {
    selectedIndex: 0,
    totalCount: 3,
    items: [
      {
        index: 0,
        name: 'Siti Rahma',
        occupation: 'Barista Vinewood',
        phoneNumber: '555-0148',
        relationshipStage: 2,
        trustScore: 34,
        affectionScore: 78,
        memorySummary: 'Suka kopi susu gula aren di malam hari.',
      },
      {
        index: 1,
        name: 'Budi Santoso',
        occupation: 'Mekanik',
        phoneNumber: '555-0194',
        relationshipStage: 0,
        trustScore: 22,
        affectionScore: 0,
        memorySummary: 'Kenalan bengkel di area La Mesa.',
      },
      {
        index: 2,
        name: 'Dina Laras',
        occupation: 'Kasir 24/7',
        phoneNumber: '555-0172',
        relationshipStage: 1,
        trustScore: 14,
        affectionScore: 25,
        memorySummary: '',
      },
    ],
  },
};

export const PREVIEW_PHONE_CALL: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'active_call',
  banner: null,
  call: {
    contactName: 'Siti Rahma',
    occupation: 'Barista Vinewood',
    phoneNumber: '555-0148',
    phase: 'connected',
    statusText: 'TERSAMBUNG  01:24',
    elapsedSeconds: 84,
    lastPlayerLine: 'Lagi di mana sekarang? Mau ketemu?',
    waitingAi: false,
    npcLine: 'Aku baru selesai shift nih, boleh banget ketemuan di dekat Legion Square!',
    isTyping: false,
    inputBuffer: '',
    maxInputLength: 120,
    actionIndex: 0,
    meetRequested: false,
  },
};

export const PREVIEW_PHONE_BROWSER: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  landscape: true,
  interactiveOpen: true,
  screen: 'browser_home',
  banner: null,
  browserHome: {
    ownedProperties: 1,
    rentedProperties: 1,
    totalProperties: 8,
    managedBusinesses: 1,
    totalBusinesses: 6,
  },
};

export const PREVIEW_PHONE_PROPERTY: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  landscape: false,
  interactiveOpen: false,
  screen: 'property_list',
  banner: null,
  propertyList: {
    tabIndex: 0,
    ownedProperties: 1,
    rentedProperties: 1,
    managedBusinesses: 1,
    selectedIndex: 0,
    totalCount: 3,
    items: [
      {
        index: 0,
        title: 'Eclipse Towers Apt 31',
        badge: 'MILIK',
        badgeTone: 'success',
        subLine: 'Stash 40 slot  |  120 kg',
        bottomLine: 'Kepemilikan Permanen',
        bottomTone: 'success',
        price: 125000,
        priceLabel: 'Milik Permanen',
        pillText: 'Aset Aktif',
        canRent: true,
        canBuy: true,
        owned: true,
        rented: false,
        hasEvent: false,
        stashSlots: 40,
        code: 'D8-01',
      },
      {
        index: 1,
        title: 'Del Perro Heights #7',
        badge: 'SEWA',
        badgeTone: 'warning',
        subLine: 'Stash 28 slot  |  85 kg',
        bottomLine: 'Sisa sewa: 2 hari 14 jam',
        bottomTone: 'muted',
        price: 68000,
        priceLabel: '$68,000',
        pillText: 'Sisa 2 hari 14 jam',
        canRent: true,
        canBuy: true,
        owned: false,
        rented: true,
        hasEvent: false,
        stashSlots: 28,
        code: 'D8-02',
      },
      {
        index: 2,
        title: 'Integrity Way Apt 28',
        badge: 'SEWA/BELI',
        badgeTone: 'muted',
        subLine: 'Stash 32 slot  |  95 kg',
        bottomLine: 'Sewa $1,200/7h  |  Beli $85,000',
        bottomTone: 'muted',
        price: 85000,
        priceLabel: '$85,000',
        pillText: 'Sewa $1,200/7h',
        canRent: true,
        canBuy: true,
        owned: false,
        rented: false,
        hasEvent: false,
        stashSlots: 32,
        code: 'D8-03',
      },
    ],
    selectedProperty: {
      id: 'eclipse_towers_31',
      name: 'Eclipse Towers Apt 31',
      statusBadge: 'MILIK PERMANEN',
      statusTone: 'success',
      stashSlots: 40,
      stashMaxWeightKg: 120,
      rentText: '$2,400 / 7 hari',
      buyText: '$125,000',
      canRent: true,
      canBuy: true,
      actions: [
        { kind: 'view', label: 'Tandai GPS Lokasi', tone: 'cyan', canAfford: true },
      ],
    },
    selectedBusiness: null,
  },
};

export const PREVIEW_PHONE_GANGS: OverlayPhoneState = {
  ...BASE_PREVIEW,
  visible: true,
  screen: 'gangs_hub',
  banner: null,
  gangsHub: {
    available: true,
    hasGang: true,
    gangName: 'The Families',
    tabIndex: 1,
    selectedIndex: 0,
    map: {
      selectedIdx: 0,
      totalCount: 12,
      selectedTitle: '[HQ] Chamberlain Hills',
      isHq: true,
      ownerName: 'The Families',
      level: 3,
      incomePerCycle: 1800,
      statusLine: 'Markas HQ milikmu (Income 2x aktif)',
      statusTone: 'success',
      actionLabel: 'Upgrade ($4,500)',
      playerPos: { x: 46, y: 54 },
      zones: [
        { x: 35, y: 36, w: 28, h: 26, cx: 49, cy: 49, color: '#22c55e', selected: true, marker: 'HQ' },
        { x: 64, y: 38, w: 24, h: 24, cx: 76, cy: 50, color: '#a855f7', selected: false, marker: 'ATK' },
        { x: 12, y: 42, w: 21, h: 22, cx: 22, cy: 53, color: '#eab308', selected: false, marker: 'LK' },
      ],
    },
  },
};
