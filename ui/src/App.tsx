import React, { useEffect, useState } from 'react';
import { useEvoVBridge } from './hooks/useEvoVBridge';
import { SurvivalHud } from './components/SurvivalHud';
import { InventoryOverlay } from './components/InventoryOverlay';
import { ContainerOverlay } from './components/ContainerOverlay';
import { ShopOverlay } from './components/ShopOverlay';
import { FishingShopOverlay } from './components/FishingShopOverlay';
import { CashierShiftOverlay } from './components/CashierShiftOverlay';
import {
  PREVIEW_CASHIER_CASH,
  PREVIEW_CASHIER_EDC,
  PREVIEW_CASHIER_ID,
  PREVIEW_CASHIER_REPORT,
  PREVIEW_CASHIER_SCAN,
  PREVIEW_CASHIER_TIP,
} from './types/cashier';
import { NpcOverlay } from './components/NpcOverlay';
import { NpcTradeOverlay } from './components/NpcTradeOverlay';
import { PhoneOverlay } from './components/PhoneOverlay';
import { MainMenuOverlay } from './components/MainMenuOverlay';
import { CreatorStudioOverlay } from './components/CreatorStudioOverlay';
import { BottomFeedbackDock, NotificationToastStack } from './components/ToastOverlay';
import {
  PREVIEW_NPC_CHAT_STATE,
  PREVIEW_NPC_HAGGLE_STATE,
  PREVIEW_NPC_HOSTILE_STATE,
  PREVIEW_NPC_STATE,
  PREVIEW_NPC_SUBMENU_STATE,
  PREVIEW_NPC_TRADE_STATE,
} from './types/npc';
import {
  PREVIEW_PHONE_BANK,
  PREVIEW_PHONE_BANNER,
  PREVIEW_PHONE_BROWSER,
  PREVIEW_PHONE_CALL,
  PREVIEW_PHONE_COMPOSE,
  PREVIEW_PHONE_CONTACTS,
  PREVIEW_PHONE_DETAIL,
  PREVIEW_PHONE_GANGS,
  PREVIEW_PHONE_HOME,
  PREVIEW_PHONE_INBOX,
  PREVIEW_PHONE_PROPERTY,
  PREVIEW_PHONE_SETTINGS,
  type PhoneWallpaperKey,
} from './types/phone';
import './styles/inventory.css';
import './styles/npc.css';
import './styles/phone.css';
import './styles/mainMenu.css';
import './styles/studio.css';

declare const __EVOV_INVENTORY_ICONS__: readonly string[];
const PRELOAD_INVENTORY_ICONS: readonly string[] = __EVOV_INVENTORY_ICONS__;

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
type CashierPreviewPreset = 'scan' | 'id' | 'cash' | 'tip' | 'edc' | 'report' | 'hud';
type PhonePreviewPreset =
  | 'home'
  | 'inbox'
  | 'detail'
  | 'compose'
  | 'bank'
  | 'settings'
  | 'contacts'
  | 'call'
  | 'browser'
  | 'property'
  | 'gangs'
  | 'banner';

const PHONE_WALLPAPERS: readonly { key: PhoneWallpaperKey; label: string }[] = [
  { key: 'matcha_noir', label: 'Matcha' },
  { key: 'midnight_pink', label: 'Pink' },
  { key: 'carbon_slate', label: 'Slate' },
  { key: 'deep_moss', label: 'Moss' },
];

export const App: React.FC = () => {
  const {
    hud,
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
  } = useEvoVBridge();
  const [npcPreset, setNpcPreset] = useState<NpcPreviewPreset>('full');
  const [cashierPreset, setCashierPreset] = useState<CashierPreviewPreset>('scan');
  const [phonePreset, setPhonePreset] = useState<PhonePreviewPreset>('home');
  const [phoneWallpaper, setPhoneWallpaper] = useState<PhoneWallpaperKey>('matcha_noir');
  const inSandbox = Boolean(hud?.sandbox || inventory?.sandbox || npc?.sandbox || phone?.sandbox);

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

  const selectPhonePreset = (preset: PhonePreviewPreset, wp: PhoneWallpaperKey = phoneWallpaper) => {
    setPhonePreset(preset);
    const map = {
      home: PREVIEW_PHONE_HOME,
      inbox: PREVIEW_PHONE_INBOX,
      detail: PREVIEW_PHONE_DETAIL,
      compose: PREVIEW_PHONE_COMPOSE,
      bank: PREVIEW_PHONE_BANK,
      settings: PREVIEW_PHONE_SETTINGS,
      contacts: PREVIEW_PHONE_CONTACTS,
      call: PREVIEW_PHONE_CALL,
      browser: PREVIEW_PHONE_BROWSER,
      property: PREVIEW_PHONE_PROPERTY,
      gangs: PREVIEW_PHONE_GANGS,
      banner: PREVIEW_PHONE_BANNER,
    };
    setPhone({ ...map[preset], wallpaper: wp });
  };

  const selectPhoneWallpaper = (wp: PhoneWallpaperKey) => {
    setPhoneWallpaper(wp);
    setPhone((prev) => (prev ? { ...prev, wallpaper: wp } : prev));
  };

  useEffect(() => {
    if (!isPhonePreview) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (
        e.key !== 'ArrowUp' &&
        e.key !== 'ArrowDown' &&
        e.key !== 'ArrowLeft' &&
        e.key !== 'ArrowRight'
      ) {
        return;
      }
      e.preventDefault();
      setPhone((prev) => {
        if (!prev || !prev.visible) return prev;
        if (prev.screen === 'home' && prev.home) {
          const delta =
            e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowDown' ? 3 : -3;
          const next = (prev.home.selectedIndex + delta + 7) % 7;
          return { ...prev, home: { ...prev.home, selectedIndex: next } };
        }
        if (prev.screen === 'messages_inbox' && prev.inbox && prev.inbox.threads.length > 0) {
          const delta = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
          if (delta === 0) return prev;
          const len = prev.inbox.threads.length;
          return {
            ...prev,
            inbox: { ...prev.inbox, selectedIndex: (prev.inbox.selectedIndex + delta + len) % len },
          };
        }
        if (prev.screen === 'settings' && prev.settings) {
          const delta = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
          if (delta === 0) return prev;
          return {
            ...prev,
            settings: { ...prev.settings, selectedIndex: (prev.settings.selectedIndex + delta + 4) % 4 },
          };
        }
        return prev;
      });
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isPhonePreview, setPhone]);

  const selectCashierPreset = (preset: CashierPreviewPreset) => {
    setCashierPreset(preset);
    if (preset === 'hud') {
      setInventory((prev) => (prev ? { ...prev, interactiveOpen: false } : prev));
      return;
    }
    const map = {
      scan: PREVIEW_CASHIER_SCAN,
      id: PREVIEW_CASHIER_ID,
      cash: PREVIEW_CASHIER_CASH,
      tip: PREVIEW_CASHIER_TIP,
      edc: PREVIEW_CASHIER_EDC,
      report: PREVIEW_CASHIER_REPORT,
    };
    setInventory((prev) =>
      prev ? { ...prev, interactiveOpen: true, cashierShift: map[preset] } : prev,
    );
  };

  const handleCashierPreviewAction = (action: string, payload?: Record<string, unknown>) => {
    if (action === 'scan' && typeof payload?.index === 'number') {
      const idx = payload.index;
      setInventory((prev) => {
        const shift = prev?.cashierShift;
        const order = shift?.order;
        if (!prev || !shift || !order) return prev;
        const nextItems = order.items.map((it, i) =>
          i === idx ? { ...it, isScanned: true } : it,
        );
        const nextTotal = nextItems
          .filter((it) => it.isScanned && !it.isRejected)
          .reduce((sum, it) => sum + it.subtotal, 0);
        const hitRestricted = nextItems[idx]?.isAgeRestricted;
        return {
          ...prev,
          cashierShift: {
            ...shift,
            notice: hitRestricted
              ? 'Barang 21+! Periksa KTP pelanggan di bawah.'
              : 'Barang berhasil dipindai.',
            noticeIsPositive: !hitRestricted,
            order: {
              ...order,
              items: nextItems,
              activeTotalPrice: nextTotal,
            },
          },
        };
      });
      return;
    }
    if (action === 'id_approve' || action === 'id_reject') {
      setInventory((prev) =>
        prev?.cashierShift
          ? {
              ...prev,
              cashierShift: {
                ...prev.cashierShift,
                notice:
                  action === 'id_approve'
                    ? 'ID lolos verifikasi. Lanjut ke pembayaran.'
                    : 'Barang 21+ ditolak dari keranjang.',
                noticeIsPositive: action === 'id_approve',
              },
            }
          : prev,
      );
      return;
    }
    if (action === 'reject_fake') {
      setInventory((prev) =>
        prev?.cashierShift
          ? {
              ...prev,
              cashierShift: {
                ...prev.cashierShift,
                notice: 'Uang palsu terdeteksi! Pelanggan mengganti uang asli.',
                noticeIsPositive: true,
              },
            }
          : prev,
      );
      return;
    }
    if (action === 'submit_cash' || action === 'submit_edc') {
      const amount = typeof payload?.amount === 'number' ? payload.amount : 0;
      setInventory((prev) =>
        prev?.cashierShift
          ? {
              ...prev,
              cashierShift: {
                ...prev.cashierShift,
                notice: `Preview submit (${action}): $${amount}`,
                noticeIsPositive: true,
              },
            }
          : prev,
      );
      return;
    }
    if (action === 'close' || action === 'close_report') {
      selectCashierPreset('hud');
    }
  };

  const cashierPreviewBar = isCashierPreview ? (
    <div className="npc-preview-bar">
      <span className="npc-preview-label">Preview Kasir</span>
      {(
        [
          ['scan', 'Scan'],
          ['id', 'Cek KTP'],
          ['cash', 'Tunai + UV'],
          ['tip', 'Tip Kembalian'],
          ['edc', 'EDC'],
          ['report', 'Laporan'],
          ['hud', 'HUD Shift'],
        ] as const
      ).map(([key, label]) => (
        <button
          key={key}
          type="button"
          className={`npc-preview-btn ${cashierPreset === key ? 'npc-preview-btn--active' : ''}`}
          onClick={() => selectCashierPreset(key)}
        >
          {label}
        </button>
      ))}
    </div>
  ) : null;

  if (studio && studio.visible) {
    return (
      <CreatorStudioOverlay
        studio={studio}
        onSendCommand={sendCommand}
        onPreviewUpdate={
          isStudioPreview
            ? (updater) => setStudio((prev) => (prev ? updater(prev) : prev))
            : undefined
        }
      />
    );
  }

  if (menu && menu.visible) {
    return (
      <>
        <MainMenuOverlay
          menu={menu}
          onSendCommand={sendCommand}
          onPreviewUpdate={
            isMenuPreview
              ? (updater) => setMenu((prev) => (prev ? updater(prev) : prev))
              : undefined
          }
        />
        {isMenuPreview && (
          <div className="mm-preview-bar">
            <span className="mm-preview-label">Preview F7 Menu</span>
            <button
              type="button"
              className={`mm-pill ${menu.sandbox ? 'mm-pill--active' : ''}`}
              onClick={() =>
                setMenu((prev) =>
                  prev
                    ? {
                        ...prev,
                        sandbox: !prev.sandbox,
                        profiles: prev.profiles.map((p, idx) => ({
                          ...p,
                          isActiveInSandbox: !prev.sandbox && idx === 0,
                          isLastPlayed: prev.sandbox && idx === 0,
                        })),
                      }
                    : prev,
                )
              }
            >
              {menu.sandbox ? 'Mode: Sandbox' : 'Mode: Cerita'}
            </button>
            <button
              type="button"
              className="mm-pill"
              onClick={() =>
                setMenu((prev) => {
                  if (!prev) return prev;
                  if (prev.profiles.length > 6) {
                    return { ...prev, profiles: prev.profiles.slice(0, 4) };
                  }
                  const extra = [
                    { id: 'prof_5', name: 'Dimas Arya', gender: 'male' as const, cash: 500, bank: 2100, metaLine: 'Pria • Sandy Shores • 3j main', isActiveInSandbox: false, isLastPlayed: false },
                    { id: 'prof_6', name: 'Laras Putri', gender: 'female' as const, cash: 120, bank: 8400, metaLine: 'Wanita • Vinewood • 9j main', isActiveInSandbox: false, isLastPlayed: false },
                    { id: 'prof_7', name: 'Tegar Wijaya', gender: 'male' as const, cash: 2300, bank: 15000, metaLine: 'Pria • Del Perro • 11j main', isActiveInSandbox: false, isLastPlayed: false },
                  ];
                  return { ...prev, profiles: [...prev.profiles, ...extra] };
                })
              }
            >
              {menu.profiles.length > 6 ? 'Profil: 7 (Filter ON)' : 'Profil: 4 (Tes >6)'}
            </button>
          </div>
        )}
      </>
    );
  }

  if (inventory && inventory.sandbox && inventory.interactiveOpen) {
    return (
      <>
        {inventory.cashierShift ? (
          <CashierShiftOverlay
            inventory={inventory}
            shift={inventory.cashierShift}
            onSendCommand={sendCommand}
            onPreviewAction={isCashierPreview ? handleCashierPreviewAction : undefined}
          />
        ) : inventory.shop ? (
          <ShopOverlay
            inventory={inventory}
            shop={inventory.shop}
            onSendCommand={sendCommand}
          />
        ) : inventory.fishingShop ? (
          <FishingShopOverlay
            inventory={inventory}
            fishingShop={inventory.fishingShop}
            onSendCommand={sendCommand}
          />
        ) : inventory.container ? (
          <ContainerOverlay
            inventory={inventory}
            container={inventory.container}
            onSendCommand={sendCommand}
          />
        ) : (
          <InventoryOverlay inventory={inventory} onSendCommand={sendCommand} />
        )}
        {cashierPreviewBar}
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

  if (phone && phone.sandbox && phone.visible && phone.landscape && !isPhonePreview) {
    return (
      <>
        <PhoneOverlay phone={phone} onSendCommand={sendCommand} />
        <NotificationToastStack toasts={hud?.toasts} placement="top-center" />
        <BottomFeedbackDock actionProgress={hud?.actionProgress} />
      </>
    );
  }

  if (!hud || !hud.sandbox) {
    return null;
  }

  return (
    <>
      <SurvivalHud hud={hud} />
      <NpcOverlay npc={phone?.visible && npc ? { ...npc, prompt: null } : npc} />
      <PhoneOverlay phone={phone} onSendCommand={sendCommand} />
      {cashierPreviewBar}
      {isPhonePreview && (
        <div className="phone-preview-bar">
          <span className="phone-preview-label">Preview Phone (↑↓←→)</span>
          {(
            [
              ['home', 'Home'],
              ['inbox', 'Inbox'],
              ['detail', 'Chat'],
              ['compose', 'SMS'],
              ['bank', 'Bank'],
              ['settings', 'Settings'],
              ['contacts', 'Kontak'],
              ['call', 'Call'],
              ['browser', 'Browser'],
              ['property', 'Dynasty8'],
              ['gangs', 'TurfNet'],
              ['banner', 'Banner'],
            ] as const
          ).map(([key, label]) => (
            <button
              key={key}
              type="button"
              className={`phone-preview-btn ${phonePreset === key ? 'phone-preview-btn--active' : ''}`}
              onClick={() => selectPhonePreset(key)}
            >
              {label}
            </button>
          ))}
          <span className="phone-preview-sep" />
          {PHONE_WALLPAPERS.map((w) => (
            <button
              key={w.key}
              type="button"
              className={`phone-preview-btn ${phoneWallpaper === w.key ? 'phone-preview-btn--active' : ''}`}
              onClick={() => selectPhoneWallpaper(w.key)}
            >
              {w.label}
            </button>
          ))}
        </div>
      )}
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
