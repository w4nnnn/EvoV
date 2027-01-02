export type CashierCheckoutStep =
  | 'scanning'
  | 'id_verification'
  | 'cash_payment'
  | 'edc_payment';

export type CashierPaymentMethod = 'cash' | 'edc';

export interface OverlayCashierShiftHudState {
  storeName: string;
  isNightShift: boolean;
  nightBonus: number;
  statusLine: string;
  wagesEarned: number;
  tipsEarned: number;
  customersServed: number;
  currentStreak: number;
}

export interface OverlayCashierCartItem {
  itemName: string;
  label: string;
  icon: string;
  quantity: number;
  subtotal: number;
  barcode: string;
  isAgeRestricted: boolean;
  isScanned: boolean;
  isRejected: boolean;
}

export interface OverlayCashierIdCard {
  fullName: string;
  serialNumber: string;
  dobDisplay: string;
  expiryDisplay: string;
  currentYear: number;
}

export interface OverlayCashierCashBill {
  value: number;
  serialNumber: string;
  isCounterfeit: boolean;
}

export interface OverlayCashierOrderState {
  step: CashierCheckoutStep;
  paymentMethod: CashierPaymentMethod;
  items: OverlayCashierCartItem[];
  activeTotalPrice: number;
  cashTendered: number;
  activeExpectedChange: number;
  isKeepTheChangeActive: boolean;
  activeTipAmount: number;
  cashBills: OverlayCashierCashBill[];
  cashDrawerDenominations: number[];
  idCard?: OverlayCashierIdCard | null;
}

export interface OverlayCashierReportState {
  storeName: string;
  endReasonLabel: string;
  grade: string;
  customersServed: number;
  accurateCount: number;
  accuracyPercent: number;
  bestStreak: number;
  durationDisplay: string;
  wagesEarned: number;
  wageDestination: string;
  tipsEarned: number;
  tippedCustomersCount: number;
  tipDestination: string;
  totalEarned: number;
  idChecksCorrect: number;
  counterfeitsCaught: number;
}

export interface OverlayCashierShiftState {
  mode: 'checkout' | 'report';
  storeName: string;
  isNightShift: boolean;
  nightBonus: number;
  wagesEarned: number;
  tipsEarned: number;
  customersServed: number;
  currentStreak: number;
  notice?: string;
  noticeIsPositive?: boolean;
  order?: OverlayCashierOrderState | null;
  report?: OverlayCashierReportState | null;
}

const DEFAULT_DENOMS = [50, 20, 10, 5, 1];

const BASE_SHIFT_META = {
  storeName: '24/7 SUPERMARKET - INNOCENCE BLVD',
  isNightShift: true,
  nightBonus: 15,
  wagesEarned: 185,
  tipsEarned: 24,
  customersServed: 6,
  currentStreak: 4,
};

export const PREVIEW_CASHIER_HUD: OverlayCashierShiftHudState = {
  storeName: '24/7 SUPERMARKET - INNOCENCE BLVD',
  isNightShift: true,
  nightBonus: 15,
  statusLine: 'Pelanggan sedang memilih barang...',
  wagesEarned: 185,
  tipsEarned: 24,
  customersServed: 6,
  currentStreak: 4,
};

export const PREVIEW_CASHIER_SCAN: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'checkout',
  order: {
    step: 'scanning',
    paymentMethod: 'cash',
    items: [
      {
        itemName: 'burger',
        label: 'Burger Keju',
        icon: 'burger',
        quantity: 2,
        subtotal: 24,
        barcode: '89927410021',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
      {
        itemName: 'energy_drink',
        label: 'Minuman Energi',
        icon: 'energy_drink',
        quantity: 1,
        subtotal: 12,
        barcode: '89927410088',
        isAgeRestricted: false,
        isScanned: false,
        isRejected: false,
      },
      {
        itemName: 'painkillers',
        label: 'Obat Pereda Nyeri',
        icon: 'painkillers',
        quantity: 1,
        subtotal: 35,
        barcode: '89927410921',
        isAgeRestricted: true,
        isScanned: false,
        isRejected: false,
      },
    ],
    activeTotalPrice: 24,
    cashTendered: 0,
    activeExpectedChange: 0,
    isKeepTheChangeActive: false,
    activeTipAmount: 0,
    cashBills: [],
    cashDrawerDenominations: DEFAULT_DENOMS,
  },
};

export const PREVIEW_CASHIER_ID: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'checkout',
  notice: 'Barang 21+! Periksa KTP pelanggan di bawah.',
  noticeIsPositive: false,
  order: {
    step: 'id_verification',
    paymentMethod: 'cash',
    items: [
      {
        itemName: 'burger',
        label: 'Burger Keju',
        icon: 'burger',
        quantity: 2,
        subtotal: 24,
        barcode: '89927410021',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
      {
        itemName: 'painkillers',
        label: 'Obat Pereda Nyeri',
        icon: 'painkillers',
        quantity: 1,
        subtotal: 35,
        barcode: '89927410921',
        isAgeRestricted: true,
        isScanned: true,
        isRejected: false,
      },
    ],
    activeTotalPrice: 59,
    cashTendered: 0,
    activeExpectedChange: 0,
    isKeepTheChangeActive: false,
    activeTipAmount: 0,
    cashBills: [],
    cashDrawerDenominations: DEFAULT_DENOMS,
    idCard: {
      fullName: 'MARCUS HENDERSON',
      serialNumber: 'SA-8841-2904',
      dobDisplay: '14/08/2003',
      expiryDisplay: '14/08/2029',
      currentYear: 2027,
    },
  },
};

export const PREVIEW_CASHIER_CASH: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'checkout',
  order: {
    step: 'cash_payment',
    paymentMethod: 'cash',
    items: [
      {
        itemName: 'burger',
        label: 'Burger Keju',
        icon: 'burger',
        quantity: 2,
        subtotal: 24,
        barcode: '89927410021',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
      {
        itemName: 'coffee',
        label: 'Kopi Panas',
        icon: 'coffee',
        quantity: 1,
        subtotal: 9,
        barcode: '89927410045',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
    ],
    activeTotalPrice: 33,
    cashTendered: 70,
    activeExpectedChange: 37,
    isKeepTheChangeActive: false,
    activeTipAmount: 0,
    cashBills: [
      { value: 50, serialNumber: 'LS 49201841 A', isCounterfeit: false },
      { value: 20, serialNumber: 'LS 77102944 X', isCounterfeit: true },
    ],
    cashDrawerDenominations: DEFAULT_DENOMS,
  },
};

export const PREVIEW_CASHIER_TIP: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'checkout',
  order: {
    step: 'cash_payment',
    paymentMethod: 'cash',
    items: [
      {
        itemName: 'snack',
        label: 'Keripik Kentang',
        icon: 'snack',
        quantity: 2,
        subtotal: 14,
        barcode: '89927410033',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
      {
        itemName: 'water',
        label: 'Air Mineral',
        icon: 'water',
        quantity: 1,
        subtotal: 4,
        barcode: '89927410011',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
    ],
    activeTotalPrice: 18,
    cashTendered: 25,
    activeExpectedChange: 0,
    isKeepTheChangeActive: true,
    activeTipAmount: 7,
    cashBills: [
      { value: 20, serialNumber: 'LS 58201102 B', isCounterfeit: false },
      { value: 5, serialNumber: 'LS 30984112 C', isCounterfeit: false },
    ],
    cashDrawerDenominations: DEFAULT_DENOMS,
  },
};

export const PREVIEW_CASHIER_EDC: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'checkout',
  order: {
    step: 'edc_payment',
    paymentMethod: 'edc',
    items: [
      {
        itemName: 'medkit',
        label: 'Kotak P3K',
        icon: 'medkit',
        quantity: 1,
        subtotal: 85,
        barcode: '89927410501',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
      {
        itemName: 'water',
        label: 'Air Mineral',
        icon: 'water',
        quantity: 2,
        subtotal: 8,
        barcode: '89927410011',
        isAgeRestricted: false,
        isScanned: true,
        isRejected: false,
      },
    ],
    activeTotalPrice: 93,
    cashTendered: 0,
    activeExpectedChange: 0,
    isKeepTheChangeActive: false,
    activeTipAmount: 0,
    cashBills: [],
    cashDrawerDenominations: DEFAULT_DENOMS,
  },
};

export const PREVIEW_CASHIER_REPORT: OverlayCashierShiftState = {
  ...BASE_SHIFT_META,
  mode: 'report',
  report: {
    storeName: '24/7 SUPERMARKET - INNOCENCE BLVD',
    endReasonLabel: 'Shift selesai',
    grade: 'S',
    customersServed: 8,
    accurateCount: 8,
    accuracyPercent: 100,
    bestStreak: 8,
    durationDisplay: '06m 42d',
    wagesEarned: 240,
    wageDestination: 'Maze Bank',
    tipsEarned: 31,
    tippedCustomersCount: 4,
    tipDestination: 'Tunai',
    totalEarned: 271,
    idChecksCorrect: 3,
    counterfeitsCaught: 2,
  },
};
