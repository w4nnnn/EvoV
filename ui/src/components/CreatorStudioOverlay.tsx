import React, { useEffect, useRef, useState } from 'react';
import { OVERLAY_SLOT_INFOS, type OverlayStudioState } from '../types/studio';

interface CreatorStudioOverlayProps {
  studio: OverlayStudioState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
  /** Optional local state updater used only in ?preview=studio browser mode. */
  onPreviewUpdate?: (updater: (prev: OverlayStudioState) => OverlayStudioState) => void;
}

type StudioSection =
  | 'identity'
  | 'heritage'
  | 'face'
  | 'hair'
  | 'skin'
  | 'makeup'
  | 'clothing'
  | 'accessories';

const FACE_GROUPS: readonly {
  id: string;
  title: string;
  items: readonly { index: number; label: string; full?: boolean }[];
}[] = [
  {
    id: 'nose',
    title: 'Hidung',
    items: [
      { index: 0, label: 'Lebar' },
      { index: 1, label: 'Tinggi Puncak' },
      { index: 2, label: 'Panjang Puncak' },
      { index: 4, label: 'Turun Puncak' },
      { index: 3, label: 'Tinggi Tulang' },
      { index: 5, label: 'Kemiringan' },
    ],
  },
  {
    id: 'brows',
    title: 'Alis',
    items: [
      { index: 6, label: 'Tinggi' },
      { index: 7, label: 'Kedalaman' },
    ],
  },
  {
    id: 'cheeks',
    title: 'Pipi',
    items: [
      { index: 8, label: 'Tinggi Tulang' },
      { index: 9, label: 'Lebar Tulang' },
      { index: 10, label: 'Lebar Pipi', full: true },
    ],
  },
  {
    id: 'eyes_lips',
    title: 'Mata & Bibir',
    items: [
      { index: 11, label: 'Bukaan Mata' },
      { index: 12, label: 'Ketebalan Bibir' },
    ],
  },
  {
    id: 'jaw',
    title: 'Rahang',
    items: [
      { index: 13, label: 'Lebar Tulang' },
      { index: 14, label: 'Tulang Belakang' },
    ],
  },
  {
    id: 'chin',
    title: 'Dagu',
    items: [
      { index: 15, label: 'Turun Tulang' },
      { index: 16, label: 'Panjang Tulang' },
      { index: 17, label: 'Lebar Tulang' },
      { index: 18, label: 'Belahan Dagu' },
    ],
  },
  {
    id: 'neck',
    title: 'Leher',
    items: [{ index: 19, label: 'Ketebalan Leher', full: true }],
  },
];

const SKIN_SLOTS = [0, 3, 6, 7, 9, 11, 12] as const;
const MAKEUP_SLOTS = [1, 2, 4, 5, 8, 10] as const;

function clamp(v: number, min: number, max: number): number {
  return Math.max(min, Math.min(max, v));
}

function wrap(v: number, count: number): number {
  if (count <= 0) return 0;
  return ((v % count) + count) % count;
}

function quantizeStep(v: number, steps: number): number {
  return Math.round(v * steps) / steps;
}

const ThinSlider: React.FC<{
  label: string;
  value: number;
  min: number;
  max: number;
  step?: number;
  format?: (v: number) => string;
  pink?: boolean;
  full?: boolean;
  onChange: (next: number) => void;
}> = ({ label, value, min, max, step = 0.05, format, pink, full, onChange }) => {
  const trackRef = useRef<HTMLDivElement | null>(null);
  const draggingRef = useRef(false);

  const applyClientX = (clientX: number) => {
    const el = trackRef.current;
    if (!el) return;
    const rect = el.getBoundingClientRect();
    if (rect.width <= 0) return;
    const ratio = clamp((clientX - rect.left) / rect.width, 0, 1);
    const raw = min + ratio * (max - min);
    const snapped = Math.round(raw / step) * step;
    onChange(clamp(Number(snapped.toFixed(3)), min, max));
  };

  useEffect(() => {
    const onMove = (e: MouseEvent) => {
      if (draggingRef.current) applyClientX(e.clientX);
    };
    const onUp = () => {
      draggingRef.current = false;
    };
    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    return () => {
      window.removeEventListener('mousemove', onMove);
      window.removeEventListener('mouseup', onUp);
    };
  });

  const pct = clamp(((value - min) / (max - min)) * 100, 0, 100);
  const display = format ? format(value) : Number(value.toFixed(2)).toString();

  return (
    <div className={`studio-slider-col ${full ? 'studio-slider-col--full' : ''}`}>
      <div className="studio-field-head">
        <span>{label}</span>
        <span className="studio-field-num">{display}</span>
      </div>
      <div
        ref={trackRef}
        className="studio-slider-track"
        onMouseDown={(e) => {
          draggingRef.current = true;
          applyClientX(e.clientX);
        }}
      >
        <div className="studio-slider-rail">
          <div
            className={`studio-slider-fill ${pink ? 'studio-slider-fill--pink' : ''}`}
            style={{ width: `${pct.toFixed(1)}%` }}
          />
        </div>
        <div className="studio-slider-thumb" style={{ left: `${pct.toFixed(1)}%` }} />
      </div>
    </div>
  );
};

const StepperBar: React.FC<{
  label: string;
  sub?: string;
  display: string;
  onPrev: () => void;
  onNext: () => void;
}> = ({ label, sub, display, onPrev, onNext }) => (
  <div className="studio-field">
    <div className="studio-field-head">
      <span>{label}</span>
      {sub && <span className="studio-field-num">{sub}</span>}
    </div>
    <div className="studio-stepper-bar">
      <button type="button" className="studio-step-arrow" onClick={onPrev}>
        ‹
      </button>
      <span className="studio-step-center">{display}</span>
      <button type="button" className="studio-step-arrow" onClick={onNext}>
        ›
      </button>
    </div>
  </div>
);

const RailIcon: React.FC<{ id: StudioSection }> = ({ id }) => {
  const props = { width: 17, height: 17, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', strokeWidth: 1.9, strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const };
  switch (id) {
    case 'identity':
      return <svg {...props}><circle cx="12" cy="8" r="4" /><path d="M5 20c0-3.5 3.1-6 7-6s7 2.5 7 6" /></svg>;
    case 'heritage':
      return <svg {...props}><path d="M7 4c0 4 10 4 10 8s-10 4-10 8" /><path d="M17 4c0 4-10 4-10 8s10 4 10 8" /></svg>;
    case 'face':
      return <svg {...props}><rect x="5" y="3" width="14" height="18" rx="7" /><circle cx="9.5" cy="10" r="1" /><circle cx="14.5" cy="10" r="1" /><path d="M9.5 15.5c1.5 1 3.5 1 5 0" /></svg>;
    case 'hair':
      return <svg {...props}><path d="M6 12a6 6 0 0 1 12 0c0 4-2 7-6 7s-6-3-6-7Z" /><path d="M6 11c2-2 5-3 12-1" /></svg>;
    case 'skin':
      return <svg {...props}><circle cx="12" cy="12" r="8" /><circle cx="9" cy="10" r="1" /><circle cx="14" cy="14" r="1" /><circle cx="15" cy="9" r="0.8" /></svg>;
    case 'makeup':
      return <svg {...props}><path d="M14 4 20 10 10 20H4v-6L14 4Z" /><path d="m12 6 6 6" /></svg>;
    case 'clothing':
      return <svg {...props}><path d="M8 4 4 7l2 4 2-1v10h8V10l2 1 2-4-4-3-2 2h-4L8 4Z" /></svg>;
    case 'accessories':
      return <svg {...props}><rect x="3" y="9" width="7" height="5" rx="2" /><rect x="14" y="9" width="7" height="5" rx="2" /><path d="M10 11h4" /></svg>;
  }
};

const ChevronIcon: React.FC<{ open: boolean }> = ({ open }) => (
  <svg
    width="12"
    height="12"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    strokeWidth="2.5"
    strokeLinecap="round"
    strokeLinejoin="round"
  >
    {open ? <path d="m18 15-6-6-6 6" /> : <path d="m6 9 6 6 6-6" />}
  </svg>
);

const RAIL_ITEMS: readonly { id: StudioSection; label: string; hostTab: number }[] = [
  { id: 'identity', label: 'Profil', hostTab: 0 },
  { id: 'heritage', label: 'Genetik', hostTab: 1 },
  { id: 'face', label: 'Wajah', hostTab: 2 },
  { id: 'hair', label: 'Rambut', hostTab: 3 },
  { id: 'skin', label: 'Kulit', hostTab: 3 },
  { id: 'makeup', label: 'Riasan', hostTab: 3 },
  { id: 'clothing', label: 'Baju', hostTab: 4 },
  { id: 'accessories', label: 'Akses', hostTab: 4 },
];

export const CreatorStudioOverlay: React.FC<CreatorStudioOverlayProps> = ({
  studio,
  onSendCommand,
  onPreviewUpdate,
}) => {
  const [section, setSection] = useState<StudioSection>('identity');
  const [openKey, setOpenKey] = useState<string>('id_profile');
  const [nameDraft, setNameDraft] = useState<string>(studio.name || '');
  const nameFocusedRef = useRef(false);

  useEffect(() => {
    if (!nameFocusedRef.current) {
      setNameDraft(studio.name || '');
    }
  }, [studio.name]);

  const isBrowserPreview =
    typeof window !== 'undefined' && window.location.search.includes('preview=');
  const cursorRef = useRef<HTMLDivElement | null>(null);
  const cursorInitializedRef = useRef(false);

  useEffect(() => {
    if (!isBrowserPreview) return;
    const onMove = (e: MouseEvent) => {
      const el = cursorRef.current;
      if (!el) return;
      cursorInitializedRef.current = true;
      el.style.opacity = '1';
      el.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
    };
    const onDown = () => cursorRef.current?.classList.add('inv-cursor--pressed');
    const onUp = () => cursorRef.current?.classList.remove('inv-cursor--pressed');
    window.addEventListener('mousemove', onMove);
    window.addEventListener('mousedown', onDown);
    window.addEventListener('mouseup', onUp);
    return () => {
      window.removeEventListener('mousemove', onMove);
      window.removeEventListener('mousedown', onDown);
      window.removeEventListener('mouseup', onUp);
    };
  }, []);

  useEffect(() => {
    if (cursorInitializedRef.current || !studio.cursor) return;
    const el = cursorRef.current;
    if (!el) return;
    const [cx, cy] = studio.cursor;
    el.style.opacity = '1';
    el.style.transform = `translate(${(cx / 10000) * window.innerWidth}px, ${(cy / 10000) * window.innerHeight}px)`;
  }, [studio.cursor]);

  const emit = (cmd: Record<string, unknown>, local?: (prev: OverlayStudioState) => OverlayStudioState) => {
    onSendCommand(cmd);
    if (onPreviewUpdate && local) onPreviewUpdate(local);
  };

  const selectSection = (next: StudioSection, hostTab: number) => {
    setSection(next);
    if (next === 'identity') setOpenKey('id_profile');
    else if (next === 'heritage') setOpenKey('her_a');
    else if (next === 'face') setOpenKey('nose');
    else if (next === 'hair') setOpenKey('hair_style');
    else if (next === 'skin') {
      setOpenKey('ov_0');
      emit({ action: 'studio_overlay_slot', slot: 0 });
    } else if (next === 'makeup') {
      setOpenKey('ov_1');
      emit({ action: 'studio_overlay_slot', slot: 1 });
    } else if (next === 'clothing') setOpenKey('out_11');
    else if (next === 'accessories') setOpenKey('prop_0');

    emit({ action: 'studio_tab', tab: hostTab }, (p) => ({
      ...p,
      activeTab: hostTab,
      cameraFocus: hostTab === 1 || hostTab === 2 || hostTab === 3 ? 'face' : 'full',
    }));
  };

  const toggleAcc = (key: string) => setOpenKey((prev) => (prev === key ? '' : key));
  const morphs = studio.morphs.length >= 20 ? studio.morphs : new Array(20).fill(0);

  const renderOverlayAccordions = (slots: readonly number[]) =>
    slots.map((slotIdx) => {
      const info = OVERLAY_SLOT_INFOS[slotIdx];
      const key = `ov_${slotIdx}`;
      const isOpen = openKey === key;
      const isActiveSlot = studio.overlay.slotIndex === slotIdx;
      const palette =
        info.colorType === 1
          ? studio.hair.hairPalette
          : info.colorType === 2
            ? studio.hair.makeupPalette
            : [];

      return (
        <div key={key} className={`studio-acc ${isOpen ? 'studio-acc--open' : ''}`}>
          <button
            type="button"
            className="studio-acc-head"
            onClick={() => {
              if (!isOpen) {
                setOpenKey(key);
                emit({ action: 'studio_overlay_slot', slot: slotIdx }, (p) => ({
                  ...p,
                  overlay: { ...p.overlay, slotIndex: slotIdx, colorType: info.colorType },
                }));
              } else {
                setOpenKey('');
              }
            }}
          >
            <span>
              {info.label}
              {isActiveSlot && studio.overlay.styleIndex >= 0 && (
                <span className="studio-acc-sub">#{studio.overlay.styleIndex}</span>
              )}
            </span>
            <span className="studio-acc-chev"><ChevronIcon open={isOpen} /></span>
          </button>

          {isOpen && isActiveSlot && (
            <div className="studio-acc-body">
              <StepperBar
                label="Gaya"
                sub={`(${Math.max(1, studio.overlay.maxStyles)})`}
                display={studio.overlay.styleIndex < 0 ? 'Mati' : `#${studio.overlay.styleIndex}`}
                onPrev={() => {
                  const total = Math.max(1, studio.overlay.maxStyles) + 1;
                  const cur = studio.overlay.styleIndex < 0 ? 0 : studio.overlay.styleIndex + 1;
                  const next = wrap(cur - 1, total) - 1;
                  emit({ action: 'studio_overlay_style', value: next }, (p) => ({
                    ...p,
                    overlay: { ...p.overlay, styleIndex: next },
                  }));
                }}
                onNext={() => {
                  const total = Math.max(1, studio.overlay.maxStyles) + 1;
                  const cur = studio.overlay.styleIndex < 0 ? 0 : studio.overlay.styleIndex + 1;
                  const next = wrap(cur + 1, total) - 1;
                  emit({ action: 'studio_overlay_style', value: next }, (p) => ({
                    ...p,
                    overlay: { ...p.overlay, styleIndex: next },
                  }));
                }}
              />

              <ThinSlider
                label="Opasitas"
                value={studio.overlay.opacity}
                min={0}
                max={1}
                step={0.05}
                pink={info.colorType === 2}
                format={(v) => `${Math.round(v * 100)}%`}
                onChange={(next) =>
                  emit({ action: 'studio_overlay_opacity', value: next }, (p) => ({
                    ...p,
                    overlay: { ...p.overlay, opacity: next },
                  }))
                }
              />

              {palette.length > 0 && (
                <div className="studio-field">
                  <div className="studio-field-head">
                    <span>Warna</span>
                    <span className="studio-field-num">#{studio.overlay.color}</span>
                  </div>
                  <div className="studio-swatch-grid">
                    {palette.map((hex, idx) => (
                      <button
                        key={`${key}-c-${idx}`}
                        type="button"
                        className={`studio-swatch ${studio.overlay.color === idx ? 'studio-swatch--active' : ''}`}
                        style={{ backgroundColor: hex }}
                        onClick={() =>
                          emit({ action: 'studio_overlay_color', value: idx }, (p) => ({
                            ...p,
                            overlay: { ...p.overlay, color: idx },
                          }))
                        }
                      />
                    ))}
                  </div>
                </div>
              )}
            </div>
          )}
        </div>
      );
    });

  const renderOutfitAccordions = (isPropGroup: boolean) =>
    studio.outfit
      .filter((o) => o.isProp === isPropGroup)
      .map((slot) => {
        const key = `${slot.isProp ? 'prop' : 'out'}_${slot.id}`;
        const isOpen = openKey === key;
        const drawLabel = slot.isProp && slot.drawable < 0 ? 'Mati' : `#${slot.drawable}`;
        return (
          <div key={key} className={`studio-acc ${isOpen ? 'studio-acc--open' : ''}`}>
            <button type="button" className="studio-acc-head" onClick={() => toggleAcc(key)}>
              <span>
                {slot.label}
                <span className="studio-acc-sub">{drawLabel}</span>
              </span>
              <span className="studio-acc-chev"><ChevronIcon open={isOpen} /></span>
            </button>
            {isOpen && (
              <div className="studio-acc-body">
                <StepperBar
                  label="Model"
                  sub={`(${slot.maxDrawables})`}
                  display={drawLabel}
                  onPrev={() => {
                    const next = slot.isProp
                      ? wrap((slot.drawable < 0 ? 0 : slot.drawable + 1) - 1, Math.max(1, slot.maxDrawables) + 1) - 1
                      : wrap(slot.drawable - 1, Math.max(1, slot.maxDrawables));
                    emit(
                      { action: 'studio_outfit', id: slot.id, isProp: slot.isProp, kind: 'drawable', value: next },
                      (p) => ({
                        ...p,
                        outfit: p.outfit.map((o) =>
                          o.id === slot.id && o.isProp === slot.isProp ? { ...o, drawable: next, texture: 0 } : o,
                        ),
                      }),
                    );
                  }}
                  onNext={() => {
                    const next = slot.isProp
                      ? wrap((slot.drawable < 0 ? 0 : slot.drawable + 1) + 1, Math.max(1, slot.maxDrawables) + 1) - 1
                      : wrap(slot.drawable + 1, Math.max(1, slot.maxDrawables));
                    emit(
                      { action: 'studio_outfit', id: slot.id, isProp: slot.isProp, kind: 'drawable', value: next },
                      (p) => ({
                        ...p,
                        outfit: p.outfit.map((o) =>
                          o.id === slot.id && o.isProp === slot.isProp ? { ...o, drawable: next, texture: 0 } : o,
                        ),
                      }),
                    );
                  }}
                />
                <StepperBar
                  label="Warna / Tekstur"
                  sub={`(${slot.maxTextures})`}
                  display={`#${slot.texture}`}
                  onPrev={() => {
                    const next = wrap(slot.texture - 1, Math.max(1, slot.maxTextures));
                    emit(
                      { action: 'studio_outfit', id: slot.id, isProp: slot.isProp, kind: 'texture', value: next },
                      (p) => ({
                        ...p,
                        outfit: p.outfit.map((o) =>
                          o.id === slot.id && o.isProp === slot.isProp ? { ...o, texture: next } : o,
                        ),
                      }),
                    );
                  }}
                  onNext={() => {
                    const next = wrap(slot.texture + 1, Math.max(1, slot.maxTextures));
                    emit(
                      { action: 'studio_outfit', id: slot.id, isProp: slot.isProp, kind: 'texture', value: next },
                      (p) => ({
                        ...p,
                        outfit: p.outfit.map((o) =>
                          o.id === slot.id && o.isProp === slot.isProp ? { ...o, texture: next } : o,
                        ),
                      }),
                    );
                  }}
                />
              </div>
            )}
          </div>
        );
      });

  return (
    <div className="studio-root">
      <div className="studio-shell">
        <nav className="studio-rail">
          {RAIL_ITEMS.map((item) => (
            <button
              key={item.id}
              type="button"
              className={`studio-rail-btn ${section === item.id ? 'studio-rail-btn--active' : ''}`}
              onClick={() => selectSection(item.id, item.hostTab)}
            >
              <RailIcon id={item.id} />
              <span className="studio-rail-label">{item.label}</span>
            </button>
          ))}
        </nav>

        <aside className="studio-editor">
          <header className="studio-header">
            <div className="studio-header-id">
              <div className="studio-logo-box">
                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1">
                  <path d="M12 3 4 7.5v9L12 21l8-4.5v-9L12 3Z" />
                  <circle cx="12" cy="12" r="2.5" />
                </svg>
              </div>
              <div className="studio-title-wrap">
                <h1 className="studio-title">EVOV STUDIO</h1>
                <span className={`studio-subtitle ${studio.isEditMode ? 'studio-subtitle--edit' : ''}`}>
                  {studio.isEditMode ? 'Edit Penampilan' : 'Karakter Baru'}
                </span>
              </div>
            </div>

            <div className="studio-gender-seg">
              <button
                type="button"
                className={`studio-gender-btn ${!studio.isFemale ? 'studio-gender-btn--male' : ''}`}
                onClick={() =>
                  emit({ action: 'studio_gender', female: false }, (p) => ({ ...p, isFemale: false }))
                }
              >
                Pria
              </button>
              <button
                type="button"
                className={`studio-gender-btn ${studio.isFemale ? 'studio-gender-btn--female' : ''}`}
                onClick={() =>
                  emit({ action: 'studio_gender', female: true }, (p) => ({ ...p, isFemale: true }))
                }
              >
                Wanita
              </button>
            </div>
          </header>

          <div className="studio-body">
            {section === 'identity' && (
              <>
                <div className={`studio-acc ${openKey === 'id_profile' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('id_profile')}>
                    <span>Identitas Karakter</span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'id_profile'} /></span>
                  </button>
                  {openKey === 'id_profile' && (
                    <div className="studio-acc-body">
                      {!studio.isEditMode && (
                        <div className="studio-field">
                          <div className="studio-field-head">
                            <span>Nama Karakter</span>
                            <span className="studio-field-num">{nameDraft.length}/24</span>
                          </div>
                          <input
                            type="text"
                            className="studio-name-input"
                            maxLength={24}
                            value={nameDraft}
                            placeholder="Ketik nama karakter..."
                            onFocus={() => {
                              nameFocusedRef.current = true;
                            }}
                            onBlur={() => {
                              nameFocusedRef.current = false;
                              const trimmed = nameDraft.trim();
                              setNameDraft(trimmed);
                              emit({ action: 'studio_set_name', name: trimmed }, (p) => ({
                                ...p,
                                name: trimmed,
                              }));
                            }}
                            onChange={(e) => {
                              const next = e.target.value.slice(0, 24);
                              setNameDraft(next);
                              emit({ action: 'studio_set_name', name: next }, (p) => ({
                                ...p,
                                name: next,
                              }));
                            }}
                            onKeyDown={(e) => {
                              if (e.key === 'Enter') {
                                (e.currentTarget as HTMLInputElement).blur();
                              }
                            }}
                          />
                        </div>
                      )}

                      {!studio.isEditMode && (
                        <StepperBar
                          label="Lokasi Spawn Awal"
                          sub={`${studio.spawnIndex + 1}/${Math.max(1, studio.spawnCount)}`}
                          display={studio.spawnLabel}
                          onPrev={() =>
                            emit({ action: 'studio_spawn', delta: -1 }, (p) => ({
                              ...p,
                              spawnIndex: wrap(p.spawnIndex - 1, p.spawnCount),
                            }))
                          }
                          onNext={() =>
                            emit({ action: 'studio_spawn', delta: 1 }, (p) => ({
                              ...p,
                              spawnIndex: wrap(p.spawnIndex + 1, p.spawnCount),
                            }))
                          }
                        />
                      )}

                      <StepperBar
                        label="Preset Tampilan"
                        sub={`${studio.presetIndex + 1}/${Math.max(1, studio.presetCount)}`}
                        display={studio.presetLabel}
                        onPrev={() =>
                          emit({ action: 'studio_preset', delta: -1 }, (p) => ({
                            ...p,
                            presetIndex: wrap(p.presetIndex - 1, p.presetCount),
                          }))
                        }
                        onNext={() =>
                          emit({ action: 'studio_preset', delta: 1 }, (p) => ({
                            ...p,
                            presetIndex: wrap(p.presetIndex + 1, p.presetCount),
                          }))
                        }
                      />

                      <p className="studio-hint">
                        Tahan & geser mouse di luar panel untuk memutar karakter 360°. Gunakan bilah
                        cepat di kanan layar untuk kamera & acak tampilan.
                      </p>
                    </div>
                  )}
                </div>
              </>
            )}

            {section === 'heritage' && (
              <>
                <div className={`studio-acc ${openKey === 'her_a' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('her_a')}>
                    <span>
                      Wajah & Kulit <span className="studio-acc-sub">(Orang Tua A)</span>
                    </span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'her_a'} /></span>
                  </button>
                  {openKey === 'her_a' && (
                    <div className="studio-acc-body">
                      <StepperBar
                        label="Bentuk Wajah A"
                        sub={`(${studio.heritage.maxParentId})`}
                        display={`${studio.heritage.shapeFirst}`}
                        onPrev={() => {
                          const next = wrap(studio.heritage.shapeFirst - 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'shapeFirst', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, shapeFirst: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.heritage.shapeFirst + 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'shapeFirst', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, shapeFirst: next },
                          }));
                        }}
                      />
                      <StepperBar
                        label="Warna Kulit A"
                        sub={`(${studio.heritage.maxParentId})`}
                        display={`${studio.heritage.skinFirst}`}
                        onPrev={() => {
                          const next = wrap(studio.heritage.skinFirst - 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'skinFirst', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, skinFirst: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.heritage.skinFirst + 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'skinFirst', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, skinFirst: next },
                          }));
                        }}
                      />
                    </div>
                  )}
                </div>

                <div className={`studio-acc ${openKey === 'her_b' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('her_b')}>
                    <span>
                      Wajah & Kulit <span className="studio-acc-sub">(Orang Tua B)</span>
                    </span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'her_b'} /></span>
                  </button>
                  {openKey === 'her_b' && (
                    <div className="studio-acc-body">
                      <StepperBar
                        label="Bentuk Wajah B"
                        sub={`(${studio.heritage.maxParentId})`}
                        display={`${studio.heritage.shapeSecond}`}
                        onPrev={() => {
                          const next = wrap(studio.heritage.shapeSecond - 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'shapeSecond', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, shapeSecond: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.heritage.shapeSecond + 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'shapeSecond', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, shapeSecond: next },
                          }));
                        }}
                      />
                      <StepperBar
                        label="Warna Kulit B"
                        sub={`(${studio.heritage.maxParentId})`}
                        display={`${studio.heritage.skinSecond}`}
                        onPrev={() => {
                          const next = wrap(studio.heritage.skinSecond - 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'skinSecond', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, skinSecond: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.heritage.skinSecond + 1, studio.heritage.maxParentId + 1);
                          emit({ action: 'studio_heritage_int', field: 'skinSecond', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, skinSecond: next },
                          }));
                        }}
                      />
                    </div>
                  )}
                </div>

                <div className={`studio-acc ${openKey === 'her_mix' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('her_mix')}>
                    <span>Campuran Genetik</span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'her_mix'} /></span>
                  </button>
                  {openKey === 'her_mix' && (
                    <div className="studio-acc-body">
                      <ThinSlider
                        label="Kemiripan Bentuk Wajah"
                        value={studio.heritage.shapeMix}
                        min={0}
                        max={1}
                        step={0.05}
                        format={(v) => `${Math.round(v * 100)}%`}
                        onChange={(next) =>
                          emit({ action: 'studio_heritage_mix', field: 'shapeMix', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, shapeMix: next },
                          }))
                        }
                      />
                      <ThinSlider
                        label="Campuran Warna Kulit"
                        value={studio.heritage.skinMix}
                        min={0}
                        max={1}
                        step={0.05}
                        pink
                        format={(v) => `${Math.round(v * 100)}%`}
                        onChange={(next) =>
                          emit({ action: 'studio_heritage_mix', field: 'skinMix', value: next }, (p) => ({
                            ...p,
                            heritage: { ...p.heritage, skinMix: next },
                          }))
                        }
                      />
                    </div>
                  )}
                </div>
              </>
            )}

            {section === 'face' && (
              <>
                {FACE_GROUPS.map((group) => {
                  const isOpen = openKey === group.id;
                  return (
                    <div key={group.id} className={`studio-acc ${isOpen ? 'studio-acc--open' : ''}`}>
                      <button type="button" className="studio-acc-head" onClick={() => toggleAcc(group.id)}>
                        <span>{group.title}</span>
                        <span className="studio-acc-chev"><ChevronIcon open={isOpen} /></span>
                      </button>
                      {isOpen && (
                        <div className="studio-acc-body">
                          <div className="studio-slider-grid">
                            {group.items.map((item) => (
                              <ThinSlider
                                key={item.index}
                                label={item.label}
                                value={clamp(morphs[item.index] ?? 0, -1, 1)}
                                min={-1}
                                max={1}
                                step={0.05}
                                full={item.full}
                                onChange={(next) =>
                                  emit({ action: 'studio_morph', index: item.index, value: next }, (p) => {
                                    const m = [...p.morphs];
                                    m[item.index] = quantizeStep(next, 20);
                                    return { ...p, morphs: m };
                                  })
                                }
                              />
                            ))}
                          </div>
                          {group.id === 'eyes_lips' && (
                            <StepperBar
                              label="Warna Mata"
                              sub={`(${studio.hair.maxEyeColor})`}
                              display={`#${studio.hair.eyeColor}`}
                              onPrev={() => {
                                const next = wrap(studio.hair.eyeColor - 1, studio.hair.maxEyeColor + 1);
                                emit({ action: 'studio_eye_color', value: next }, (p) => ({
                                  ...p,
                                  hair: { ...p.hair, eyeColor: next },
                                }));
                              }}
                              onNext={() => {
                                const next = wrap(studio.hair.eyeColor + 1, studio.hair.maxEyeColor + 1);
                                emit({ action: 'studio_eye_color', value: next }, (p) => ({
                                  ...p,
                                  hair: { ...p.hair, eyeColor: next },
                                }));
                              }}
                            />
                          )}
                        </div>
                      )}
                    </div>
                  );
                })}

                <button
                  type="button"
                  className="studio-mini-action studio-mini-action--pink"
                  style={{ height: 30 }}
                  onClick={() =>
                    emit({ action: 'studio_reset_face' }, (p) => ({
                      ...p,
                      morphs: new Array(20).fill(0),
                    }))
                  }
                >
                  Reset Semua Bentuk Wajah
                </button>
              </>
            )}

            {section === 'hair' && (
              <>
                <div className={`studio-acc ${openKey === 'hair_style' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('hair_style')}>
                    <span>
                      Gaya Rambut <span className="studio-acc-sub">#{studio.hair.drawable}</span>
                    </span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'hair_style'} /></span>
                  </button>
                  {openKey === 'hair_style' && (
                    <div className="studio-acc-body">
                      <StepperBar
                        label="Model Rambut"
                        sub={`(${studio.hair.maxDrawables})`}
                        display={`#${studio.hair.drawable}`}
                        onPrev={() => {
                          const next = wrap(studio.hair.drawable - 1, Math.max(1, studio.hair.maxDrawables));
                          emit({ action: 'studio_hair_drawable', value: next }, (p) => ({
                            ...p,
                            hair: { ...p.hair, drawable: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.hair.drawable + 1, Math.max(1, studio.hair.maxDrawables));
                          emit({ action: 'studio_hair_drawable', value: next }, (p) => ({
                            ...p,
                            hair: { ...p.hair, drawable: next },
                          }));
                        }}
                      />
                      <StepperBar
                        label="Tekstur Rambut"
                        sub={`(${studio.hair.maxTextures})`}
                        display={`#${studio.hair.texture}`}
                        onPrev={() => {
                          const next = wrap(studio.hair.texture - 1, Math.max(1, studio.hair.maxTextures));
                          emit({ action: 'studio_hair_texture', value: next }, (p) => ({
                            ...p,
                            hair: { ...p.hair, texture: next },
                          }));
                        }}
                        onNext={() => {
                          const next = wrap(studio.hair.texture + 1, Math.max(1, studio.hair.maxTextures));
                          emit({ action: 'studio_hair_texture', value: next }, (p) => ({
                            ...p,
                            hair: { ...p.hair, texture: next },
                          }));
                        }}
                      />
                    </div>
                  )}
                </div>

                <div className={`studio-acc ${openKey === 'hair_color' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('hair_color')}>
                    <span>
                      Warna Utama <span className="studio-acc-sub">#{studio.hair.color}</span>
                    </span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'hair_color'} /></span>
                  </button>
                  {openKey === 'hair_color' && (
                    <div className="studio-acc-body">
                      <div className="studio-swatch-grid">
                        {studio.hair.hairPalette.map((hex, idx) => (
                          <button
                            key={`hc-${idx}`}
                            type="button"
                            className={`studio-swatch ${studio.hair.color === idx ? 'studio-swatch--active' : ''}`}
                            style={{ backgroundColor: hex }}
                            onClick={() =>
                              emit({ action: 'studio_hair_color', value: idx }, (p) => ({
                                ...p,
                                hair: { ...p.hair, color: idx },
                              }))
                            }
                          />
                        ))}
                      </div>
                    </div>
                  )}
                </div>

                <div className={`studio-acc ${openKey === 'hair_hl' ? 'studio-acc--open' : ''}`}>
                  <button type="button" className="studio-acc-head" onClick={() => toggleAcc('hair_hl')}>
                    <span>
                      Warna Highlight <span className="studio-acc-sub">#{studio.hair.highlightColor}</span>
                    </span>
                    <span className="studio-acc-chev"><ChevronIcon open={openKey === 'hair_hl'} /></span>
                  </button>
                  {openKey === 'hair_hl' && (
                    <div className="studio-acc-body">
                      <div className="studio-swatch-grid">
                        {studio.hair.hairPalette.map((hex, idx) => (
                          <button
                            key={`hh-${idx}`}
                            type="button"
                            className={`studio-swatch ${studio.hair.highlightColor === idx ? 'studio-swatch--active' : ''}`}
                            style={{ backgroundColor: hex }}
                            onClick={() =>
                              emit({ action: 'studio_hair_highlight', value: idx }, (p) => ({
                                ...p,
                                hair: { ...p.hair, highlightColor: idx },
                              }))
                            }
                          />
                        ))}
                      </div>
                    </div>
                  )}
                </div>
              </>
            )}

            {section === 'skin' && renderOverlayAccordions(SKIN_SLOTS)}
            {section === 'makeup' && renderOverlayAccordions(MAKEUP_SLOTS)}
            {section === 'clothing' && renderOutfitAccordions(false)}
            {section === 'accessories' && renderOutfitAccordions(true)}
          </div>

          <footer className="studio-footer">
            <button
              type="button"
              className="studio-btn studio-btn--cancel"
              onClick={() => emit({ action: 'studio_cancel' })}
            >
              Batal
            </button>
            <button
              type="button"
              className="studio-btn studio-btn--save"
              onClick={() => emit({ action: 'studio_confirm' })}
            >
              {studio.isEditMode ? 'Simpan' : 'Simpan & Main'}
            </button>
          </footer>
        </aside>
      </div>

      {/* Floating Vertical Quick-Action Bar (Right edge, mirrors reference floating pills) */}
      <div className="studio-quick-rail">
        <button
          type="button"
          className={`studio-quick-btn ${studio.isUndressPreview ? 'studio-quick-btn--pink' : ''}`}
          title="Lepas Baju"
          onClick={() =>
            emit({ action: 'studio_toggle_undress' }, (p) => ({
              ...p,
              isUndressPreview: !p.isUndressPreview,
            }))
          }
        >
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
            <path d="M8 4 4 7l2 4 2-1v10h8V10l2 1 2-4-4-3-2 2h-4L8 4Z" />
          </svg>
          <span className="studio-quick-tag">Baju</span>
        </button>

        <button
          type="button"
          className={`studio-quick-btn ${studio.cameraFocus === 'face' ? 'studio-quick-btn--matcha' : ''}`}
          title="Fokus Wajah"
          onClick={() =>
            emit({ action: 'studio_camera_focus', focus: 'face' }, (p) => ({
              ...p,
              cameraFocus: 'face',
            }))
          }
        >
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
            <circle cx="12" cy="10" r="4" />
            <path d="M6 20c1.5-3 4-4 6-4s4.5 1 6 4" />
          </svg>
          <span className="studio-quick-tag">Wajah</span>
        </button>

        <button
          type="button"
          className={`studio-quick-btn ${studio.cameraFocus === 'full' ? 'studio-quick-btn--matcha' : ''}`}
          title="Seluruh Tubuh"
          onClick={() =>
            emit({ action: 'studio_camera_focus', focus: 'full' }, (p) => ({
              ...p,
              cameraFocus: 'full',
            }))
          }
        >
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
            <circle cx="12" cy="5" r="2.2" />
            <path d="M12 8v7m-4-4h8m-4 4-3 5m3-5 3 5" />
          </svg>
          <span className="studio-quick-tag">Tubuh</span>
        </button>

        <div className="studio-quick-sep" />

        <button
          type="button"
          className="studio-quick-btn"
          title="Putar Kiri 30°"
          onClick={() => emit({ action: 'studio_camera_rotate', delta: -30 })}
        >
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
            <path d="M3 12a9 9 0 1 0 3-6.7L3 8" />
            <path d="M3 3v5h5" />
          </svg>
          <span className="studio-quick-tag">-30°</span>
        </button>

        <button
          type="button"
          className="studio-quick-btn"
          title="Putar Kanan 30°"
          onClick={() => emit({ action: 'studio_camera_rotate', delta: 30 })}
        >
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
            <path d="M21 12a9 9 0 1 1-3-6.7L21 8" />
            <path d="M21 3v5h-5" />
          </svg>
          <span className="studio-quick-tag">+30°</span>
        </button>

        <div className="studio-quick-sep" />

        <button
          type="button"
          className="studio-quick-btn"
          title="Acak Penampilan"
          onClick={() => emit({ action: 'studio_randomize' })}
        >
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
            <rect x="4" y="4" width="16" height="16" rx="3" />
            <circle cx="9" cy="9" r="1.2" fill="currentColor" />
            <circle cx="15" cy="9" r="1.2" fill="currentColor" />
            <circle cx="12" cy="12" r="1.2" fill="currentColor" />
            <circle cx="9" cy="15" r="1.2" fill="currentColor" />
            <circle cx="15" cy="15" r="1.2" fill="currentColor" />
          </svg>
          <span className="studio-quick-tag">Acak</span>
        </button>
      </div>

      {isBrowserPreview && (
        <div ref={cursorRef} className="inv-cursor" style={{ opacity: 0 }}>
          <svg width="24" height="24" viewBox="0 0 24 24" fill="none" xmlns="http://www.w3.org/2000/svg">
            <path
              d="M3 2L19.5 11.2L12.1 13.1L9.2 20.5L3 2Z"
              fill="#F4F5F7"
              stroke="#0E1117"
              strokeWidth="1.8"
              strokeLinejoin="round"
            />
            <circle cx="4.2" cy="3.2" r="1.4" fill="#FF4B88" />
          </svg>
        </div>
      )}
    </div>
  );
};
