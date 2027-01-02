import type { OverlayCashierShiftState } from './cashier';

export interface OverlayInventoryItem {
  slot: number;
  defName: string;
  label: string;
  description: string;
  type: 'item' | 'weapon' | 'ammo' | 'consumable' | string;
  icon: string;
  amount: number;
  weightGrams: number;
  maxStack: number;
  unique: boolean;
  useable: boolean;
  equipped: boolean;
  serial: string;
  ammo: number;
  durability?: number | null;
  heal: number;
  armor: number;
  hunger: number;
  thirst: number;
  energy: number;
}

export interface OverlayContainerState {
  mode: 'stash' | 'loot' | string;
  title: string;
  maxSlots: number;
  weightGrams: number;
  maxWeightGrams: number;
  supportsPartial: boolean;
  npcCash: number;
  notice?: string;
  items: OverlayInventoryItem[];
}

export interface OverlayRetailShopOffer {
  itemName: string;
  label: string;
  category: 'FOOD' | 'MEDICAL' | 'UTILITY' | 'ALL' | string;
  icon: string;
  price: number;
  weightGrams: number;
  maxPerPurchase: number;
  effects: string;
  description: string;
  stock: number;
  capacity: number;
}

export interface OverlayRetailShopState {
  storeId: string;
  title: string;
  isPharmacy: boolean;
  notice?: string;
  noticeIsError?: boolean;
  offers: OverlayRetailShopOffer[];
}

export interface OverlayFishingFishEntry {
  itemName: string;
  label: string;
  icon: string;
  description: string;
  tier: string;
  isIllegal: boolean;
  quantity: number;
  unitPrice: number;
  trophyCount: number;
  totalPayout: number;
}

export interface OverlayFishingBaitEntry {
  itemName: string;
  label: string;
  icon: string;
  description: string;
  unitPrice: number;
  ownedQuantity: number;
  dirtyOnly: boolean;
}

export interface OverlayFishingUpgradeEntry {
  kind: 'Rod' | 'Line' | 'Hook' | 'Bobber' | string;
  displayName: string;
  currentLevel: number;
  shopMaxLevel: number;
  displayMaxLevel: number;
  isMax: boolean;
  tierName: string;
  nextTierName: string;
  currentBonus: string;
  nextBonus: string;
  cost: number;
  dirtyOnly: boolean;
}

export interface OverlayFishingShopState {
  buyerName: string;
  isIllegalFence: boolean;
  dirtyMoney: number;
  totalFishCount: number;
  totalFishPayout: number;
  notice?: string;
  noticeIsError?: boolean;
  fish: OverlayFishingFishEntry[];
  baits: OverlayFishingBaitEntry[];
  upgrades: OverlayFishingUpgradeEntry[];
}

export interface OverlayInventoryState {
  type: 'inventory_state';
  sandbox: boolean;
  interactiveOpen: boolean;
  cursor?: [number, number, number, number, number];
  maxSlots: number;
  weightGrams: number;
  maxWeightGrams: number;
  infiniteMode: boolean;
  cash: number;
  bank: number;
  equippedSlot: number;
  hotbar: number[];
  items: OverlayInventoryItem[];
  container?: OverlayContainerState | null;
  shop?: OverlayRetailShopState | null;
  fishingShop?: OverlayFishingShopState | null;
  cashierShift?: OverlayCashierShiftState | null;
}

export const PREVIEW_INVENTORY_STATE: OverlayInventoryState = {
  type: 'inventory_state',
  sandbox: true,
  interactiveOpen: true,
  maxSlots: 30,
  weightGrams: 14650,
  maxWeightGrams: 45000,
  infiniteMode: false,
  cash: 4250,
  bank: 28900,
  equippedSlot: 0,
  hotbar: [0, 1, 2, 3, -1],
  items: [
    {
      slot: 0,
      defName: 'pistol',
      label: '9mm Pistol',
      description: 'Pistol semi-otomatis ringan untuk pertahanan jarak dekat.',
      type: 'weapon',
      icon: 'pistol',
      amount: 1,
      weightGrams: 1850,
      maxStack: 1,
      unique: true,
      useable: true,
      equipped: true,
      serial: 'EVV-8492A',
      ammo: 12,
      durability: 86,
      heal: 0,
      armor: 0,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
    {
      slot: 1,
      defName: 'burger',
      label: 'Bleeder Burger',
      description: 'Burger daging hangat yang cepat mengembalikan rasa lapar.',
      type: 'consumable',
      icon: 'burger',
      amount: 6,
      weightGrams: 350,
      maxStack: 20,
      unique: false,
      useable: true,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 10,
      armor: 0,
      hunger: 38,
      thirst: -5,
      energy: 8,
    },
    {
      slot: 2,
      defName: 'water',
      label: 'Air Mineral',
      description: 'Botol air dingin untuk menyegarkan dahaga.',
      type: 'consumable',
      icon: 'water',
      amount: 8,
      weightGrams: 500,
      maxStack: 20,
      unique: false,
      useable: true,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 0,
      armor: 0,
      hunger: 0,
      thirst: 42,
      energy: 5,
    },
    {
      slot: 3,
      defName: 'bandage',
      label: 'Perban Medis',
      description: 'Menghentikan pendarahan dan memulihkan sebagian kesehatan.',
      type: 'consumable',
      icon: 'bandage',
      amount: 4,
      weightGrams: 150,
      maxStack: 15,
      unique: false,
      useable: true,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 35,
      armor: 0,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
    {
      slot: 4,
      defName: 'ammo_pistol',
      label: 'Peluru 9mm',
      description: 'Amunisi cadangan untuk semua pistol kaliber 9mm.',
      type: 'ammo',
      icon: 'ammo_pistol',
      amount: 48,
      weightGrams: 25,
      maxStack: 250,
      unique: false,
      useable: false,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 0,
      armor: 0,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
    {
      slot: 5,
      defName: 'armor',
      label: 'Rompi Kevlar',
      description: 'Pelindung tubuh ringan untuk menahan tembakan kaliber kecil.',
      type: 'consumable',
      icon: 'armor',
      amount: 2,
      weightGrams: 2400,
      maxStack: 5,
      unique: false,
      useable: true,
      equipped: false,
      serial: '',
      ammo: 0,
      durability: 54,
      heal: 0,
      armor: 50,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
    {
      slot: 6,
      defName: 'cash',
      label: 'Uang Tunai',
      description: 'Uang tunai Dolar AS yang dibawa langsung di tas.',
      type: 'item',
      icon: 'cash',
      amount: 4250,
      weightGrams: 0,
      maxStack: 0,
      unique: false,
      useable: false,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 0,
      armor: 0,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
    {
      slot: 7,
      defName: 'car_key',
      label: 'Kunci Kendaraan',
      description: 'Kunci pintar untuk mengunci dan membuka kendaraan pribadi.',
      type: 'item',
      icon: 'car_key',
      amount: 1,
      weightGrams: 80,
      maxStack: 1,
      unique: false,
      useable: true,
      equipped: false,
      serial: '',
      ammo: 0,
      heal: 0,
      armor: 0,
      hunger: 0,
      thirst: 0,
      energy: 0,
    },
  ],
};
