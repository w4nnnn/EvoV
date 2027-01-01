import React, { useEffect, useState } from 'react';
import { useEvoVBridge } from './hooks/useEvoVBridge';
import { SurvivalHud } from './components/SurvivalHud';
import { InventoryOverlay } from './components/InventoryOverlay';
import { ContainerOverlay } from './components/ContainerOverlay';
import { NpcOverlay } from './components/NpcOverlay';
import { NpcTradeOverlay } from './components/NpcTradeOverlay';
import { BottomFeedbackDock, NotificationToastStack } from './components/ToastOverlay';
import {
  PREVIEW_NPC_CHAT_STATE,
  PREVIEW_NPC_HAGGLE_STATE,
  PREVIEW_NPC_HOSTILE_STATE,
  PREVIEW_NPC_STATE,
  PREVIEW_NPC_SUBMENU_STATE,
  PREVIEW_NPC_TRADE_STATE,
} from './types/npc';
import './styles/inventory.css';
import './styles/npc.css';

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
let iconsPreloadPaused = false;

function startBackgroundIconPreload(): void {
  if (iconsPreloadStarted) return;
  iconsPreloadStarted = true;

  let index = 0;
  const BATCH_SIZE = 3;

  const loadBatch = () => {
    if (iconsPreloadPaused) {
      window.setTimeout(loadBatch, 200);
      return;
    }
    const end = Math.min(index + BATCH_SIZE, PRELOAD_INVENTORY_ICONS.length);
    for (; index < end; index += 1) {
      const img = new Image();
      img.decoding = 'async';
      img.src = `./icons/inventory/${PRELOAD_INVENTORY_ICONS[index]}.png`;
      preloadedImages.push(img);
    }
    if (index < PRELOAD_INVENTORY_ICONS.length) {
      window.setTimeout(loadBatch, 120);
    }
  };

  window.setTimeout(loadBatch, 1500);
}

type NpcPreviewPreset = 'full' | 'submenu' | 'hostile' | 'chat' | 'trade' | 'haggle';

export const App: React.FC = () => {
  const { hud, inventory, npc, setNpc, isNpcPreview, sendCommand } = useEvoVBridge();
  const [npcPreset, setNpcPreset] = useState<NpcPreviewPreset>('full');
  const inSandbox = Boolean(hud?.sandbox || inventory?.sandbox || npc?.sandbox);

  useEffect(() => {
    iconsPreloadPaused = Boolean(inventory?.interactiveOpen || npc?.trade);
  }, [inventory?.interactiveOpen, npc?.trade]);

  useEffect(() => {
    if (inSandbox) {
      startBackgroundIconPreload();
    }
  }, [inSandbox]);

  useEffect(() => {
    if (!isNpcPreview) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
      e.preventDefault();
      setNpc((prev) => {
        const delta = e.key === 'ArrowDown' ? 1 : -1;
        if (prev?.trade) {
          const len =
            prev.trade.mode === 'picker'
              ? prev.trade.items.length
              : prev.trade.options.length;
          if (len === 0) return prev;
          return {
            ...prev,
            trade: {
              ...prev.trade,
              selectedIndex: (prev.trade.selectedIndex + delta + len) % len,
            },
          };
        }
        if (!prev?.menu || prev.menu.items.length === 0) return prev;
        const len = prev.menu.items.length;
        return {
          ...prev,
          menu: {
            ...prev.menu,
            selectedIndex: (prev.menu.selectedIndex + delta + len) % len,
          },
        };
      });
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isNpcPreview, setNpc]);

  const selectNpcPreset = (preset: NpcPreviewPreset) => {
    setNpcPreset(preset);
    if (preset === 'full') setNpc(PREVIEW_NPC_STATE);
    else if (preset === 'submenu') setNpc(PREVIEW_NPC_SUBMENU_STATE);
    else if (preset === 'chat') setNpc(PREVIEW_NPC_CHAT_STATE);
    else if (preset === 'trade') setNpc(PREVIEW_NPC_TRADE_STATE);
    else if (preset === 'haggle') setNpc(PREVIEW_NPC_HAGGLE_STATE);
    else setNpc(PREVIEW_NPC_HOSTILE_STATE);
  };

  if (inventory && inventory.sandbox && inventory.interactiveOpen) {
    return (
      <>
        {inventory.container ? (
          <ContainerOverlay
            inventory={inventory}
            container={inventory.container}
            onSendCommand={sendCommand}
          />
        ) : (
          <InventoryOverlay inventory={inventory} onSendCommand={sendCommand} />
        )}
        <NotificationToastStack toasts={hud?.toasts} placement="top-center" />
        <BottomFeedbackDock
          actionProgress={hud?.actionProgress}
        />
      </>
    );
  }

  if (npc && npc.sandbox && npc.trade) {
    return (
      <>
        <NpcTradeOverlay trade={npc.trade} onSendCommand={sendCommand} />
        <NotificationToastStack toasts={hud?.toasts} placement="top-center" />
        <BottomFeedbackDock
          actionProgress={hud?.actionProgress}
        />
      </>
    );
  }

  if (!hud || !hud.sandbox) {
    return null;
  }

  return (
    <>
      <SurvivalHud hud={hud} />
      <NpcOverlay npc={npc} />
      {isNpcPreview && (
        <div className="npc-preview-bar">
          <span className="npc-preview-label">Preview NPC (↑/↓)</span>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'full' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('full')}
          >
            Root + Semua
          </button>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'submenu' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('submenu')}
          >
            Submenu + Thinking
          </button>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'hostile' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('hostile')}
          >
            Hostile + Prompt
          </button>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'chat' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('chat')}
          >
            Chat AI
          </button>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'trade' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('trade')}
          >
            Dagang
          </button>
          <button
            type="button"
            className={`npc-preview-btn ${npcPreset === 'haggle' ? 'npc-preview-btn--active' : ''}`}
            onClick={() => selectNpcPreset('haggle')}
          >
            Tawar
          </button>
        </div>
      )}
    </>
  );
};
