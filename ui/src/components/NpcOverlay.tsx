import React from 'react';
import type { OverlayNpcState } from '../types/npc';
import { ItemIcon } from './inventory/ItemIcon';

interface NpcOverlayProps {
  npc: OverlayNpcState | null;
}

const DEAL_GRID_COLS = 4;
const DEAL_GRID_VISIBLE_ROWS = 3;

function clamp(v: number, min: number, max: number): number {
  if (!Number.isFinite(v)) return min;
  return Math.max(min, Math.min(max, v));
}

function formatMoney(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.max(0, Math.round(amount)) : 0;
  return `$${safe.toLocaleString('en-US')}`;
}

function sliceGridWindow<T extends { index: number }>(
  items: T[],
  selectedIndex: number,
  cols = DEAL_GRID_COLS,
  maxRows = DEAL_GRID_VISIBLE_ROWS
) {
  const total = items.length;
  const totalRows = Math.ceil(total / cols);
  const activeLocal = items.findIndex((it) => it.index === selectedIndex);
  const activeRow = activeLocal >= 0 ? Math.floor(activeLocal / cols) : -1;
  const hasScroll = totalRows > maxRows;
  let startRow = 0;
  if (hasScroll && activeRow >= 0) {
    startRow = clamp(activeRow - 1, 0, totalRows - maxRows);
  }
  const startIdx = startRow * cols;
  const visible = hasScroll ? items.slice(startIdx, startIdx + maxRows * cols) : items;
  const minSlots =
    total === 0
      ? 0
      : Math.min(maxRows * cols, Math.max(cols * 2, Math.ceil(visible.length / cols) * cols));
  const emptyCount = Math.max(0, minSlots - visible.length);
  return {
    visible,
    emptyCount,
    total,
    activeLocal,
    hasScroll,
    thumbHeightPct: hasScroll ? (maxRows / totalRows) * 100 : 100,
    thumbTopPct: hasScroll ? (startRow / totalRows) * 100 : 0,
  };
}

export const NpcOverlay: React.FC<NpcOverlayProps> = ({ npc }) => {
  if (!npc || !npc.sandbox) {
    return null;
  }

  const { prompt, menu, dialogue, quest, chat, trade } = npc;
  if (!prompt && !menu && !dialogue && !quest && !chat && !trade) {
    return null;
  }

  const isBrowserPreview =
    typeof window !== 'undefined' && window.location.search.includes('preview=');

  const promptToneClass =
    prompt?.tone === 'safehouse'
      ? 'npc-ar-wrap--safehouse'
      : prompt?.tone === 'warning'
        ? 'npc-ar-wrap--warning'
        : '';

  const promptKey = prompt?.key || 'E';

  // In-game: rendered statically at bottom-center GPU staging slot (0.50, 0.955)
  // so Ultralight CPU never redraws on camera pan; DX11 visor.hlsl blits & tilts it at native FPS.
  // In ?preview=npc browser mode: position directly on screen with CSS 3D tilt.
  let previewPromptStyle: React.CSSProperties | undefined;
  if (prompt && isBrowserPreview) {
    const vw = window.innerWidth || 1920;
    const vh = window.innerHeight || 1080;
    const px = clamp(prompt.x * vw + 16, 20, Math.max(20, vw - 220));
    const py = clamp(prompt.y * vh - 18, 20, Math.max(20, vh - 72));
    previewPromptStyle = { transform: `translate3d(${px.toFixed(1)}px, ${py.toFixed(1)}px, 0)` };
  }

  const badgeToneClass =
    menu?.badgeTone === 'success'
      ? 'npc-menu-badge--success'
      : menu?.badgeTone === 'warning'
        ? 'npc-menu-badge--warning'
        : '';

  return (
    <div className="npc-layer" aria-live="polite">
      {/* 1. Active Quest Card (Top-Right Visor Card below Money HUD) */}
      {quest && (
        <div className="npc-quest-card">
          <div className="npc-quest-header">
            <span className="npc-quest-title">MISI · {quest.giver || 'WARGA'}</span>
            {quest.rewardTag && <span className="npc-quest-reward">{quest.rewardTag}</span>}
          </div>
          <div className="npc-quest-body">
            <div className="npc-quest-desc">{quest.description}</div>
            {quest.subText && <div className="npc-quest-sub">{quest.subText}</div>}
          </div>
        </div>
      )}

      {/* 2. Simple 3D Visor World Prompt (Static GPU-Staged in-game, native FPS in visor.hlsl) */}
      {prompt && (
        <div
          className={`npc-ar-wrap ${promptToneClass} ${isBrowserPreview ? 'npc-ar-wrap--preview' : 'npc-ar-wrap--gpu-stage'}`}
          style={previewPromptStyle}
        >
          <div className={`npc-ar-callout ${isBrowserPreview ? 'npc-ar-callout--preview' : ''}`}>
            <span className="npc-ar-keycap">{promptKey}</span>
            <div className="npc-ar-meta">
              <span className="npc-ar-name">{prompt.title}</span>
              {prompt.subtitle && <span className="npc-ar-sub">{prompt.subtitle}</span>}
            </div>
          </div>
        </div>
      )}

      {/* 3. Persona-Style Floating World-Anchored Command & Trade/Give Menu (GPU auto left/right in visor.hlsl) */}
      {menu && menu.items.length > 0 && (() => {
        const isWideMenu =
          menu.category === 'trade' || menu.category === 'haggle' || menu.category === 'ai_trade';
        const subToneClass =
          menu.subTone === 'success'
            ? 'npc-menu-subline--success'
            : menu.subTone === 'warning'
              ? 'npc-menu-subline--warning'
              : '';
        const footerTokens = menu.footerHint
          ? menu.footerHint.split('·').map((s) => s.trim()).filter(Boolean)
          : ['↑↓ Pilih', 'Enter', 'Esc'];

        return (
          <div
            className={`npc-menu-stack ${isWideMenu ? 'npc-menu-stack--wide' : ''} ${
              isBrowserPreview ? 'npc-menu-stack--preview' : 'npc-menu-stack--gpu-stage'
            }`}
          >
            <div className="npc-menu-header">
              <span className="npc-menu-title">{menu.title}</span>
              {menu.badge && <span className={`npc-menu-badge ${badgeToneClass}`}>{menu.badge}</span>}
            </div>

            {menu.subLine && (
              <div className={`npc-menu-subline ${subToneClass}`}>{menu.subLine}</div>
            )}

            <div className="npc-menu-list">
              {menu.items.map((item, idx) => {
                const selected = idx === menu.selectedIndex;
                const rowClass = [
                  'npc-menu-row',
                  selected ? 'npc-menu-row--selected' : '',
                  item.isHostile ? 'npc-menu-row--hostile' : '',
                  item.isBack ? 'npc-menu-row--back' : '',
                ]
                  .filter(Boolean)
                  .join(' ');

                return (
                  <div key={`${item.key}-${item.label}-${idx}`} className={rowClass}>
                    <span className="npc-row-key">{item.key}</span>
                    <div className="npc-row-body">
                      <span className="npc-row-label">{item.label}</span>
                      {item.rightTag && <span className="npc-row-tag">{item.rightTag}</span>}
                    </div>
                  </div>
                );
              })}
            </div>

            <div className="npc-menu-footer">
              {footerTokens.map((tok, i) => (
                <span key={i}>{tok}</span>
              ))}
            </div>
          </div>
        );
      })()}

      {/* 4. Dialogue Subtitle / AI Thinking Visor Toast */}
      {dialogue && !chat && (
        <div className={`npc-dialogue-toast ${dialogue.isHostile ? 'npc-dialogue-toast--hostile' : ''}`}>
          <div className="npc-dialogue-meta">
            <span className="npc-dialogue-speaker">{dialogue.speaker || 'WARGA'}</span>
            {dialogue.tag && <span className="npc-dialogue-tag">{dialogue.tag}</span>}
          </div>
          <div className="npc-dialogue-body">
            {dialogue.isThinking ? (
              <span className="npc-thinking-row">
                <span>{dialogue.text || 'Sedang menanggapi'}</span>
                <span className="npc-thinking-dots" aria-hidden="true">
                  <span />
                  <span />
                  <span />
                </span>
              </span>
            ) : (
              <span>&ldquo;{dialogue.text}&rdquo;</span>
            )}
          </div>
        </div>
      )}

      {/* 5. Stage 2 — AI Free Chat Composer (Bottom-Center Curved 3D Visor) */}
      {chat && (
        <div className="npc-chat-composer">
          <div className="npc-chat-header">
            <div className="npc-chat-speaker-group">
              <span className="npc-chat-pill">CHAT</span>
              <span className="npc-chat-speaker">{chat.speaker || 'WARGA'}</span>
              {chat.moodBadge && (
                <span
                  className={`npc-chat-mood ${
                    chat.moodTone === 'success'
                      ? 'npc-chat-mood--success'
                      : chat.moodTone === 'warning'
                        ? 'npc-chat-mood--warning'
                        : ''
                  }`}
                >
                  {chat.moodBadge}
                </span>
              )}
            </div>
            <span className={`npc-chat-provider ${chat.isLiveAi ? 'npc-chat-provider--live' : ''}`}>
              {chat.providerBadge || 'OFFLINE'}
            </span>
          </div>

          {chat.history && chat.history.length > 0 && (
            <div className="npc-chat-history">
              {chat.history.map((turn, idx) => (
                <div
                  key={idx}
                  className={`npc-chat-turn ${turn.isPlayer ? 'npc-chat-turn--player' : 'npc-chat-turn--npc'}`}
                >
                  <span className="npc-chat-turn-role">{turn.isPlayer ? 'KAMU' : chat.speaker || 'NPC'}</span>
                  <span className="npc-chat-turn-text">{turn.text}</span>
                </div>
              ))}
            </div>
          )}

          <div className="npc-chat-input-bar">
            <span className="npc-chat-prompt-glyph" aria-hidden="true">&gt;</span>
            <div className="npc-chat-input-content">
              {chat.buffer ? (
                <>
                  <span className="npc-chat-buffer">{chat.buffer}</span>
                  <span className="npc-chat-caret" aria-hidden="true" />
                </>
              ) : (
                <>
                  <span className="npc-chat-caret npc-chat-caret--leading" aria-hidden="true" />
                  <span className="npc-chat-placeholder">Ketik pesan untuk NPC...</span>
                </>
              )}
            </div>
            <span className="npc-chat-counter">
              {chat.buffer.length}/{chat.maxLength || 110}
            </span>
          </div>

          <div className="npc-chat-footer">
            <span>Enter Kirim</span>
            <span>Backspace Hapus</span>
            <span>Esc Batal</span>
          </div>
        </div>
      )}

      {/* 6. Stage 3 — Dual-Wing Inventory Grid (Give Picker, Trade Picker, Haggle, AI Trade Confirm) */}
      {trade && trade.mode === 'give' && (() => {
        const allItems = trade.items || [];
        const cashItems = allItems.filter((it) => it.isBuy);
        const bagItems = allItems.filter((it) => !it.isBuy);
        const bagWin = sliceGridWindow(bagItems, trade.selectedIndex);
        const activeItem = allItems.find((it) => it.index === trade.selectedIndex) || null;
        const cashFocused = cashItems.some((it) => it.index === trade.selectedIndex);
        const bagFocused = bagWin.activeLocal >= 0;
        const moodToneClass =
          trade.badgeTone === 'success'
            ? 'npc-menu-badge--success'
            : trade.badgeTone === 'warning'
              ? 'npc-menu-badge--warning'
              : '';

        return (
          <div className="npc-deal-stage">
            <div className="npc-deal-wings">
              {/* Left Wing: Recipient Profile & Quick Cash Tiles */}
              <div className="npc-deal-wing npc-deal-wing--narrow npc-deal-wing--left">
                <div className={`npc-grid-panel ${cashFocused ? 'npc-grid-panel--active' : ''}`}>
                  <div className="npc-grid-head">
                    <div className="npc-deal-header-left">
                      <span className="npc-deal-pill npc-deal-pill--buy">BERI</span>
                      <span className="npc-deal-title">{trade.npcName || 'NPC'}</span>
                      {trade.badge && (
                        <span className={`npc-menu-badge ${moodToneClass}`}>{trade.badge}</span>
                      )}
                    </div>
                  </div>

                  <div className="npc-deal-wallets">
                    <div className="npc-deal-wallet-cell">
                      <span className="npc-deal-wallet-k">TUNAI KAMU</span>
                      <span className="npc-deal-wallet-v">{formatMoney(trade.playerCash)}</span>
                    </div>
                    <div className="npc-deal-wallet-cell">
                      <span className="npc-deal-wallet-k">KAS NPC</span>
                      <span className="npc-deal-wallet-v">{formatMoney(trade.npcCash)}</span>
                    </div>
                  </div>

                  {cashItems.length === 0 ? (
                    <div className="npc-grid-empty">Uang tunai di dompet kurang dari $50.</div>
                  ) : (
                    <div className="npc-cash-grid">
                      {cashItems.map((it) => {
                        const selected = it.index === trade.selectedIndex;
                        return (
                          <div
                            key={`cash-${it.index}`}
                            className={`npc-grid-slot npc-grid-slot--cash ${
                              selected ? 'npc-grid-slot--selected' : ''
                            }`}
                          >
                            <div className="npc-grid-icon-wrap">
                              <ItemIcon icon={it.icon || 'cash'} label={it.label} size="md" />
                            </div>
                            <span className="npc-grid-price npc-grid-price--sell">
                              {formatMoney(it.price)}
                            </span>
                            <span className="npc-grid-cash-sub">BERI TUNAI</span>
                          </div>
                        );
                      })}
                    </div>
                  )}
                </div>
              </div>

              {/* Right Wing: Inventory-Style 4x3 Bag Grid */}
              <div className="npc-deal-wing npc-deal-wing--grid npc-deal-wing--right">
                <div className={`npc-grid-panel ${bagFocused ? 'npc-grid-panel--active' : ''}`}>
                  <div className="npc-grid-head">
                    <div className="npc-deal-header-left">
                      <span className="npc-deal-pill npc-deal-pill--sell">TAS</span>
                      <span className="npc-deal-title">BARANG KAMU</span>
                    </div>
                    <div className="npc-deal-header-right">
                      {bagWin.hasScroll ? (
                        <span
                          className={`npc-deal-count-pill ${
                            bagFocused ? 'npc-deal-count-pill--active' : ''
                          }`}
                        >
                          {bagFocused ? `${bagWin.activeLocal + 1}/${bagWin.total}` : `${bagWin.total}`}
                        </span>
                      ) : (
                        <span className="npc-deal-wallet">{bagWin.total} ITEM</span>
                      )}
                    </div>
                  </div>

                  {bagWin.total === 0 ? (
                    <div className="npc-grid-empty">Tidak ada barang di tas yang bisa diberikan.</div>
                  ) : (
                    <div className="npc-deal-list-wrap">
                      <div className="npc-deal-grid">
                        {bagWin.visible.map((it) => {
                          const selected = it.index === trade.selectedIndex;
                          return (
                            <div
                              key={`bag-${it.index}-${it.icon}`}
                              className={`npc-grid-slot ${selected ? 'npc-grid-slot--selected' : ''}`}
                            >
                              {it.quantity > 1 && <span className="npc-grid-qty">x{it.quantity}</span>}
                              {it.price > 0 && <span className="npc-grid-heal">+HP</span>}
                              <div className="npc-grid-icon-wrap">
                                <ItemIcon icon={it.icon} label={it.label} size="md" />
                              </div>
                              <span className="npc-grid-name">{it.label}</span>
                            </div>
                          );
                        })}
                        {Array.from({ length: bagWin.emptyCount }).map((_, idx) => (
                          <div
                            key={`bag-empty-${idx}`}
                            className="npc-grid-slot npc-grid-slot--empty"
                            aria-hidden="true"
                          />
                        ))}
                      </div>
                      {bagWin.hasScroll && (
                        <div className="npc-deal-scrollbar" aria-hidden="true">
                          <div
                            className={`npc-deal-scrollthumb ${
                              bagFocused ? 'npc-deal-scrollthumb--active' : ''
                            }`}
                            style={{
                              height: `${bagWin.thumbHeightPct}%`,
                              top: `${bagWin.thumbTopPct}%`,
                            }}
                          />
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </div>
            </div>

            {activeItem && (
              <div className="npc-deal-inspector">
                <div className="npc-deal-inspector-icon">
                  <ItemIcon
                    icon={activeItem.isBuy ? activeItem.icon || 'cash' : activeItem.icon}
                    label={activeItem.label}
                    size="sm"
                  />
                </div>
                <div className="npc-deal-inspector-meta">
                  <div className="npc-deal-inspector-title">
                    <span>{activeItem.label}</span>
                    {!activeItem.isBuy && activeItem.quantity > 1 && (
                      <span className="npc-deal-qty">x{activeItem.quantity}</span>
                    )}
                    {!activeItem.isBuy && activeItem.price > 0 && (
                      <span className="npc-deal-heal-tag">+HP</span>
                    )}
                  </div>
                  <span className="npc-deal-inspector-sub">
                    {activeItem.isBuy
                      ? `Beri uang tunai langsung ke ${trade.npcName || 'NPC'}`
                      : `Berikan 1 item dari tas ke ${trade.npcName || 'NPC'}`}
                  </span>
                </div>
                <span className="npc-deal-inspector-price npc-deal-price--sell">
                  {activeItem.isBuy ? formatMoney(activeItem.price) : 'HADIAH'}
                </span>
              </div>
            )}

            <div className="npc-deal-footer">
              <span>↑↓←→ Pilih</span>
              <span>Tab / Q·E Pindah Sisi</span>
              <span>Enter Beri</span>
              <span>Esc Kembali</span>
            </div>
          </div>
        );
      })()}

      {trade && trade.mode === 'picker' && (() => {
        const allItems = trade.items || [];
        const buyItems = allItems.filter((it) => it.isBuy);
        const sellItems = allItems.filter((it) => !it.isBuy);
        const buyWin = sliceGridWindow(buyItems, trade.selectedIndex);
        const sellWin = sliceGridWindow(sellItems, trade.selectedIndex);
        const activeItem = allItems.find((it) => it.index === trade.selectedIndex) || null;
        const buyFocused = buyWin.activeLocal >= 0;
        const sellFocused = sellWin.activeLocal >= 0;
        const moodToneClass =
          trade.badgeTone === 'success'
            ? 'npc-menu-badge--success'
            : trade.badgeTone === 'warning'
              ? 'npc-menu-badge--warning'
              : '';

        return (
          <div className="npc-deal-stage">
            <div className="npc-deal-wings">
              {/* Left Wing: NPC Pocket (Buy) 4x3 Grid */}
              <div className="npc-deal-wing npc-deal-wing--grid npc-deal-wing--left">
                <div className={`npc-grid-panel ${buyFocused ? 'npc-grid-panel--active' : ''}`}>
                  <div className="npc-grid-head">
                    <div className="npc-deal-header-left">
                      <span className="npc-deal-pill npc-deal-pill--buy">BELI</span>
                      <span className="npc-deal-title">{trade.npcName || 'NPC'}</span>
                      {trade.badge && (
                        <span className={`npc-menu-badge ${moodToneClass}`}>{trade.badge}</span>
                      )}
                    </div>
                    <div className="npc-deal-header-right">
                      {buyWin.hasScroll && (
                        <span
                          className={`npc-deal-count-pill ${
                            buyFocused ? 'npc-deal-count-pill--active' : ''
                          }`}
                        >
                          {buyFocused ? `${buyWin.activeLocal + 1}/${buyWin.total}` : `${buyWin.total}`}
                        </span>
                      )}
                      <span className="npc-deal-wallet">KAS {formatMoney(trade.npcCash)}</span>
                    </div>
                  </div>

                  {buyWin.total === 0 ? (
                    <div className="npc-grid-empty">NPC tidak membawa barang untuk dijual.</div>
                  ) : (
                    <div className="npc-deal-list-wrap">
                      <div className="npc-deal-grid">
                        {buyWin.visible.map((it) => {
                          const selected = it.index === trade.selectedIndex;
                          return (
                            <div
                              key={`buy-${it.index}-${it.icon}`}
                              className={`npc-grid-slot ${selected ? 'npc-grid-slot--selected' : ''}`}
                            >
                              {it.isIllegal && <span className="npc-grid-flag npc-grid-flag--illegal">ILG</span>}
                              {!it.isIllegal && it.useTransfer && (
                                <span className="npc-grid-flag npc-grid-flag--bank">TF</span>
                              )}
                              {it.quantity > 1 && <span className="npc-grid-qty">x{it.quantity}</span>}
                              <div className="npc-grid-icon-wrap">
                                <ItemIcon icon={it.icon} label={it.label} size="md" />
                              </div>
                              <span className="npc-grid-price">{formatMoney(it.price)}</span>
                            </div>
                          );
                        })}
                        {Array.from({ length: buyWin.emptyCount }).map((_, idx) => (
                          <div
                            key={`buy-empty-${idx}`}
                            className="npc-grid-slot npc-grid-slot--empty"
                            aria-hidden="true"
                          />
                        ))}
                      </div>
                      {buyWin.hasScroll && (
                        <div className="npc-deal-scrollbar" aria-hidden="true">
                          <div
                            className={`npc-deal-scrollthumb ${
                              buyFocused ? 'npc-deal-scrollthumb--active' : ''
                            }`}
                            style={{
                              height: `${buyWin.thumbHeightPct}%`,
                              top: `${buyWin.thumbTopPct}%`,
                            }}
                          />
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </div>

              {/* Right Wing: Player Bag (Sell) 4x3 Grid */}
              <div className="npc-deal-wing npc-deal-wing--grid npc-deal-wing--right">
                <div className={`npc-grid-panel ${sellFocused ? 'npc-grid-panel--active' : ''}`}>
                  <div className="npc-grid-head">
                    <div className="npc-deal-header-left">
                      <span className="npc-deal-pill npc-deal-pill--sell">JUAL</span>
                      <span className="npc-deal-title">TAS KAMU</span>
                    </div>
                    <div className="npc-deal-header-right">
                      {sellWin.hasScroll && (
                        <span
                          className={`npc-deal-count-pill ${
                            sellFocused ? 'npc-deal-count-pill--active' : ''
                          }`}
                        >
                          {sellFocused ? `${sellWin.activeLocal + 1}/${sellWin.total}` : `${sellWin.total}`}
                        </span>
                      )}
                      <span className="npc-deal-wallet">
                        TUNAI {formatMoney(trade.playerCash)}
                        {trade.playerBank > 0 ? ` · BANK ${formatMoney(trade.playerBank)}` : ''}
                      </span>
                    </div>
                  </div>

                  {sellWin.total === 0 ? (
                    <div className="npc-grid-empty">Tidak ada barang di tas yang bisa dijual.</div>
                  ) : (
                    <div className="npc-deal-list-wrap">
                      <div className="npc-deal-grid">
                        {sellWin.visible.map((it) => {
                          const selected = it.index === trade.selectedIndex;
                          return (
                            <div
                              key={`sell-${it.index}-${it.icon}`}
                              className={`npc-grid-slot ${selected ? 'npc-grid-slot--selected' : ''}`}
                            >
                              {it.isIllegal && <span className="npc-grid-flag npc-grid-flag--illegal">ILG</span>}
                              {!it.isIllegal && it.useTransfer && (
                                <span className="npc-grid-flag npc-grid-flag--bank">TF</span>
                              )}
                              {it.quantity > 1 && <span className="npc-grid-qty">x{it.quantity}</span>}
                              <div className="npc-grid-icon-wrap">
                                <ItemIcon icon={it.icon} label={it.label} size="md" />
                              </div>
                              <span className="npc-grid-price npc-grid-price--sell">
                                +{formatMoney(it.price)}
                              </span>
                            </div>
                          );
                        })}
                        {Array.from({ length: sellWin.emptyCount }).map((_, idx) => (
                          <div
                            key={`sell-empty-${idx}`}
                            className="npc-grid-slot npc-grid-slot--empty"
                            aria-hidden="true"
                          />
                        ))}
                      </div>
                      {sellWin.hasScroll && (
                        <div className="npc-deal-scrollbar" aria-hidden="true">
                          <div
                            className={`npc-deal-scrollthumb ${
                              sellFocused ? 'npc-deal-scrollthumb--active' : ''
                            }`}
                            style={{
                              height: `${sellWin.thumbHeightPct}%`,
                              top: `${sellWin.thumbTopPct}%`,
                            }}
                          />
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </div>
            </div>

            {activeItem && (
              <div className="npc-deal-inspector">
                <div className="npc-deal-inspector-icon">
                  <ItemIcon icon={activeItem.icon} label={activeItem.label} size="sm" />
                </div>
                <div className="npc-deal-inspector-meta">
                  <div className="npc-deal-inspector-title">
                    <span>{activeItem.label}</span>
                    {activeItem.quantity > 1 && (
                      <span className="npc-deal-qty">x{activeItem.quantity}</span>
                    )}
                    {activeItem.isIllegal && <span className="npc-deal-illegal">ILEGAL</span>}
                    {activeItem.useTransfer && (
                      <span className="npc-deal-pay-tag npc-deal-pay-tag--transfer">
                        TRANSFER BANK
                      </span>
                    )}
                  </div>
                  <span className="npc-deal-inspector-sub">
                    {activeItem.isBuy
                      ? `Beli dari ${trade.npcName || 'NPC'} · Harga buka`
                      : `Jual ke ${trade.npcName || 'NPC'} · Harga buka`}
                  </span>
                </div>
                <span
                  className={`npc-deal-inspector-price ${
                    activeItem.isBuy ? '' : 'npc-deal-price--sell'
                  }`}
                >
                  {activeItem.isBuy ? formatMoney(activeItem.price) : `+${formatMoney(activeItem.price)}`}
                </span>
              </div>
            )}

            <div className="npc-deal-footer">
              <span>↑↓←→ Pilih</span>
              <span>Tab / Q·E Pindah Sisi</span>
              <span>Enter Tawar</span>
              <span>Esc Kembali</span>
            </div>
          </div>
        );
      })()}

      {trade && (trade.mode === 'haggle' || trade.mode === 'ai_confirm') && (() => {
        const isConfirm = trade.mode === 'ai_confirm';
        const showOpeningDiff =
          !isConfirm && trade.openingPrice > 0 && trade.currentPrice !== trade.openingPrice;
        const pctDiff = showOpeningDiff
          ? Math.round(((trade.currentPrice - trade.openingPrice) / trade.openingPrice) * 100)
          : 0;
        const patienceTone =
          trade.patience <= 1
            ? 'danger'
            : trade.patience * 2 <= trade.maxPatience
              ? 'warning'
              : 'good';
        const dealBadgeTone =
          trade.badgeTone === 'success'
            ? 'npc-menu-badge--success'
            : trade.badgeTone === 'warning'
              ? 'npc-menu-badge--warning'
              : '';

        return (
          <div className="npc-deal-stage">
            <div className="npc-deal-wings">
            {/* Left Wing: Deal & Patience Card */}
            <div className="npc-deal-wing npc-deal-wing--left">
              <div className="npc-deal-header">
                <div className="npc-deal-header-left">
                  <span
                    className={`npc-deal-pill ${
                      trade.activeIsBuy ? 'npc-deal-pill--buy' : 'npc-deal-pill--sell'
                    }`}
                  >
                    {trade.activeIsBuy ? 'BELI' : 'JUAL'}
                  </span>
                  <span className="npc-deal-title">{trade.npcName || 'NPC'}</span>
                </div>
                <span
                  className={`npc-deal-pay-tag ${
                    trade.activeUseTransfer ? 'npc-deal-pay-tag--transfer' : ''
                  }`}
                >
                  {trade.activeUseTransfer ? 'TRANSFER' : 'TUNAI'}
                </span>
              </div>

              <div className="npc-deal-card">
                <div className="npc-deal-hero">
                  <div className="npc-deal-hero-icon">
                    <ItemIcon icon={trade.activeIcon} label={trade.activeLabel} size="lg" />
                  </div>
                  <div className="npc-deal-hero-meta">
                    <div className="npc-deal-hero-name">
                      {trade.activeQty > 1 ? `${trade.activeQty}x ` : ''}
                      {trade.activeLabel}
                    </div>
                    <div className="npc-deal-hero-sub">
                      <span>{trade.activeIsBuy ? 'Beli dari NPC' : 'Jual ke NPC'}</span>
                      {trade.activeIsIllegal && <span className="npc-deal-illegal">ILEGAL</span>}
                    </div>
                  </div>
                </div>

                <div className="npc-deal-price-block">
                  <span className="npc-deal-price-label">
                    {isConfirm ? 'TAWARAN DEAL AI' : 'HARGA NPC SAAT INI'}
                  </span>
                  <div className="npc-deal-price-row">
                    <span className="npc-deal-price-big">{formatMoney(trade.currentPrice)}</span>
                    {showOpeningDiff && (
                      <>
                        <span className="npc-deal-price-old">
                          {formatMoney(trade.openingPrice)}
                        </span>
                        <span className="npc-deal-price-delta">
                          {pctDiff > 0 ? `+${pctDiff}%` : `${pctDiff}%`}
                        </span>
                      </>
                    )}
                  </div>
                </div>

                {trade.maxPatience > 0 && (
                  <div className="npc-deal-patience">
                    <div className="npc-deal-patience-head">
                      <span>KESABARAN NPC</span>
                      <span>
                        {trade.patience}/{trade.maxPatience}
                      </span>
                    </div>
                    <div className="npc-deal-pips">
                      {Array.from({ length: trade.maxPatience }).map((_, idx) => (
                        <span
                          key={idx}
                          className={`npc-deal-pip ${
                            idx < trade.patience ? `npc-deal-pip--${patienceTone}` : ''
                          }`}
                        />
                      ))}
                    </div>
                  </div>
                )}

                <div className="npc-deal-wallets">
                  <div className="npc-deal-wallet-cell">
                    <span className="npc-deal-wallet-k">DOMPET KAMU</span>
                    <span className="npc-deal-wallet-v">{formatMoney(trade.playerCash)}</span>
                  </div>
                  <div className="npc-deal-wallet-cell">
                    <span className="npc-deal-wallet-k">KAS NPC</span>
                    <span className="npc-deal-wallet-v">{formatMoney(trade.npcCash)}</span>
                  </div>
                </div>
              </div>
            </div>

            {/* Right Wing: Haggle / Confirm Actions */}
            <div className="npc-deal-wing npc-deal-wing--right">
              <div className="npc-deal-header">
                <span className="npc-deal-title">
                  {isConfirm ? 'KONFIRMASI DEAL' : 'PILIH TAWARAN'}
                </span>
                {trade.badge && (
                  <span className={`npc-menu-badge ${dealBadgeTone}`}>{trade.badge}</span>
                )}
              </div>

              <div className="npc-deal-list">
                {(trade.options || []).map((opt, idx) => {
                  const selected = idx === trade.selectedIndex;
                  const rowCls = [
                    'npc-deal-opt',
                    selected ? 'npc-deal-opt--selected' : '',
                    opt.isRisky ? 'npc-deal-opt--risky' : '',
                  ]
                    .filter(Boolean)
                    .join(' ');
                  return (
                    <div key={`${opt.key}-${idx}`} className={rowCls}>
                      <span className="npc-row-key">{opt.key}</span>
                      <span className="npc-deal-opt-label">{opt.label}</span>
                      <div className="npc-deal-opt-right">
                        {opt.priceTag && (
                          <span className="npc-deal-opt-price">{opt.priceTag}</span>
                        )}
                        {opt.deltaTag && (
                          <span className="npc-deal-opt-delta">{opt.deltaTag}</span>
                        )}
                      </div>
                    </div>
                  );
                })}
              </div>

              <div className="npc-deal-wing-footer">
                {isConfirm ? (
                  <>
                    <span>↑↓ / 1-2 Pilih</span>
                    <span>Enter Setuju</span>
                    <span>Esc Batal</span>
                  </>
                ) : (
                  <>
                    <span>↑↓ / 1-4 Pilih</span>
                    <span>Enter Konfirmasi</span>
                    <span>Esc Kembali</span>
                  </>
                )}
              </div>
            </div>
            </div>
          </div>
        );
      })()}
    </div>
  );
};
