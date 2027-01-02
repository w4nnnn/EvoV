import React, { useEffect, useMemo, useState } from 'react';
import type {
  MainMenuTab,
  OverlayCharacterProfile,
  OverlayMainMenuConfig,
  OverlayMainMenuState,
  SettingsCategoryKey,
} from '../types/mainMenu';
import { VisorStage } from './visor/VisorStage';

interface MainMenuOverlayProps {
  menu: OverlayMainMenuState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
  /** Optional local state updater used only in ?preview=menu browser mode. */
  onPreviewUpdate?: (updater: (prev: OverlayMainMenuState) => OverlayMainMenuState) => void;
}

type GenderFilter = 'all' | 'male' | 'female';

const CATEGORIES: readonly { key: SettingsCategoryKey; title: string; subtitle: string; count: number }[] = [
  { key: 'general', title: 'Umum & Tombol', subtitle: 'Pintasan keyboard utama, auto-save, dan Smart HUD.', count: 5 },
  { key: 'world_ai', title: 'Dunia & AI', subtitle: 'Kepadatan populasi, sistem polisi, dan AI chat NPC.', count: 12 },
  { key: 'mechanics', title: 'Mekanik & Carry', subtitle: 'Jarak carry, durasi menyerah, dan cooldown rampok.', count: 6 },
  { key: 'data_diagnostics', title: 'Data & Diagnostik', subtitle: 'Log diagnostik, snapshot sistem, dan reset default.', count: 5 },
  { key: 'dev_tools', title: 'Dev Tools', subtitle: 'Mode kebal, isi cepat uang/item, dan utilitas developer.', count: 9 },
];

const MENU_KEYS = ['F7', 'F8', 'F9', 'F10', 'F11'];
const INV_KEYS = ['I', 'B', 'K', 'Tab', 'O'];
const RESTRAIN_KEYS = ['T', 'R', 'U', 'X', 'Z'];
const AUTOSAVE_OPTS = [
  { v: 0, l: 'Mati' },
  { v: 15, l: '15d' },
  { v: 30, l: '30d' },
  { v: 60, l: '60d' },
  { v: 120, l: '120d' },
];
const THREAT_OPTS = [1.5, 2.0, 3.0, 5.0];
const HP_OPTS = [1.0, 2.0, 3.0, 5.0];
const CARRY_OPTS = [1.2, 1.8, 2.5, 3.5];
const SURRENDER_OPTS = [15, 30, 60, 90];
const ROBBERY_OPTS = [1, 5, 10, 20];
const WOUNDED_FRAC_OPTS = [0.05, 0.1, 0.2, 0.3];
const WOUNDED_LOCK_OPTS = [10, 20, 40, 60];
const LOG_SIZE_OPTS = [
  { v: 512, l: '512KB' },
  { v: 1024, l: '1MB' },
  { v: 2048, l: '2MB' },
  { v: 4096, l: '4MB' },
];
const AI_PROVIDERS = [
  { v: 'ollama', l: 'Ollama' },
  { v: 'gemini', l: 'Gemini' },
  { v: 'openai', l: 'OpenAI' },
  { v: 'coarena', l: 'CoArena' },
  { v: 'bansos', l: 'Bansos' },
];
const AI_MODELS_BY_PROVIDER: Record<string, { v: string; l: string }[]> = {
  ollama: [
    { v: 'qwen3:0.6b', l: 'Qwen3 0.6B' },
    { v: 'llama3.2:3b', l: 'Llama 3.2' },
    { v: 'qwen2.5:3b', l: 'Qwen 2.5' },
    { v: 'gemma2:2b', l: 'Gemma 2' },
  ],
  gemini: [
    { v: 'gemma-4-26b-a4b-it', l: 'Gemma 4 26B' },
    { v: 'gemma-4-31b-it', l: 'Gemma 4 31B' },
    { v: 'gemini-3.5-flash-lite', l: '3.5 Flash Lite' },
  ],
  openai: [
    { v: 'gpt-4o-mini', l: '4o-mini' },
    { v: 'gpt-4.1-mini', l: '4.1-mini' },
    { v: 'gpt-4o', l: '4o' },
  ],
  coarena: [
    { v: 'deepseek-v4-1-flash-1017', l: 'DS v4.1 Flash' },
    { v: 'gpt-6-luna', l: 'GPT-6 Luna' },
  ],
  bansos: [
    { v: 'deepseek-v4.1-flash-1214', l: 'DS v4.1 (1214)' },
    { v: 'deepseek-v4.1-flash-1017', l: 'DS v4.1 (1017)' },
  ],
};
const AI_TIMEOUT_OPTS = [
  { v: 4000, l: '4d' },
  { v: 8000, l: '8d' },
  { v: 12000, l: '12d' },
  { v: 18000, l: '18d' },
];

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  return `${safe < 0 ? '-' : ''}$${Math.abs(safe).toLocaleString('en-US')}`;
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return 'EV';
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
}

function cycleKey(current: string, candidates: string[], blocked: string[]): string {
  const idx = candidates.findIndex((c) => c.toLowerCase() === current.toLowerCase());
  const start = idx >= 0 ? idx : 0;
  for (let step = 1; step <= candidates.length; step += 1) {
    const cand = candidates[(start + step) % candidates.length];
    if (!blocked.some((b) => b.toLowerCase() === cand.toLowerCase())) {
      return cand;
    }
  }
  return candidates[0];
}

export const MainMenuOverlay: React.FC<MainMenuOverlayProps> = ({
  menu,
  onSendCommand,
  onPreviewUpdate,
}) => {
  const [tab, setTab] = useState<MainMenuTab>(menu.initialTab ?? 'characters');
  const [category, setCategory] = useState<SettingsCategoryKey>('general');
  const [genderFilter, setGenderFilter] = useState<GenderFilter>('all');
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const [confirmReset, setConfirmReset] = useState(false);
  const [confirmClearInv, setConfirmClearInv] = useState(false);
  const [toast, setToast] = useState<string | null>(null);

  const showToast = (msg: string) => {
    setToast(msg);
  };

  useEffect(() => {
    if (menu.toast) {
      setToast(menu.toast);
    }
  }, [menu.toast]);

  useEffect(() => {
    if (!toast) return;
    const t = window.setTimeout(() => setToast(null), 1800);
    return () => window.clearTimeout(t);
  }, [toast]);

  const showGenderFilter = menu.profiles.length > 6;

  const filteredProfiles = useMemo(() => {
    if (!showGenderFilter || genderFilter === 'all') return menu.profiles;
    return menu.profiles.filter((p) => p.gender === genderFilter);
  }, [menu.profiles, showGenderFilter, genderFilter]);

  useEffect(() => {
    if (filteredProfiles.length === 0) {
      setSelectedId(null);
      return;
    }
    if (selectedId && filteredProfiles.some((p) => p.id === selectedId)) {
      return;
    }
    const preferred =
      filteredProfiles.find((p) => p.isActiveInSandbox) ??
      filteredProfiles.find((p) => p.isLastPlayed) ??
      filteredProfiles[0];
    setSelectedId(preferred.id);
  }, [filteredProfiles, selectedId]);

  const selectedProfile: OverlayCharacterProfile | null = useMemo(
    () => filteredProfiles.find((p) => p.id === selectedId) ?? null,
    [filteredProfiles, selectedId],
  );

  const cfg = menu.config;

  const updateConfig = <K extends keyof OverlayMainMenuConfig>(
    key: K,
    value: OverlayMainMenuConfig[K],
    toastMsg = 'TERSIMPAN OTOMATIS',
  ) => {
    onSendCommand({ action: 'menu_set_config', key, value });
    onPreviewUpdate?.((prev) => ({
      ...prev,
      config: { ...prev.config, [key]: value },
    }));
    showToast(toastMsg);
  };

  const handleClose = () => {
    onSendCommand({ action: 'menu_close' });
    showToast('TUTUP MENU');
  };

  const handleActivateProfile = (profile: OverlayCharacterProfile) => {
    onSendCommand({ action: 'menu_activate_profile', profileId: profile.id });
    onPreviewUpdate?.((prev) => ({
      ...prev,
      sandbox: true,
      profiles: prev.profiles.map((p) => ({
        ...p,
        isActiveInSandbox: p.id === profile.id,
        isLastPlayed: false,
      })),
    }));
    showToast(`AKTIF: ${profile.name.toUpperCase()}`);
  };

  const handleExitSandbox = () => {
    onSendCommand({ action: 'menu_exit_sandbox' });
    onPreviewUpdate?.((prev) => ({
      ...prev,
      sandbox: false,
      profiles: prev.profiles.map((p) => ({
        ...p,
        isLastPlayed: p.isActiveInSandbox,
        isActiveInSandbox: false,
      })),
    }));
    showToast('KEMBALI KE MODE CERITA');
  };

  const handleDeleteProfile = (profile: OverlayCharacterProfile) => {
    if (confirmDeleteId !== profile.id) {
      setConfirmDeleteId(profile.id);
      return;
    }
    setConfirmDeleteId(null);
    onSendCommand({ action: 'menu_delete_profile', profileId: profile.id });
    onPreviewUpdate?.((prev) => ({
      ...prev,
      profiles: prev.profiles.filter((p) => p.id !== profile.id),
    }));
    showToast(`DIHAPUS: ${profile.name.toUpperCase()}`);
  };

  const fireAction = (action: string, label: string, extra?: Record<string, unknown>) => {
    onSendCommand({ action, ...extra });
    showToast(label);
  };

  const activeCategoryMeta = CATEGORIES.find((c) => c.key === category) ?? CATEGORIES[0];
  const activeModels = AI_MODELS_BY_PROVIDER[cfg.aiProvider] ?? AI_MODELS_BY_PROVIDER.ollama;

  const leftTopbar = (
    <div className="inv-panel inv-wing-topbar">
      <div className="inv-topbar-group">
        <button type="button" className="inv-back-btn" onClick={handleClose}>
          <span className="inv-keycap">ESC</span>
          <span>TUTUP</span>
        </button>
        <span className="mm-divider-v" />
        <span className="mm-brand">EVOV SANDBOX</span>
        <div className="mm-tabs">
          <button
            type="button"
            className={`mm-tab-btn ${tab === 'characters' ? 'mm-tab-btn--active' : ''}`}
            onClick={() => {
              setTab('characters');
              setConfirmReset(false);
            }}
          >
            KARAKTER
          </button>
          <button
            type="button"
            className={`mm-tab-btn ${tab === 'settings' ? 'mm-tab-btn--active' : ''}`}
            onClick={() => {
              setTab('settings');
              setConfirmDeleteId(null);
            }}
          >
            PENGATURAN
          </button>
        </div>
      </div>

      <div className="inv-topbar-group">
        {toast && <span className="mm-toast">{toast}</span>}
        <span className={`mm-session-pill ${menu.sandbox ? 'mm-session-pill--active' : ''}`}>
          <span className={`mm-dot ${menu.sandbox ? 'mm-dot--active' : ''}`} />
          {menu.sandbox ? 'SANDBOX AKTIF' : 'MODE CERITA'}
        </span>
      </div>
    </div>
  );

  const renderSettingsRows = () => {
    if (category === 'general') {
      return (
        <div className="mm-setting-list">
          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Tombol Buka Menu Utama</div>
              <div className="mm-setting-desc">Pintasan untuk membuka Switch Karakter &amp; Pengaturan Mod.</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill mm-pill--active"
                onClick={() =>
                  updateConfig(
                    'toggleMenuKey',
                    cycleKey(cfg.toggleMenuKey, MENU_KEYS, [cfg.inventoryToggleKey, cfg.restrainKey]),
                  )
                }
              >
                {cfg.toggleMenuKey}
              </button>
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Tombol Inventory</div>
              <div className="mm-setting-desc">Membuka tas barang pemain saat berada di Sandbox.</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill mm-pill--active"
                onClick={() =>
                  updateConfig(
                    'inventoryToggleKey',
                    cycleKey(cfg.inventoryToggleKey, INV_KEYS, [cfg.toggleMenuKey, cfg.restrainKey]),
                  )
                }
              >
                {cfg.inventoryToggleKey}
              </button>
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Tombol Ikat NPC (Restrain)</div>
              <div className="mm-setting-desc">Mengikat atau melepas ikatan NPC yang menyerah/terluka.</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill mm-pill--active"
                onClick={() =>
                  updateConfig(
                    'restrainKey',
                    cycleKey(cfg.restrainKey, RESTRAIN_KEYS, [cfg.toggleMenuKey, cfg.inventoryToggleKey]),
                  )
                }
              >
                {cfg.restrainKey}
              </button>
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Interval Simpan Otomatis</div>
              <div className="mm-setting-desc">Jeda auto-save kondisi Sandbox, tas, dan profil karakter.</div>
            </div>
            <div className="mm-control">
              {AUTOSAVE_OPTS.map((opt) => (
                <button
                  key={opt.v}
                  type="button"
                  className={`mm-pill ${cfg.autoSaveIntervalSeconds === opt.v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('autoSaveIntervalSeconds', opt.v)}
                >
                  {opt.l}
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Smart HUD (Auto-Hide)</div>
              <div className="mm-setting-desc">Sembunyikan ring vital &amp; uang saat santai. Tekan Z untuk mengintip.</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className={`mm-toggle ${cfg.smartHudEnabled ? 'mm-toggle--on' : ''}`}
                onClick={() => updateConfig('smartHudEnabled', !cfg.smartHudEnabled)}
              >
                {cfg.smartHudEnabled ? 'AKTIF' : 'MATI'}
              </button>
            </div>
          </div>
        </div>
      );
    }

    if (category === 'world_ai') {
      return (
        <div className="mm-setting-list">
          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Kepadatan Pejalan Kaki</div>
              <div className="mm-setting-desc">Skala populasi NPC pejalan kaki di Sandbox (0.0 – 1.0).</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill"
                onClick={() => updateConfig('pedDensity', Math.max(0, Math.round((cfg.pedDensity - 0.1) * 10) / 10))}
              >
                −
              </button>
              <span className="mm-range-val">{cfg.pedDensity.toFixed(1)}</span>
              <button
                type="button"
                className="mm-pill"
                onClick={() => updateConfig('pedDensity', Math.min(1, Math.round((cfg.pedDensity + 0.1) * 10) / 10))}
              >
                +
              </button>
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Kepadatan Kendaraan</div>
              <div className="mm-setting-desc">Skala kepadatan lalu lintas kendaraan di jalanan (0.0 – 1.0).</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill"
                onClick={() => updateConfig('vehicleDensity', Math.max(0, Math.round((cfg.vehicleDensity - 0.1) * 10) / 10))}
              >
                −
              </button>
              <span className="mm-range-val">{cfg.vehicleDensity.toFixed(1)}</span>
              <button
                type="button"
                className="mm-pill"
                onClick={() => updateConfig('vehicleDensity', Math.min(1, Math.round((cfg.vehicleDensity + 0.1) * 10) / 10))}
              >
                +
              </button>
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Sistem Polisi / Wanted Level</div>
              <div className="mm-setting-desc">Izinkan polisi merespons kejahatan saat mode Sandbox aktif.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.enableWanted ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('enableWanted', !cfg.enableWanted)}
            >
              {cfg.enableWanted ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Intimidasi Senjata NPC</div>
              <div className="mm-setting-desc">NPC dapat ketakutan atau menyerah saat ditodong senjata api.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.enableWeaponIntimidation ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('enableWeaponIntimidation', !cfg.enableWeaponIntimidation)}
            >
              {cfg.enableWeaponIntimidation ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Radius Ancaman Senjata</div>
              <div className="mm-setting-desc">Jarak maksimal todongan senjata untuk memicu reaksi NPC.</div>
            </div>
            <div className="mm-control">
              {THREAT_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${Math.abs(cfg.threatRadiusMeters - v) < 0.05 ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('threatRadiusMeters', v)}
                >
                  {v.toFixed(1)}m
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Pengali Darah NPC</div>
              <div className="mm-setting-desc">Pengganda HP maksimal NPC agar pertarungan lebih taktis.</div>
            </div>
            <div className="mm-control">
              {HP_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${Math.abs(cfg.npcMaxHealthMultiplier - v) < 0.05 ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('npcMaxHealthMultiplier', v)}
                >
                  {v}x
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">AI Text Chat NPC</div>
              <div className="mm-setting-desc">Aktifkan balasan AI langsung untuk opsi Chat Bebas NPC [E].</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.enableAiNpcChat ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('enableAiNpcChat', !cfg.enableAiNpcChat)}
            >
              {cfg.enableAiNpcChat ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Provider AI NPC</div>
              <div className="mm-setting-desc">Pilih backend AI lokal maupun cloud.</div>
            </div>
            <div className="mm-control">
              {AI_PROVIDERS.map((p) => (
                <button
                  key={p.v}
                  type="button"
                  className={`mm-pill ${cfg.aiProvider === p.v ? 'mm-pill--active' : ''}`}
                  onClick={() => {
                    const firstModel = AI_MODELS_BY_PROVIDER[p.v]?.[0]?.v ?? cfg.aiModel;
                    onSendCommand({ action: 'menu_set_config', key: 'aiProvider', value: p.v });
                    onPreviewUpdate?.((prev) => ({
                      ...prev,
                      config: { ...prev.config, aiProvider: p.v, aiModel: firstModel },
                    }));
                    showToast('PROVIDER DISIMPAN');
                  }}
                >
                  {p.l}
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Model AI NPC</div>
              <div className="mm-setting-desc">Aktif: {cfg.aiModel || activeModels[0]?.v}</div>
            </div>
            <div className="mm-control">
              {activeModels.map((m) => (
                <button
                  key={m.v}
                  type="button"
                  className={`mm-pill ${cfg.aiModel === m.v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('aiModel', m.v, 'MODEL DISIMPAN')}
                >
                  {m.l}
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Mode Berpikir AI (Think)</div>
              <div className="mm-setting-desc">Matikan agar respon AI lebih cepat.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.aiEnableThinking ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('aiEnableThinking', !cfg.aiEnableThinking)}
            >
              {cfg.aiEnableThinking ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Timeout Respons AI</div>
              <div className="mm-setting-desc">Batas tunggu sebelum fallback ke dialog offline.</div>
            </div>
            <div className="mm-control">
              {AI_TIMEOUT_OPTS.map((o) => (
                <button
                  key={o.v}
                  type="button"
                  className={`mm-pill ${cfg.aiTimeoutMs === o.v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('aiTimeoutMs', o.v)}
                >
                  {o.l}
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">API Key AI (config.json)</div>
              <div className="mm-setting-desc">Aktif: {cfg.maskedAiApiKey || 'Kosong'} • Tempel dari clipboard sistem.</div>
            </div>
            <div className="mm-control">
              <button
                type="button"
                className="mm-pill mm-pill--active"
                onClick={() => fireAction('menu_paste_ai_key', 'API KEY DITEMPEL')}
              >
                Tempel Key
              </button>
              <button
                type="button"
                className="mm-pill"
                onClick={() => {
                  onSendCommand({ action: 'menu_clear_ai_key' });
                  onPreviewUpdate?.((prev) => ({
                    ...prev,
                    config: { ...prev.config, maskedAiApiKey: 'Kosong' },
                  }));
                  showToast('API KEY DIHAPUS');
                }}
              >
                Hapus
              </button>
              <button
                type="button"
                className="mm-pill"
                onClick={() => fireAction('menu_reload_config', 'CONFIG DIMUAT')}
              >
                Muat Config
              </button>
            </div>
          </div>
        </div>
      );
    }

    if (category === 'mechanics') {
      return (
        <div className="mm-setting-list">
          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Aktifkan Angkut Tubuh (Carry)</div>
              <div className="mm-setting-desc">Izinkan pemain menggotong NPC yang terluka atau menyerah.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.enableBodyCarry ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('enableBodyCarry', !cfg.enableBodyCarry)}
            >
              {cfg.enableBodyCarry ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Jarak Jangkauan Carry</div>
              <div className="mm-setting-desc">Radius interaksi maksimal untuk mengangkut tubuh NPC.</div>
            </div>
            <div className="mm-control">
              {CARRY_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${Math.abs(cfg.carryDistanceMeters - v) < 0.05 ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('carryDistanceMeters', v)}
                >
                  {v.toFixed(1)}m
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Durasi Kunci Menyerah</div>
              <div className="mm-setting-desc">Lama NPC tetap berlutut sebelum melarikan diri.</div>
            </div>
            <div className="mm-control">
              {SURRENDER_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${cfg.surrenderLockSeconds === v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('surrenderLockSeconds', v)}
                >
                  {v}d
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Cooldown Rampok NPC</div>
              <div className="mm-setting-desc">Waktu tunggu sebelum NPC/area yang sama bisa dirampok lagi.</div>
            </div>
            <div className="mm-control">
              {ROBBERY_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${cfg.robberyCooldownMinutes === v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('robberyCooldownMinutes', v)}
                >
                  {v}m
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Ambang Batas NPC Terluka</div>
              <div className="mm-setting-desc">Persentase sisa HP yang memicu kondisi kritis NPC.</div>
            </div>
            <div className="mm-control">
              {WOUNDED_FRAC_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${Math.abs(cfg.woundedHealthFraction - v) < 0.01 ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('woundedHealthFraction', v)}
                >
                  {Math.round(v * 100)}%
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Durasi Lumpuh NPC Terluka</div>
              <div className="mm-setting-desc">Lama NPC tetap tidak berdaya saat terluka parah.</div>
            </div>
            <div className="mm-control">
              {WOUNDED_LOCK_OPTS.map((v) => (
                <button
                  key={v}
                  type="button"
                  className={`mm-pill ${cfg.woundedSurrenderLockSeconds === v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('woundedSurrenderLockSeconds', v)}
                >
                  {v}d
                </button>
              ))}
            </div>
          </div>
        </div>
      );
    }

    if (category === 'data_diagnostics') {
      return (
        <div className="mm-setting-list">
          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Mode Log Diagnostik</div>
              <div className="mm-setting-desc">Catat detail pemuatan profil dan tick modul ke evov.log.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.enableDebugLog ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('enableDebugLog', !cfg.enableDebugLog)}
            >
              {cfg.enableDebugLog ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Overlay Telemetri HUD</div>
              <div className="mm-setting-desc">Tampilkan status sandbox, FPS/tick, dan error terbaru.</div>
            </div>
            <button
              type="button"
              className={`mm-toggle ${cfg.showDebugOverlay ? 'mm-toggle--on' : ''}`}
              onClick={() => updateConfig('showDebugOverlay', !cfg.showDebugOverlay)}
            >
              {cfg.showDebugOverlay ? 'AKTIF' : 'MATI'}
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Batas Ukuran File Log</div>
              <div className="mm-setting-desc">Ukuran maksimum evov.log sebelum rotasi otomatis.</div>
            </div>
            <div className="mm-control">
              {LOG_SIZE_OPTS.map((o) => (
                <button
                  key={o.v}
                  type="button"
                  className={`mm-pill ${cfg.maxLogFileSizeKb === o.v ? 'mm-pill--active' : ''}`}
                  onClick={() => updateConfig('maxLogFileSizeKb', o.v)}
                >
                  {o.l}
                </button>
              ))}
            </div>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Snapshot Diagnostik Sistem</div>
              <div className="mm-setting-desc">Tulis kondisi scheduler, profil aktif, dan ped ke evov.log.</div>
            </div>
            <button
              type="button"
              className="mm-btn mm-btn--sm"
              onClick={() => fireAction('menu_dump_log', 'LOG TERSIMPAN')}
            >
              DUMP LOG
            </button>
          </div>

          <div className="mm-setting-row">
            <div className="mm-setting-info">
              <div className="mm-setting-label">Reset Pengaturan ke Default</div>
              <div className="mm-setting-desc">Kembalikan opsi mod ke awal tanpa menghapus profil karakter.</div>
            </div>
            <button
              type="button"
              className="mm-btn mm-btn--danger mm-btn--sm"
              onClick={() => {
                if (!confirmReset) {
                  setConfirmReset(true);
                  return;
                }
                setConfirmReset(false);
                fireAction('menu_reset_config', 'PENGATURAN DIRESET');
              }}
            >
              {confirmReset ? 'KONFIRMASI?' : 'RESET DEFAULT'}
            </button>
          </div>
        </div>
      );
    }

    return (
      <div className="mm-setting-list">
        <div className="mm-setting-row">
          <div className="mm-setting-info">
            <div className="mm-setting-label">Mode Dev (Kebal + Tak Terbatas)</div>
            <div className="mm-setting-desc">God Mode, tanpa lapar/haus, item tak terbatas, dan tombol [L] kunci pintu.</div>
          </div>
          <button
            type="button"
            className={`mm-toggle ${cfg.devModeEnabled ? 'mm-toggle--on' : ''}`}
            onClick={() =>
              updateConfig(
                'devModeEnabled',
                !cfg.devModeEnabled,
                !cfg.devModeEnabled ? 'DEV MODE AKTIF' : 'DEV MODE MATI',
              )
            }
          >
            {cfg.devModeEnabled ? 'AKTIF' : 'MATI'}
          </button>
        </div>

        {!cfg.devModeEnabled ? (
          <div className="mm-dev-locked">
            Aktifkan <strong>Mode Dev</strong> di atas untuk membuka pintasan uang, item, senjata, dan utilitas geng.
          </div>
        ) : (
          <>
            <div className="mm-setting-row mm-setting-row--stack">
              <div className="mm-setting-info">
                <div className="mm-setting-label">Uang Tunai, Kotor &amp; Bank</div>
                <div className="mm-setting-desc">Tambah cepat dana Sandbox atau reset uang tunai.</div>
              </div>
              <div className="mm-control">
                {[
                  ['+$1K', 'cash_1k'],
                  ['+$10K', 'cash_10k'],
                  ['+$100K', 'cash_100k'],
                  ['Reset $0', 'cash_reset'],
                  ['+$10K Kotor', 'dirty_10k'],
                  ['+$50K Bank', 'bank_50k'],
                  ['+$250K Bank', 'bank_250k'],
                ].map(([lbl, id]) => (
                  <button
                    key={id}
                    type="button"
                    className="mm-pill"
                    onClick={() => fireAction('menu_dev_action', lbl, { devAction: id })}
                  >
                    {lbl}
                  </button>
                ))}
              </div>
            </div>

            <div className="mm-setting-row mm-setting-row--stack">
              <div className="mm-setting-info">
                <div className="mm-setting-label">Makanan &amp; Medis</div>
                <div className="mm-setting-desc">Isi cepat logistik survival ke tas.</div>
              </div>
              <div className="mm-control">
                {[
                  ['Burger x5', 'item_burger'],
                  ['Air x5', 'item_water'],
                  ['Kopi x5', 'item_coffee'],
                  ['Energy x5', 'item_energy'],
                  ['Snack x5', 'item_snack'],
                  ['Perban x5', 'item_bandage'],
                  ['Painkiller x5', 'item_painkillers'],
                  ['Medkit x3', 'item_medkit'],
                  ['Armor x2', 'item_armor'],
                ].map(([lbl, id]) => (
                  <button
                    key={id}
                    type="button"
                    className="mm-pill"
                    onClick={() => fireAction('menu_dev_action', `+ ${lbl}`, { devAction: id })}
                  >
                    {lbl}
                  </button>
                ))}
              </div>
            </div>

            <div className="mm-setting-row mm-setting-row--stack">
              <div className="mm-setting-info">
                <div className="mm-setting-label">Senjata (+Peluru) &amp; Melee</div>
                <div className="mm-setting-desc">Spawn senjata ringan, berat, dan alat pembobol.</div>
              </div>
              <div className="mm-control">
                {[
                  ['Pistol', 'weapon_pistol'],
                  ['Micro SMG', 'weapon_microsmg'],
                  ['SMG', 'weapon_smg'],
                  ['Stun Gun', 'weapon_stungun'],
                  ['Shotgun', 'weapon_shotgun'],
                  ['Carbine', 'weapon_carbine'],
                  ['Assault', 'weapon_assault'],
                  ['Sniper', 'weapon_sniper'],
                  ['Pisau', 'item_knife'],
                  ['Lockpick x3', 'item_lockpick'],
                ].map(([lbl, id]) => (
                  <button
                    key={id}
                    type="button"
                    className="mm-pill"
                    onClick={() => fireAction('menu_dev_action', `+ ${lbl}`, { devAction: id })}
                  >
                    {lbl}
                  </button>
                ))}
              </div>
            </div>

            <div className="mm-setting-row mm-setting-row--stack">
              <div className="mm-setting-info">
                <div className="mm-setting-label">Utilitas &amp; Vitals</div>
                <div className="mm-setting-desc">Gadget, repair kit, pancing, pulihkan vital, atau kosongkan tas.</div>
              </div>
              <div className="mm-control">
                {[
                  ['HP', 'item_phone'],
                  ['Radio', 'item_radio'],
                  ['Repair x2', 'item_repair'],
                  ['Joran', 'item_rod'],
                  ['Umpan x10', 'item_bait'],
                  ['Full Vital', 'refill_vitals'],
                ].map(([lbl, id]) => (
                  <button
                    key={id}
                    type="button"
                    className="mm-pill"
                    onClick={() => fireAction('menu_dev_action', lbl, { devAction: id })}
                  >
                    {lbl}
                  </button>
                ))}
                <button
                  type="button"
                  className="mm-btn mm-btn--danger mm-btn--sm"
                  onClick={() => {
                    if (!confirmClearInv) {
                      setConfirmClearInv(true);
                      return;
                    }
                    setConfirmClearInv(false);
                    fireAction('menu_dev_action', 'TAS DIKOSONGKAN', { devAction: 'clear_inv' });
                  }}
                >
                  {confirmClearInv ? 'YAKIN?' : 'Kosongkan Tas'}
                </button>
              </div>
            </div>

            <div className="mm-setting-row mm-setting-row--stack">
              <div className="mm-setting-info">
                <div className="mm-setting-label">Pintu, Koordinat &amp; Geng</div>
                <div className="mm-setting-desc">Utilitas cepat MLO, koordinat, dan wilayah geng.</div>
              </div>
              <div className="mm-control">
                {[
                  ['Toggle Pintu [L]', 'toggle_door'],
                  ['Scan Pintu', 'scan_doors'],
                  ['Catat Coord', 'log_coord'],
                  ['Klaim Zona', 'gang_claim'],
                  ['Raid Rival', 'gang_raid'],
                  ['Setoran', 'gang_income'],
                  ['Heat 0', 'gang_heat0'],
                  ['Diplo +50', 'gang_diplo'],
                ].map(([lbl, id]) => (
                  <button
                    key={id}
                    type="button"
                    className="mm-pill"
                    onClick={() => fireAction('menu_dev_action', lbl, { devAction: id })}
                  >
                    {lbl}
                  </button>
                ))}
              </div>
            </div>
          </>
        )}
      </div>
    );
  };

  const leftWing = (
    <>
      {leftTopbar}
      <div className="inv-panel mm-panel-body">
        {tab === 'characters' ? (
          <>
            <div className="mm-section-head">
              <div>
                <div className="mm-section-title">DAFTAR KARAKTER ({filteredProfiles.length})</div>
                <div className="mm-section-sub">Pilih profil untuk masuk Sandbox atau kelola slot tersimpan.</div>
              </div>
              <div className="inv-topbar-group">
                {showGenderFilter && (
                  <div className="mm-tabs">
                    {(
                      [
                        ['all', 'Semua'],
                        ['male', 'Pria'],
                        ['female', 'Wanita'],
                      ] as const
                    ).map(([k, l]) => (
                      <button
                        key={k}
                        type="button"
                        className={`mm-tab-btn ${genderFilter === k ? 'mm-tab-btn--active' : ''}`}
                        onClick={() => setGenderFilter(k)}
                      >
                        {l}
                      </button>
                    ))}
                  </div>
                )}
                <button
                  type="button"
                  className="mm-btn mm-btn--primary mm-btn--sm"
                  onClick={() => fireAction('menu_new_character', 'BUKA CREATOR')}
                >
                  + KARAKTER
                </button>
              </div>
            </div>

            <div className="mm-scroll">
              {filteredProfiles.length === 0 ? (
                <div className="mm-empty">Belum ada profil karakter. Klik &quot;+ KARAKTER&quot; untuk membuat baru.</div>
              ) : (
                <div className="mm-char-grid">
                  {filteredProfiles.map((p) => {
                    const selected = p.id === selectedId;
                    return (
                      <button
                        key={p.id}
                        type="button"
                        className={`mm-char-card ${selected ? 'mm-char-card--selected' : ''} ${p.isActiveInSandbox ? 'mm-char-card--active' : ''}`}
                        onClick={() => {
                          setSelectedId(p.id);
                          setConfirmDeleteId(null);
                        }}
                      >
                        <div className="mm-char-top">
                          <div className={`mm-monogram ${p.isActiveInSandbox ? 'mm-monogram--active' : ''}`}>
                            {getInitials(p.name)}
                          </div>
                          <div style={{ minWidth: 0, flex: 1 }}>
                            <div className="mm-char-name">{p.name}</div>
                            <div className="mm-char-meta">{p.metaLine}</div>
                          </div>
                        </div>
                        <div className="mm-char-bottom">
                          <span style={{ color: '#86efac', fontWeight: 700 }}>{formatUsd(p.cash)}</span>
                          {p.isActiveInSandbox ? (
                            <span className="mm-badge mm-badge--active">AKTIF</span>
                          ) : p.isLastPlayed ? (
                            <span className="mm-badge mm-badge--last">TERAKHIR</span>
                          ) : (
                            <span style={{ color: '#7dd3fc' }}>{formatUsd(p.bank)}</span>
                          )}
                        </div>
                      </button>
                    );
                  })}
                </div>
              )}
            </div>
          </>
        ) : (
          <>
            <div className="mm-section-head">
              <div>
                <div className="mm-section-title">{activeCategoryMeta.title}</div>
                <div className="mm-section-sub">{activeCategoryMeta.subtitle}</div>
              </div>
              <span className="inv-slot-badge">AUTO-SAVE</span>
            </div>
            <div className="mm-scroll">{renderSettingsRows()}</div>
          </>
        )}
      </div>
    </>
  );

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <span className="mm-section-title" style={{ fontSize: 11.5 }}>
          {tab === 'characters' ? 'INSPEKTOR PROFIL' : 'KATEGORI PENGATURAN'}
        </span>
        {cfg.devModeEnabled && <span className="mm-badge mm-badge--dev">DEV ON</span>}
      </div>

      <div className="inv-panel mm-panel-body">
        {tab === 'characters' ? (
          selectedProfile ? (
            <>
              <div className="mm-inspector-hero">
                <div className={`mm-monogram mm-monogram--lg ${selectedProfile.isActiveInSandbox ? 'mm-monogram--active' : ''}`}>
                  {getInitials(selectedProfile.name)}
                </div>
                <div style={{ minWidth: 0, flex: 1 }}>
                  <div className="mm-char-name" style={{ fontSize: 15 }}>
                    {selectedProfile.name}
                  </div>
                  <div className="mm-char-meta">{selectedProfile.metaLine}</div>
                </div>
              </div>

              <div className="mm-stat-grid">
                <div className="mm-stat-box">
                  <div className="mm-stat-label">Uang Tunai</div>
                  <div className="mm-stat-val mm-stat-val--cash">{formatUsd(selectedProfile.cash)}</div>
                </div>
                <div className="mm-stat-box">
                  <div className="mm-stat-label">Saldo Bank</div>
                  <div className="mm-stat-val mm-stat-val--bank">{formatUsd(selectedProfile.bank)}</div>
                </div>
              </div>

              <div className="mm-actions">
                {selectedProfile.isActiveInSandbox ? (
                  <button type="button" className="mm-btn mm-btn--danger" onClick={handleExitSandbox}>
                    KELUAR KE MODE CERITA
                  </button>
                ) : (
                  <button
                    type="button"
                    className="mm-btn mm-btn--success"
                    onClick={() => handleActivateProfile(selectedProfile)}
                  >
                    {menu.sandbox ? 'GANTI KE KARAKTER INI' : 'MASUK SANDBOX'}
                  </button>
                )}

                <div className="mm-btn-row">
                  <button
                    type="button"
                    className="mm-btn"
                    onClick={() =>
                      fireAction('menu_edit_appearance', 'BUKA EDIT PENAMPILAN', {
                        profileId: selectedProfile.id,
                      })
                    }
                  >
                    EDIT TAMPILAN
                  </button>
                  <button
                    type="button"
                    className="mm-btn mm-btn--danger"
                    onClick={() => handleDeleteProfile(selectedProfile)}
                  >
                    {confirmDeleteId === selectedProfile.id ? 'YAKIN HAPUS?' : 'HAPUS'}
                  </button>
                </div>
              </div>
            </>
          ) : (
            <div className="mm-empty">Pilih karakter di sebelah kiri untuk melihat detail dan aksi.</div>
          )
        ) : (
          <>
            <div className="mm-cat-list">
              {CATEGORIES.map((c) => (
                <button
                  key={c.key}
                  type="button"
                  className={`mm-cat-btn ${category === c.key ? 'mm-cat-btn--active' : ''}`}
                  onClick={() => {
                    setCategory(c.key);
                    setConfirmReset(false);
                  }}
                >
                  <span>{c.title}</span>
                  <span className="mm-cat-count">{c.count}</span>
                </button>
              ))}
            </div>

            <div className="mm-actions">
              <div className="mm-stat-box">
                <div className="mm-stat-label">Penyimpanan</div>
                <div className="mm-setting-desc" style={{ marginTop: 4 }}>
                  Setiap perubahan langsung disimpan otomatis ke <code>config.json</code>.
                </div>
              </div>
            </div>
          </>
        )}
      </div>
    </>
  );

  return <VisorStage left={leftWing} right={rightWing} initialCursor={menu.cursor} />;
};
