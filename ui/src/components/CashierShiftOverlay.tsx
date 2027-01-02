import React, { useEffect, useMemo, useRef, useState } from 'react';
import type { OverlayInventoryState } from '../types/inventory';
import type { OverlayCashierShiftState } from '../types/cashier';
import { ItemIcon } from './inventory/ItemIcon';
import { VisorStage } from './visor/VisorStage';

interface CashierShiftOverlayProps {
  inventory: OverlayInventoryState;
  shift: OverlayCashierShiftState;
  onSendCommand: (cmd: Record<string, unknown>) => void;
  onPreviewAction?: (action: string, payload?: Record<string, unknown>) => void;
}

const SCAN_SWEEP_MS = 260;
const EDC_KEYS = ['1', '2', '3', '4', '5', '6', '7', '8', '9', 'C', '0', 'DEL'] as const;

function formatUsd(amount: number): string {
  const safe = Number.isFinite(amount) ? Math.trunc(amount) : 0;
  return `${safe < 0 ? '-' : ''}$${Math.abs(safe).toLocaleString('en-US')}`;
}

const ReportCursor: React.FC<{ initialCursor?: [number, number, number, number, number] }> = ({
  initialCursor,
}) => {
  const isBrowserPreview =
    typeof window !== 'undefined' && window.location.search.includes('preview=');
  const cursorRef = useRef<HTMLDivElement | null>(null);
  const initializedRef = useRef(false);

  useEffect(() => {
    if (!isBrowserPreview) return;
    const onMove = (e: MouseEvent) => {
      const el = cursorRef.current;
      if (!el) return;
      initializedRef.current = true;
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
    if (initializedRef.current || !initialCursor) return;
    const el = cursorRef.current;
    if (!el) return;
    const [cx, cy] = initialCursor;
    el.style.opacity = '1';
    el.style.transform = `translate(${(cx / 10000) * window.innerWidth}px, ${(cy / 10000) * window.innerHeight}px)`;
  }, [initialCursor]);

  if (!isBrowserPreview) return null;

  return (
    <div ref={cursorRef} className="inv-cursor" style={{ opacity: 0 }}>
      <svg className="inv-cursor-svg" width="24" height="24" viewBox="0 0 24 24" fill="none" aria-hidden="true">
        <path d="M2.2 2.2L19.4 9.6L12.3 11.9L9.8 19.2L2.2 2.2Z" fill="#f4f7fb" stroke="#0a0d12" strokeWidth="1.6" strokeLinejoin="miter" />
        <path d="M11.6 11.6L16.2 10.1L12.5 12.5L10.2 16.0L11.6 11.6Z" fill="#ff1f6d" />
      </svg>
    </div>
  );
};

export const CashierShiftOverlay: React.FC<CashierShiftOverlayProps> = ({
  inventory,
  shift,
  onSendCommand,
  onPreviewAction,
}) => {
  const order = shift.order ?? null;
  const report = shift.report ?? null;

  const [scanningIndex, setScanningIndex] = useState<number | null>(null);
  const [uvActive, setUvActive] = useState(false);
  const [changeTray, setChangeTray] = useState<number[]>([]);
  const [edcInput, setEdcInput] = useState('');
  const scanTimerRef = useRef<number | null>(null);

  const step = order?.step ?? null;

  // Reset transient stage state when switching steps or mode
  useEffect(() => {
    setScanningIndex(null);
    setUvActive(false);
    setChangeTray([]);
    setEdcInput('');
    if (scanTimerRef.current !== null) {
      window.clearTimeout(scanTimerRef.current);
      scanTimerRef.current = null;
    }
  }, [shift.mode, step]);

  useEffect(() => {
    return () => {
      if (scanTimerRef.current !== null) {
        window.clearTimeout(scanTimerRef.current);
      }
    };
  }, []);

  const emitShiftCmd = (action: string, extra?: Record<string, unknown>) => {
    if (onPreviewAction) {
      onPreviewAction(action, extra);
      return;
    }
    onSendCommand({ type: 'shift_cmd', action, ...extra });
  };

  const applyEdcKey = (key: string) => {
    if (key === 'C') {
      setEdcInput('');
    } else if (key === 'DEL') {
      setEdcInput((prev) => prev.slice(0, -1));
    } else {
      setEdcInput((prev) => (prev.length < 4 ? prev + key : prev));
    }
  };

  const trayTotal = useMemo(
    () => changeTray.reduce((sum, v) => sum + v, 0),
    [changeTray],
  );

  // Keyboard shortcuts for EDC, Cash, Report, and Esc
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        emitShiftCmd(shift.mode === 'report' ? 'close_report' : 'close');
        return;
      }

      if (shift.mode === 'report') {
        if (e.key === 'Enter') {
          e.preventDefault();
          emitShiftCmd('close_report');
        }
        return;
      }

      if (!order) return;

      if (order.step === 'cash_payment') {
        const lower = e.key.toLowerCase();
        if (lower === 'u') {
          e.preventDefault();
          setUvActive((v) => !v);
        } else if (lower === 'r') {
          e.preventDefault();
          setUvActive(false);
          emitShiftCmd('reject_fake');
        } else if (e.key === 'Backspace' && !order.isKeepTheChangeActive) {
          e.preventDefault();
          setChangeTray([]);
        } else if (e.key === 'Enter') {
          e.preventDefault();
          emitShiftCmd('submit_cash', {
            amount: order.isKeepTheChangeActive ? 0 : trayTotal,
          });
        }
      } else if (order.step === 'edc_payment') {
        if (e.key >= '0' && e.key <= '9') {
          e.preventDefault();
          applyEdcKey(e.key);
        } else if (e.key === 'Backspace') {
          e.preventDefault();
          applyEdcKey('DEL');
        } else if (e.key === 'Enter') {
          e.preventDefault();
          const entered = Number.parseInt(edcInput || '0', 10) || 0;
          emitShiftCmd('submit_edc', { amount: entered });
        }
      }
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [shift.mode, order, trayTotal, edcInput]);

  if (shift.mode === 'report' && report) {
    const highGrade = report.grade === 'S' || report.grade === 'A';
    const gradeClass =
      report.grade === 'S'
        ? 'cs-grade--s'
        : highGrade
          ? 'cs-grade--a'
          : 'cs-grade--std';

    return (
      <div className="inv-backdrop cs-report-backdrop">
        <div className="inv-panel cs-report-card">
          <div className="cs-report-head">
            <div className="cs-report-titles">
              <div className="cs-report-title">LAPORAN SHIFT KASIR</div>
              <div className="cs-report-sub">
                {report.storeName} &middot; {report.endReasonLabel}
              </div>
            </div>
            <div className={`cs-grade ${gradeClass}`}>{report.grade}</div>
          </div>

          <div className="cs-report-kpis">
            <div className="cs-kpi">
              <span className="cs-kpi-label">PELANGGAN</span>
              <strong className="cs-kpi-val">{report.customersServed}</strong>
              <span className="cs-kpi-sub">{report.accurateCount} pas</span>
            </div>
            <div className="cs-kpi">
              <span className="cs-kpi-label">AKURASI</span>
              <strong
                className={`cs-kpi-val ${
                  report.accuracyPercent >= 85 ? 'cs-text-ok' : 'cs-text-warn'
                }`}
              >
                {report.customersServed > 0 ? `${report.accuracyPercent}%` : '-'}
              </strong>
              <span className="cs-kpi-sub">ketepatan</span>
            </div>
            <div className="cs-kpi">
              <span className="cs-kpi-label">STREAK</span>
              <strong className="cs-kpi-val">{report.bestStreak}x</strong>
              <span className="cs-kpi-sub">terbaik</span>
            </div>
            <div className="cs-kpi">
              <span className="cs-kpi-label">DURASI</span>
              <strong className="cs-kpi-val cs-kpi-val--muted">{report.durationDisplay}</strong>
              <span className="cs-kpi-sub">waktu shift</span>
            </div>
          </div>

          <div className="cs-fin-box">
            <div className="cs-fin-row">
              <span>Upah &amp; Bonus Shift</span>
              <strong className={report.wagesEarned > 0 ? 'cs-text-ok' : 'cs-text-muted'}>
                {report.wagesEarned > 0
                  ? `${formatUsd(report.wagesEarned)} (${report.wageDestination})`
                  : '$0'}
              </strong>
            </div>
            <div className="cs-fin-row">
              <span>
                {report.tippedCustomersCount > 0
                  ? `Tip Jar (${report.tippedCustomersCount}x tip)`
                  : 'Tip Jar Pelanggan'}
              </span>
              <strong className={report.tipsEarned > 0 ? 'cs-text-accent' : 'cs-text-muted'}>
                {report.tipsEarned > 0
                  ? `+${formatUsd(report.tipsEarned)} (${report.tipDestination})`
                  : '$0'}
              </strong>
            </div>
            <div className="cs-fin-divider" />
            <div className="cs-fin-row cs-fin-row--total">
              <span>TOTAL PENDAPATAN</span>
              <strong className="cs-text-ok">{formatUsd(report.totalEarned)}</strong>
            </div>
          </div>

          <div className="cs-vigilance">
            <span>Cek KTP Tepat: {report.idChecksCorrect}</span>
            <span>Uang Palsu Dicegat: {report.counterfeitsCaught}</span>
          </div>

          <button
            type="button"
            className="cs-cta cs-cta--active"
            onClick={() => emitShiftCmd('close_report')}
          >
            TUTUP LAPORAN
          </button>
        </div>
        <ReportCursor initialCursor={inventory.cursor} />
      </div>
    );
  }

  if (!order) return null;

  const processedCount = order.items.filter((i) => i.isScanned || i.isRejected).length;
  const scannedItems = order.items.filter((i) => i.isScanned && !i.isRejected);
  const isEdc = order.paymentMethod === 'edc';

  const handleScanClick = (idx: number) => {
    const item = order.items[idx];
    if (!item || item.isScanned || item.isRejected || scanningIndex !== null) return;
    setScanningIndex(idx);
    scanTimerRef.current = window.setTimeout(() => {
      setScanningIndex(null);
      scanTimerRef.current = null;
      emitShiftCmd('scan', { index: idx });
    }, SCAN_SWEEP_MS);
  };

  const renderWorkstation = () => {
    if (order.step === 'scanning') {
      return (
        <div className="cs-stage">
          <div className="cs-stage-head">
            <span className="cs-stage-title">MEJA KASIR</span>
            <span
              className={`cs-stage-meta ${
                processedCount === order.items.length ? 'cs-text-ok' : ''
              }`}
            >
              {processedCount} / {order.items.length} diproses
            </span>
          </div>

          <div className={`cs-scan-grid cs-scan-grid--${Math.min(3, Math.max(1, order.items.length))}`}>
            {order.items.map((item, idx) => {
              const isSweeping = scanningIndex === idx;
              const canScan = scanningIndex === null && !item.isScanned && !item.isRejected;
              return (
                <button
                  key={`${item.itemName}-${idx}`}
                  type="button"
                  disabled={!canScan}
                  onClick={() => handleScanClick(idx)}
                  className={`cs-scan-card ${
                    item.isScanned
                      ? 'cs-scan-card--ok'
                      : item.isRejected
                        ? 'cs-scan-card--rej'
                        : isSweeping
                          ? 'cs-scan-card--sweeping'
                          : ''
                  }`}
                >
                  <div className="cs-scan-top">
                    {item.isScanned || item.isRejected ? (
                      <span
                        className={`cs-status-tag ${
                          item.isScanned ? 'cs-text-ok' : 'cs-text-warn'
                        }`}
                      >
                        {item.isScanned ? 'SCAN OK' : 'DITOLAK'}
                      </span>
                    ) : (
                      <span />
                    )}
                    {item.isAgeRestricted && <span className="cs-pill-accent">21+</span>}
                  </div>

                  <div className="cs-scan-icon">
                    <ItemIcon icon={item.icon} label={item.label} size="lg" />
                  </div>

                  <div className="cs-scan-name">
                    {item.quantity}x {item.label}
                  </div>
                  <div className="cs-scan-price">{formatUsd(item.subtotal)}</div>
                  <div className="cs-scan-barcode">|||| {item.barcode}</div>

                  {isSweeping && <div className="cs-laser-sweep" />}
                </button>
              );
            })}
          </div>

          <div className="cs-scan-prompt">
            <div className="cs-scan-prompt-title">SCANNER BARCODE SIAP</div>
            <div className="cs-scan-prompt-sub">Klik kartu barang di atas untuk memindai.</div>
          </div>
        </div>
      );
    }

    if (order.step === 'id_verification' && order.idCard) {
      const id = order.idCard;
      const initial = (id.fullName.trim()[0] || '?').toUpperCase();
      return (
        <div className="cs-stage">
          <div className="cs-stage-head">
            <span className="cs-stage-title">VERIFIKASI KTP SAN ANDREAS</span>
            <span className="cs-stage-meta">
              Min. 21 thn &amp; aktif (Tahun {id.currentYear})
            </span>
          </div>

          <div className="cs-id-card">
            <div className="cs-id-head">
              <span className="cs-id-issuer">STATE OF SAN ANDREAS &middot; ID CARD</span>
              <span className="cs-id-serial">{id.serialNumber}</span>
            </div>
            <div className="cs-id-body">
              <div className="cs-id-avatar">{initial}</div>
              <div className="cs-id-fields">
                <div className="cs-id-field">
                  <span>NAMA LENGKAP</span>
                  <strong>{id.fullName}</strong>
                </div>
                <div className="cs-id-row">
                  <div className="cs-id-field">
                    <span>TANGGAL LAHIR</span>
                    <strong className="cs-text-warn">{id.dobDisplay}</strong>
                  </div>
                  <div className="cs-id-field">
                    <span>BERLAKU S/D</span>
                    <strong className="cs-text-aqua">{id.expiryDisplay}</strong>
                  </div>
                </div>
              </div>
            </div>
          </div>

          <div className="cs-id-actions">
            <button
              type="button"
              className="cs-btn-approve"
              onClick={() => emitShiftCmd('id_approve')}
            >
              LOLOSKAN ID (SAH)
            </button>
            <button
              type="button"
              className="cs-btn-reject"
              onClick={() => emitShiftCmd('id_reject')}
            >
              TOLAK BARANG 21+
            </button>
          </div>
        </div>
      );
    }

    if (order.step === 'cash_payment') {
      const due = order.activeExpectedChange;
      const exact = trayTotal === due;
      const denoms =
        order.cashDrawerDenominations.length > 0
          ? order.cashDrawerDenominations
          : [50, 20, 10, 5, 1];

      return (
        <div className="cs-stage">
          <div className="cs-stage-head">
            <span className="cs-stage-title">UANG TUNAI ({formatUsd(order.cashTendered)})</span>
            <div className="cs-cash-tools">
              <button
                type="button"
                className={`cs-tool-btn ${uvActive ? 'cs-tool-btn--uv' : ''}`}
                onClick={() => setUvActive((v) => !v)}
              >
                {uvActive ? 'UV: AKTIF' : 'LAMPU UV'}
              </button>
              <button
                type="button"
                className="cs-tool-btn cs-tool-btn--warn"
                onClick={() => {
                  setUvActive(false);
                  emitShiftCmd('reject_fake');
                }}
              >
                TOLAK PALSU
              </button>
            </div>
          </div>

          <div className="cs-bills-row">
            {order.cashBills.map((bill, idx) => {
              const revealGenuine = uvActive && !bill.isCounterfeit;
              return (
                <div
                  key={`${bill.serialNumber}-${idx}`}
                  className={`cs-bill ${
                    uvActive
                      ? revealGenuine
                        ? 'cs-bill--uv-ok'
                        : 'cs-bill--uv-fake'
                      : ''
                  }`}
                >
                  <div className="cs-bill-val">{formatUsd(bill.value)}</div>
                  <div className="cs-bill-serial">{bill.serialNumber}</div>
                  {revealGenuine && <div className="cs-uv-thread" />}
                </div>
              );
            })}
          </div>

          {order.isKeepTheChangeActive ? (
            <>
              <div className="cs-tip-card">
                <div className="cs-tip-head">
                  <span>TIP PELANGGAN &middot; AMBIL KEMBALIAN</span>
                  <strong>+{formatUsd(order.activeTipAmount)}</strong>
                </div>
                <div className="cs-tip-quote">
                  &ldquo;Kembaliannya ambil aja ya, buat tip.&rdquo;
                </div>
                <div className="cs-tip-note">
                  Tidak perlu kembalian. Langsung masuk Tip Jar shift (tetap bisa cek UV).
                </div>
              </div>

              <button
                type="button"
                className="cs-cta cs-cta--active"
                onClick={() => emitShiftCmd('submit_cash', { amount: 0 })}
              >
                TERIMA &amp; SIMPAN TIP (+{formatUsd(order.activeTipAmount)})
              </button>
            </>
          ) : (
            <>
              <div className="cs-tray">
                <div className="cs-tray-head">
                  <span className="cs-tray-label">TRAY KEMBALIAN</span>
                  <div className="cs-tray-right">
                    <span className={`cs-tray-total ${exact ? 'cs-text-ok' : 'cs-text-warn'}`}>
                      Terpasang: {formatUsd(trayTotal)}
                    </span>
                    <button
                      type="button"
                      className="cs-reset-btn"
                      disabled={changeTray.length === 0}
                      onClick={() => setChangeTray([])}
                    >
                      Reset
                    </button>
                  </div>
                </div>
                <div className="cs-tray-chips">
                  {changeTray.length === 0 ? (
                    <span className="cs-tray-empty">
                      Klik pecahan di bawah untuk merakit kembalian.
                    </span>
                  ) : (
                    changeTray.map((val, idx) => (
                      <button
                        key={`${val}-${idx}`}
                        type="button"
                        className="cs-chip"
                        onClick={() =>
                          setChangeTray((prev) => prev.filter((_, i) => i !== idx))
                        }
                      >
                        ${val} &times;
                      </button>
                    ))
                  )}
                </div>
              </div>

              <div className="cs-denoms">
                {denoms.map((d) => (
                  <button
                    key={d}
                    type="button"
                    className="cs-denom-btn"
                    disabled={changeTray.length >= 16}
                    onClick={() => setChangeTray((prev) => [...prev, d])}
                  >
                    +${d}
                  </button>
                ))}
              </div>

              <button
                type="button"
                className={`cs-cta ${exact ? 'cs-cta--active' : ''}`}
                onClick={() => emitShiftCmd('submit_cash', { amount: trayTotal })}
              >
                SERAHKAN ({formatUsd(trayTotal)})
              </button>
            </>
          )}
        </div>
      );
    }

    if (order.step === 'edc_payment') {
      const entered = Number.parseInt(edcInput || '0', 10) || 0;
      const exact = entered > 0 && entered === order.activeTotalPrice;

      return (
        <div className="cs-stage cs-stage--edc">
          <div className="cs-stage-head">
            <span className="cs-stage-title cs-text-aqua">MESIN EDC FLEECA</span>
          </div>

          <div className="cs-edc-shell">
            <div className="cs-edc-display">
              <span>NOMINAL INPUT</span>
              <strong>{edcInput ? `$${edcInput}` : '$0'}</strong>
            </div>

            <div className="cs-edc-keypad">
              {EDC_KEYS.map((k) => (
                <button
                  key={k}
                  type="button"
                  className="cs-edc-key"
                  onClick={() => applyEdcKey(k)}
                >
                  {k}
                </button>
              ))}
            </div>

            <button
              type="button"
              className={`cs-cta ${exact ? 'cs-cta--active' : ''}`}
              onClick={() => emitShiftCmd('submit_edc', { amount: entered })}
            >
              PROSES KARTU
            </button>
          </div>
        </div>
      );
    }

    return null;
  };

  const leftWing = (
    <>
      <div className="inv-panel inv-wing-topbar">
        <div className="inv-topbar-group">
          <button
            type="button"
            className="inv-back-btn"
            onClick={() => emitShiftCmd('close')}
          >
            <span className="inv-keycap">ESC</span>
            <span>TUTUP</span>
          </button>
          <span className="shop-store-title">{shift.storeName}</span>
          {shift.isNightShift && (
            <span className="cs-pill-accent">MALAM +${shift.nightBonus}</span>
          )}
        </div>
        <div className="cs-topbar-stats">
          <span className="cs-stat-pill cs-text-ok">UPAH {formatUsd(shift.wagesEarned)}</span>
          <span className="cs-stat-pill cs-text-accent">TIP {formatUsd(shift.tipsEarned)}</span>
          <span className="cs-stat-pill">{shift.currentStreak}x</span>
        </div>
      </div>

      <div className="inv-panel cs-workstation">
        {renderWorkstation()}
        {shift.notice && (
          <div
            className={`cs-notice ${
              shift.noticeIsPositive ? 'cs-notice--ok' : 'cs-notice--warn'
            }`}
          >
            {shift.notice}
          </div>
        )}
      </div>
    </>
  );

  const paidLabel =
    order.step === 'cash_payment'
      ? formatUsd(order.cashTendered)
      : order.step === 'edc_payment'
        ? 'KARTU EDC'
        : '-';
  const dueLabel =
    order.step === 'cash_payment'
      ? formatUsd(order.activeExpectedChange)
      : order.step === 'edc_payment'
        ? '$0'
        : '-';

  const rightWing = (
    <>
      <div className="inv-panel inv-wing-topbar inv-wing-topbar--status">
        <span className="cs-receipt-title">STRUK KASIR</span>
        <span className={`cs-pay-badge ${isEdc ? 'cs-pay-badge--edc' : 'cs-pay-badge--cash'}`}>
          {isEdc ? 'KARTU EDC' : 'TUNAI'}
        </span>
      </div>

      <div className="inv-panel cs-receipt-panel">
        <div className="cs-receipt-list">
          {scannedItems.length === 0 ? (
            <div className="cs-receipt-empty">Belum ada barang discan</div>
          ) : (
            scannedItems.map((item, idx) => (
              <div key={`${item.itemName}-${idx}`} className="cs-receipt-row">
                <span className="cs-receipt-name">
                  {item.quantity}x {item.label}
                </span>
                <strong className="cs-text-ok">{formatUsd(item.subtotal)}</strong>
              </div>
            ))
          )}
        </div>

        <div className="cs-receipt-summary">
          <div className="cs-sum-row cs-sum-row--total">
            <span>Total Belanja</span>
            <strong>{formatUsd(order.activeTotalPrice)}</strong>
          </div>
          <div className="cs-sum-row">
            <span>Dibayar Pelanggan</span>
            <span>{paidLabel}</span>
          </div>
          {!isEdc && (
            <div className="cs-sum-row cs-sum-row--due">
              {order.step === 'cash_payment' && order.isKeepTheChangeActive ? (
                <>
                  <span>Tip Kembalian</span>
                  <strong className="cs-text-accent">
                    +{formatUsd(order.activeTipAmount)}
                  </strong>
                </>
              ) : (
                <>
                  <span>Kembalian Wajib</span>
                  <strong className="cs-text-ok">{dueLabel}</strong>
                </>
              )}
            </div>
          )}
        </div>
      </div>
    </>
  );

  return <VisorStage left={leftWing} right={rightWing} initialCursor={inventory.cursor} />;
};
