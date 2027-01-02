export interface OverlayStudioOutfitSlot {
  id: number;
  label: string;
  isProp: boolean;
  drawable: number;
  maxDrawables: number;
  texture: number;
  maxTextures: number;
}

export interface OverlayStudioHeritage {
  shapeFirst: number;
  shapeSecond: number;
  skinFirst: number;
  skinSecond: number;
  shapeMix: number;
  skinMix: number;
  maxParentId: number;
}

export interface OverlayStudioHair {
  drawable: number;
  maxDrawables: number;
  texture: number;
  maxTextures: number;
  color: number;
  highlightColor: number;
  eyeColor: number;
  maxEyeColor: number;
  hairPalette: string[];
  makeupPalette: string[];
}

export interface OverlayStudioOverlaySlot {
  slotIndex: number;
  colorType: number;
  styleIndex: number; // -1 = Mati
  maxStyles: number;
  opacity: number;
  color: number;
}

export interface OverlayStudioState {
  type: 'studio_state';
  visible: boolean;
  isEditMode: boolean;
  isUndressPreview: boolean;
  activeTab: number;
  cameraFocus: 'full' | 'face';
  name: string;
  isFemale: boolean;
  spawnIndex: number;
  spawnCount: number;
  spawnLabel: string;
  presetIndex: number;
  presetCount: number;
  presetLabel: string;
  heritage: OverlayStudioHeritage;
  morphs: number[];
  hair: OverlayStudioHair;
  overlay: OverlayStudioOverlaySlot;
  outfit: OverlayStudioOutfitSlot[];
  cursor?: [number, number, number, number, number];
}

export const STUDIO_TABS = [
  'Identitas',
  'Keturunan',
  'Wajah',
  'Rambut',
  'Pakaian',
] as const;

export const FACE_GRID_ZONES = [
  { id: 'nose-tip', label: 'Ujung Hidung', xLabel: 'Lebar', yLabel: 'Tinggi', xIndex: 0, yIndex: 1 },
  { id: 'nose-bridge', label: 'Batang Hidung', xLabel: 'Panjang', yLabel: 'Turun', xIndex: 2, yIndex: 4 },
  { id: 'brows', label: 'Alis', xLabel: 'Maju', yLabel: 'Tinggi', xIndex: 7, yIndex: 6 },
  { id: 'cheeks', label: 'Tulang Pipi', xLabel: 'Lebar', yLabel: 'Tinggi', xIndex: 9, yIndex: 8 },
  { id: 'jaw', label: 'Rahang', xLabel: 'Lebar', yLabel: 'Mundur', xIndex: 13, yIndex: 14 },
  { id: 'chin', label: 'Dagu', xLabel: 'Lebar', yLabel: 'Panjang', xIndex: 17, yIndex: 16 },
] as const;

export const FINE_MORPH_SLIDERS = [
  { index: 3, label: 'Tinggi Tulang Hidung' },
  { index: 5, label: 'Kemiringan Hidung' },
  { index: 10, label: 'Lebar Pipi' },
  { index: 11, label: 'Bukaan Mata' },
  { index: 12, label: 'Ketebalan Bibir' },
  { index: 15, label: 'Turun Dagu' },
  { index: 18, label: 'Belahan Dagu' },
  { index: 19, label: 'Ketebalan Leher' },
] as const;

export const OVERLAY_SLOT_INFOS = [
  { slot: 0, label: 'Noda Wajah', colorType: 0 },
  { slot: 1, label: 'Jenggot & Kumis', colorType: 1 },
  { slot: 2, label: 'Alis', colorType: 1 },
  { slot: 3, label: 'Penuaan', colorType: 0 },
  { slot: 4, label: 'Riasan', colorType: 2 },
  { slot: 5, label: 'Perona Pipi', colorType: 2 },
  { slot: 6, label: 'Tekstur Kulit', colorType: 0 },
  { slot: 7, label: 'Noda Matahari', colorType: 0 },
  { slot: 8, label: 'Lipstik', colorType: 2 },
  { slot: 9, label: 'Tahi Lalat & Bintik', colorType: 0 },
  { slot: 10, label: 'Bulu Dada', colorType: 1 },
  { slot: 11, label: 'Noda Tubuh', colorType: 0 },
  { slot: 12, label: 'Noda Tubuh Tambahan', colorType: 0 },
] as const;

const PREVIEW_HAIR_PALETTE = [
  '#1c1f21', '#272a2c', '#312e2c', '#35261c', '#4b321f', '#5c3b24',
  '#6d4c35', '#6b503b', '#765c45', '#7f684e', '#99815d', '#a79369',
  '#af9c70', '#bba063', '#d6b97b', '#dac38e', '#9f7f59', '#845039',
  '#682b1f', '#61120c', '#640f0a', '#7c140f', '#a02e19', '#b64b28',
  '#a2502f', '#aa4e2b', '#626262', '#808080', '#aaaaaa', '#c5c5c5',
  '#463955', '#5a3f6b', '#763c76', '#ed74e3', '#eb4b93', '#f299bc',
];

const PREVIEW_MAKEUP_PALETTE = [
  '#992532', '#c8395d', '#bd516c', '#b8637a', '#a6526b', '#b1434c',
  '#7f3133', '#a4645d', '#c18779', '#cba096', '#c6918f', '#ab6f63',
  '#b06050', '#a84c33', '#b47178', '#ca7f92', '#ed9cbe', '#e775a4',
  '#de3e81', '#b34c6e', '#712739', '#4f1f2a', '#aa222f', '#de2034',
];

export const PREVIEW_STUDIO_STATE: OverlayStudioState = {
  type: 'studio_state',
  visible: true,
  isEditMode: false,
  isUndressPreview: false,
  activeTab: 0,
  cameraFocus: 'full',
  name: 'Raka Pratama',
  isFemale: false,
  spawnIndex: 0,
  spawnCount: 4,
  spawnLabel: 'Pelabuhan Los Santos',
  presetIndex: 0,
  presetCount: 5,
  presetLabel: 'Jalanan Kasual',
  heritage: {
    shapeFirst: 4,
    shapeSecond: 21,
    skinFirst: 4,
    skinSecond: 21,
    shapeMix: 0.45,
    skinMix: 0.5,
    maxParentId: 45,
  },
  morphs: new Array(20).fill(0),
  hair: {
    drawable: 12,
    maxDrawables: 74,
    texture: 0,
    maxTextures: 4,
    color: 1,
    highlightColor: 4,
    eyeColor: 2,
    maxEyeColor: 31,
    hairPalette: PREVIEW_HAIR_PALETTE,
    makeupPalette: PREVIEW_MAKEUP_PALETTE,
  },
  overlay: {
    slotIndex: 1,
    colorType: 1,
    styleIndex: 3,
    maxStyles: 29,
    opacity: 0.75,
    color: 1,
  },
  outfit: [
    { id: 11, label: 'Atasan / Jaket', isProp: false, drawable: 15, maxDrawables: 320, texture: 0, maxTextures: 8 },
    { id: 1, label: 'Masker', isProp: false, drawable: 0, maxDrawables: 180, texture: 0, maxTextures: 4 },
    { id: 8, label: 'Kaus Dalam', isProp: false, drawable: 15, maxDrawables: 140, texture: 0, maxTextures: 6 },
    { id: 3, label: 'Lengan / Badan', isProp: false, drawable: 15, maxDrawables: 160, texture: 0, maxTextures: 4 },
    { id: 4, label: 'Celana', isProp: false, drawable: 21, maxDrawables: 130, texture: 0, maxTextures: 6 },
    { id: 6, label: 'Sepatu', isProp: false, drawable: 34, maxDrawables: 95, texture: 0, maxTextures: 6 },
    { id: 7, label: 'Aksesoris', isProp: false, drawable: 0, maxDrawables: 110, texture: 0, maxTextures: 4 },
    { id: 0, label: 'Topi', isProp: true, drawable: -1, maxDrawables: 120, texture: 0, maxTextures: 6 },
    { id: 1, label: 'Kacamata', isProp: true, drawable: -1, maxDrawables: 35, texture: 0, maxTextures: 6 },
  ],
};
