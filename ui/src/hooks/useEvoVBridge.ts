import { useCallback, useEffect, useState } from 'react';
import { PREVIEW_HUD_STATE, type OverlayHudState } from '../types/hud';
import { PREVIEW_INVENTORY_STATE, type OverlayInventoryState } from '../types/inventory';
import { PREVIEW_CASHIER_HUD, PREVIEW_CASHIER_SCAN } from '../types/cashier';
import { PREVIEW_NPC_STATE, type OverlayNpcState } from '../types/npc';
import { PREVIEW_PHONE_HOME, type OverlayPhoneState } from '../types/phone';
import { PREVIEW_MAIN_MENU_STATE, type OverlayMainMenuState } from '../types/mainMenu';
import { PREVIEW_STUDIO_STATE, type OverlayStudioState } from '../types/studio';

declare global {
  interface Window {
    __EVOV_HUD__?: (state: OverlayHudState | null) => void;
    __EVOV_LAST_HUD__?: OverlayHudState | null;
    __EVOV_INVENTORY__?: (state: OverlayInventoryState | null) => void;
    __EVOV_LAST_INVENTORY__?: OverlayInventoryState | null;
    __EVOV_NPC__?: (state: OverlayNpcState | null) => void;
    __EVOV_LAST_NPC__?: OverlayNpcState | null;
    __EVOV_PHONE__?: (state: OverlayPhoneState | null) => void;
    __EVOV_LAST_PHONE__?: OverlayPhoneState | null;
    __EVOV_MENU__?: (state: OverlayMainMenuState | null) => void;
    __EVOV_LAST_MENU__?: OverlayMainMenuState | null;
    __EVOV_STUDIO__?: (state: OverlayStudioState | null) => void;
    __EVOV_LAST_STUDIO__?: OverlayStudioState | null;
    __EVOV_CMD_QUEUE__?: string[];
    __EVOV_DRAIN_CMDS__?: () => string;
  }
}

function ensureCommandQueue(): string[] {
  if (typeof window === 'undefined') return [];
  if (!window.__EVOV_CMD_QUEUE__) {
    window.__EVOV_CMD_QUEUE__ = [];
  }
  if (!window.__EVOV_DRAIN_CMDS__) {
    window.__EVOV_DRAIN_CMDS__ = () => {
      const q = window.__EVOV_CMD_QUEUE__;
      if (!q || q.length === 0) return '';
      const out = q.join('\n');
      q.length = 0;
      return out;
    };
  }
  return window.__EVOV_CMD_QUEUE__;
}

export function useEvoVBridge() {
  const search = typeof window !== 'undefined' ? new URLSearchParams(window.location.search) : null;
  const previewParam = search?.get('preview');
  const isHudPreview = previewParam === '1' || previewParam === 'hud';
  const isInventoryPreview = previewParam === 'inventory';
  const isCashierPreview = previewParam === 'cashier';
  const isNpcPreview = previewParam === 'npc';
  const isPhonePreview = previewParam === 'phone';
  const isMenuPreview = previewParam === 'menu';
  const isStudioPreview = previewParam === 'studio';
  const isBrowserPreview =
    isHudPreview ||
    isInventoryPreview ||
    isCashierPreview ||
    isNpcPreview ||
    isPhonePreview ||
    isMenuPreview ||
    isStudioPreview;

  const [hud, setHud] = useState<OverlayHudState | null>(() => {
    if (isCashierPreview) {
      return {
        ...PREVIEW_HUD_STATE,
        vehicle: { ...PREVIEW_HUD_STATE.vehicle, inVehicle: false },
        cashierShiftHud: PREVIEW_CASHIER_HUD,
      };
    }
    if (isHudPreview || isInventoryPreview || isNpcPreview || isPhonePreview) {
      return PREVIEW_HUD_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_HUD__) {
      return window.__EVOV_LAST_HUD__;
    }
    return null;
  });

  const [inventory, setInventory] = useState<OverlayInventoryState | null>(() => {
    if (isCashierPreview) {
      return {
        ...PREVIEW_INVENTORY_STATE,
        cashierShift: PREVIEW_CASHIER_SCAN,
      };
    }
    if (isInventoryPreview) {
      return PREVIEW_INVENTORY_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_INVENTORY__) {
      return window.__EVOV_LAST_INVENTORY__;
    }
    return null;
  });

  const [npc, setNpc] = useState<OverlayNpcState | null>(() => {
    if (isNpcPreview) {
      return PREVIEW_NPC_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_NPC__) {
      return window.__EVOV_LAST_NPC__;
    }
    return null;
  });

  const [phone, setPhone] = useState<OverlayPhoneState | null>(() => {
    if (isPhonePreview) {
      return PREVIEW_PHONE_HOME;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_PHONE__) {
      return window.__EVOV_LAST_PHONE__;
    }
    return null;
  });

  const [menu, setMenu] = useState<OverlayMainMenuState | null>(() => {
    if (isMenuPreview) {
      return PREVIEW_MAIN_MENU_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_MENU__) {
      return window.__EVOV_LAST_MENU__;
    }
    return null;
  });

  const [studio, setStudio] = useState<OverlayStudioState | null>(() => {
    if (isStudioPreview) {
      return PREVIEW_STUDIO_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_STUDIO__) {
      return window.__EVOV_LAST_STUDIO__;
    }
    return null;
  });

  const sendCommand = useCallback(
    (cmd: Record<string, unknown>) => {
      if (isInventoryPreview && cmd.action === 'close') {
        setInventory((prev) => (prev ? { ...prev, interactiveOpen: false } : null));
        return;
      }
      const q = ensureCommandQueue();
      if (q.length < 64) {
        q.push(JSON.stringify(cmd));
      }
    },
    [isInventoryPreview],
  );

  useEffect(() => {
    ensureCommandQueue();
    if (isBrowserPreview) {
      return;
    }

    const hudHandler = (state: OverlayHudState | null) => {
      window.__EVOV_LAST_HUD__ = state;
      if (state && state.type === 'hud_state') {
        setHud(state);
      } else {
        setHud(null);
      }
    };

    const invHandler = (state: OverlayInventoryState | null) => {
      window.__EVOV_LAST_INVENTORY__ = state;
      if (state && state.type === 'inventory_state') {
        setInventory(state);
      } else {
        setInventory(null);
      }
    };

    const npcHandler = (state: OverlayNpcState | null) => {
      window.__EVOV_LAST_NPC__ = state;
      if (state && state.type === 'npc_state') {
        setNpc(state);
      } else {
        setNpc(null);
      }
    };

    const phoneHandler = (state: OverlayPhoneState | null) => {
      window.__EVOV_LAST_PHONE__ = state;
      if (state && state.type === 'phone_state') {
        setPhone(state);
      } else {
        setPhone(null);
      }
    };

    const menuHandler = (state: OverlayMainMenuState | null) => {
      window.__EVOV_LAST_MENU__ = state;
      if (state && state.type === 'menu_state') {
        setMenu(state);
      } else {
        setMenu(null);
      }
    };

    const studioHandler = (state: OverlayStudioState | null) => {
      window.__EVOV_LAST_STUDIO__ = state;
      if (state && state.type === 'studio_state') {
        setStudio(state);
      } else {
        setStudio(null);
      }
    };

    window.__EVOV_HUD__ = hudHandler;
    window.__EVOV_INVENTORY__ = invHandler;
    window.__EVOV_NPC__ = npcHandler;
    window.__EVOV_PHONE__ = phoneHandler;
    window.__EVOV_MENU__ = menuHandler;
    window.__EVOV_STUDIO__ = studioHandler;
    return () => {
      if (window.__EVOV_HUD__ === hudHandler) {
        delete window.__EVOV_HUD__;
      }
      if (window.__EVOV_INVENTORY__ === invHandler) {
        delete window.__EVOV_INVENTORY__;
      }
      if (window.__EVOV_NPC__ === npcHandler) {
        delete window.__EVOV_NPC__;
      }
      if (window.__EVOV_PHONE__ === phoneHandler) {
        delete window.__EVOV_PHONE__;
      }
      if (window.__EVOV_MENU__ === menuHandler) {
        delete window.__EVOV_MENU__;
      }
      if (window.__EVOV_STUDIO__ === studioHandler) {
        delete window.__EVOV_STUDIO__;
      }
    };
  }, [isBrowserPreview]);

  return {
    hud,
    setHud,
    inventory,
    setInventory,
    isCashierPreview,
    npc,
    setNpc,
    isNpcPreview,
    phone,
    setPhone,
    isPhonePreview,
    menu,
    setMenu,
    isMenuPreview,
    studio,
    setStudio,
    isStudioPreview,
    sendCommand,
    connected: hud !== null,
  };
}
