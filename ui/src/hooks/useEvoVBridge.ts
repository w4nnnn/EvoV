import { useCallback, useEffect, useState } from 'react';
import { PREVIEW_HUD_STATE, type OverlayHudState } from '../types/hud';
import { PREVIEW_INVENTORY_STATE, type OverlayInventoryState } from '../types/inventory';

declare global {
  interface Window {
    __EVOV_HUD__?: (state: OverlayHudState | null) => void;
    __EVOV_LAST_HUD__?: OverlayHudState | null;
    __EVOV_INVENTORY__?: (state: OverlayInventoryState | null) => void;
    __EVOV_LAST_INVENTORY__?: OverlayInventoryState | null;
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
  const isBrowserPreview = isHudPreview || isInventoryPreview;

  const [hud, setHud] = useState<OverlayHudState | null>(() => {
    if (isHudPreview || isInventoryPreview) {
      return PREVIEW_HUD_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_HUD__) {
      return window.__EVOV_LAST_HUD__;
    }
    return null;
  });

  const [inventory, setInventory] = useState<OverlayInventoryState | null>(() => {
    if (isInventoryPreview) {
      return PREVIEW_INVENTORY_STATE;
    }
    if (typeof window !== 'undefined' && window.__EVOV_LAST_INVENTORY__) {
      return window.__EVOV_LAST_INVENTORY__;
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

    window.__EVOV_HUD__ = hudHandler;
    window.__EVOV_INVENTORY__ = invHandler;
    return () => {
      if (window.__EVOV_HUD__ === hudHandler) {
        delete window.__EVOV_HUD__;
      }
      if (window.__EVOV_INVENTORY__ === invHandler) {
        delete window.__EVOV_INVENTORY__;
      }
    };
  }, [isBrowserPreview]);

  return { hud, inventory, sendCommand, connected: hud !== null };
}
