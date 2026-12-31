import React, { useEffect } from 'react';
import { useEvoVBridge } from './hooks/useEvoVBridge';
import { SurvivalHud } from './components/SurvivalHud';
import { InventoryOverlay } from './components/InventoryOverlay';
import { BottomFeedbackDock, NotificationToastStack } from './components/ToastOverlay';
import './styles/inventory.css';

const PRELOAD_INVENTORY_ICONS: readonly string[] = [
  'cash', 'dirty_money', 'armor', 'bandage', 'medkit', 'painkillers',
  'burger', 'water', 'coffee', 'energy_drink', 'snack',
  'weapon_pistol', 'weapon_smg', 'weapon_microsmg', 'weapon_carbinerifle',
  'weapon_assaultrifle', 'weapon_pumpshotgun', 'weapon_sniperrifle',
  'weapon_stungun', 'weapon_knife', 'weapon_bat', 'weapon_crowbar', 'weapon_flashlight',
  'ammo_pistol', 'ammo_smg', 'ammo_rifle', 'ammo_shotgun',
  'phone', 'radio', 'id_card', 'car_key', 'apartment_key', 'business_keycard',
  'lockpick', 'handcuffs', 'rope', 'repair_kit', 'jerrycan', 'briefcase', 'cargo_box',
  'fishing_rod', 'fishing_bait', 'fishing_bait_chum', 'fishing_bait_dough',
  'fishing_bait_glow', 'fishing_bait_shrimp',
  'fish_bass', 'fish_carp', 'fish_catfish', 'fish_crab', 'fish_hammerhead',
  'fish_lobster', 'fish_mackerel', 'fish_mahimahi', 'fish_marlin', 'fish_octopus',
  'fish_pike', 'fish_salmon', 'fish_sea_turtle', 'fish_snapper', 'fish_stingray',
  'fish_sturgeon', 'fish_swordfish', 'fish_tiger_shark', 'fish_trout', 'fish_tuna',
  'fish_loot_boot', 'fish_loot_bottle', 'fish_loot_case', 'fish_loot_chest',
  'fish_loot_coin', 'fish_loot_pearl', 'fish_loot_watch',
];

const preloadedImages: HTMLImageElement[] = [];
let iconsPreloadStarted = false;

function startBackgroundIconPreload(): void {
  if (iconsPreloadStarted) return;
  iconsPreloadStarted = true;

  let index = 0;
  const BATCH_SIZE = 6;

  const loadBatch = () => {
    const end = Math.min(index + BATCH_SIZE, PRELOAD_INVENTORY_ICONS.length);
    for (; index < end; index += 1) {
      const img = new Image();
      img.decoding = 'async';
      img.src = `./icons/inventory/${PRELOAD_INVENTORY_ICONS[index]}.png`;
      if (typeof img.decode === 'function') {
        img.decode().catch(() => {});
      }
      preloadedImages.push(img);
    }
    if (index < PRELOAD_INVENTORY_ICONS.length) {
      window.setTimeout(loadBatch, 60);
    }
  };

  window.setTimeout(loadBatch, 250);
}

export const App: React.FC = () => {
  const { hud, inventory, sendCommand } = useEvoVBridge();
  const inSandbox = Boolean(hud?.sandbox || inventory?.sandbox);

  useEffect(() => {
    if (inSandbox) {
      startBackgroundIconPreload();
    }
  }, [inSandbox]);

  if (inventory && inventory.sandbox && inventory.interactiveOpen) {
    return (
      <>
        <InventoryOverlay inventory={inventory} onSendCommand={sendCommand} />
        <NotificationToastStack toasts={hud?.toasts} placement="top-center" />
        <BottomFeedbackDock
          itemToasts={hud?.itemToasts}
          actionProgress={hud?.actionProgress}
        />
      </>
    );
  }

  if (!hud || !hud.sandbox) {
    return null;
  }

  return <SurvivalHud hud={hud} />;
};
