import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDateTime, FRAUD_TYPES } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'
import { loadFraudDispositions, dispositionBadgeMeta } from './FraudAlertDetailPage'

export function AntiFraud({ onChanged }) {
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const initTab = searchParams.get('tab')
  const [tab, setTab] = useState(['rules', 'blocked'].includes(initTab) ? initTab : 'rules') // rules | blocked
  const [rulesData, setRulesData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [blockedData, setBlockedData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [dispositions, setDispositions] = useState(() => loadFraudDispositions())
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [modalRule, setModalRule] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    setDispositions(loadFraudDispositions())
    if (tab === 'rules') {
      const r = await api.antiFraudRules({ q, page: p, pageSize: ps })
      setRulesData(r.data)
    } else {
      const r = await api.blockedEntries({ q, page: p, pageSize: ps })
      setBlockedData(r.data)
    }
  }
  useEffect(() => { load(page, pageSize) }, [tab, page, pageSize])

  const delRule = async (r) => {
    if (!confirm(`Xóa quy tắc ${r.ruleCode}?`)) return
    try {
      const res = await api.deleteAntiFraudRule(r.id)
      setMsg({ ok: true, text: res.data.msg })
      load(page, pageSize)
      onChanged?.()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport(
    tab === 'rules'
      ? {
          title: 'Quy tắc Chống gian lận (Anti-Fraud Rules)',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Quy tắc Chống gian lận Anti-Fraud',
            fileName: 'anti-fraud-rules.xlsx',
            columns: [
              { header: 'Mã quy tắc', key: 'ruleCode', width: 16 },
              { header: 'Tên quy tắc', key: 'ruleName', width: 32 },
              { header: 'Loại kiểm soát', key: 'ruleTypeText', width: 26 },
              { header: 'Ngưỡng tối đa', key: 'maxThreshold', width: 14 },
              { header: 'Cửa sổ (giờ)', key: 'windowHours', width: 14 },
              { header: 'Hành động', key: 'actionText', width: 16 }
            ],
            rows: rulesData.items || []
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'QUY TẮC CHỐNG GIAN LẬN ANTI-FRAUD',
            fileName: 'anti-fraud-rules.pdf',
            columns: [
              { header: 'Mã', key: 'ruleCode', width: 14 },
              { header: 'Tên quy tắc', key: 'ruleName', width: 28 },
              { header: 'Loại', key: 'ruleTypeText', width: 24 },
              { header: 'Ngưỡng', key: 'maxThreshold', width: 10 },
              { header: 'Hành động', key: 'actionText', width: 14 }
            ],
            rows: rulesData.items || []
          })
        }
      : {
          title: 'Nhật ký Lượt vi phạm bị chặn (Blocked Log)',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Nhật ký Lượt vi phạm Anti-Fraud bị chặn',
            fileName: 'anti-fraud-blocked-logs.xlsx',
            columns: [
              { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
              { header: 'Mã tem / Voucher', key: 'entryCode', width: 20 },
              { header: 'SĐT', key: 'phone', width: 16 },
              { header: 'Thiết bị / IP', key: 'deviceFingerprint', width: 22 },
              { header: 'Quy tắc', key: 'ruleName', width: 26 },
              { header: 'Hành động', key: 'actionTaken', width: 14 },
              { header: 'Ngân sách bảo vệ (đ)', key: 'estimatedSavedValue', width: 18 },
              { header: 'Lý do', key: 'reason', width: 36 }
            ],
            rows: blockedData.items || []
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'NHẬT KÝ GIAN LẬN BỊ HỆ THỐNG CHẶN (BLOCKED ENTRIES)',
            subtitle: `Trang ${blockedData.page} · Tổng ${blockedData.totalCount} lượt chặn`,
            fileName: 'anti-fraud-blocked-logs.pdf',
            columns: [
              { header: 'Chiến dịch', key: 'campaignCode', width: 14 },
              { header: 'Mã tem', key: 'entryCode', width: 16 },
              { header: 'SĐT', key: 'phone', width: 14 },
              { header: 'Quy tắc', key: 'ruleName', width: 22 },
              { header: 'Hành động', key: 'actionTaken', width: 12 },
              { header: 'Bảo vệ (đ)', key: 'estimatedSavedValue', width: 14 }
            ],
            rows: blockedData.items || []
          })
        },
    [tab, rulesData, blockedData]
  )

  return (
    <div data-no-row-detail="true">
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'rules' ? 'active' : ''}`} onClick={() => { setTab('rules'); setPage(1); setSearchParams({ tab: 'rules' }, { replace: true }) }}>Quy tắc Chống gian lận (Anti-Fraud Rules)</button>
        <button type="button" className={`tab-btn ${tab === 'blocked' ? 'active' : ''}`} onClick={() => { setTab('blocked'); setPage(1); setSearchParams({ tab: 'blocked' }, { replace: true }) }}>Nhật ký Lượt vi phạm bị chặn (Blocked Log)</button>
      </div>

      {tab === 'rules' ? (
        <div className="card">
          <div className="card-header">
            <h1 className="card-title">Cấu hình Quy tắc Chống gian lận theo SĐT, Thiết bị & Tần suất</h1>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setModalRule({})}><Icon name="plus" size={14} /> Thêm quy tắc</button>
            </div>
          </div>

          <div className="filter-bar">
            <div className="f-item" style={{ maxWidth: 300 }}>
              <label>Tìm mã / tên quy tắc</label>
              <input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
            </div>
            <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Tìm</button>
          </div>

          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Mã</th><th>Tên quy tắc</th><th>Loại kiểm soát</th><th className="right">Ngưỡng tối đa</th><th className="right">Khung giờ</th><th>Xử lý</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {(rulesData.items || []).map(r => (
                  <tr
                    key={r.id}
                    className="clickable"
                    data-no-row-detail="true"
                    onClick={() => nav(`/fraud-alerts/rule-${r.id}`)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>{r.ruleCode}</td>
                    <td><strong>{r.ruleName}</strong><div className="muted cell-ellipsis">{r.description}</div></td>
                    <td><Badge text={r.ruleTypeText} css="info" /></td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{r.maxThreshold} lượt</td>
                    <td className="right tnum">{r.windowHours} giờ</td>
                    <td><Badge text={r.actionText} css={r.action === 0 ? 'danger' : 'warning'} /></td>
                    <td><Badge text={r.isActive ? 'Đang bật' : 'Tắt'} css={r.isActive ? 'success' : 'secondary'} /></td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/fraud-alerts/rule-${r.id}`)}>Chi tiết ›</button>
                        <button type="button" className="btn ghost xs" onClick={() => setModalRule(r)}><Icon name="edit" size={12} /></button>
                        <button type="button" className="btn gray xs" onClick={() => delRule(r)}><Icon name="trash" size={12} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={rulesData.page} pageSize={pageSize} totalCount={rulesData.totalCount} totalPages={rulesData.totalPages}
            onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
        </div>
      ) : (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Nhật ký Gian lận bị hệ thống chặn (Blocked Entries)</h2>
            <div className="row" style={{ gap: 8 }}>
              <input style={{ width: 230 }} placeholder="Tìm SĐT, Thiết bị, Chiến dịch..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
              <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /></button>
            </div>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Thời điểm</th><th>Chiến dịch</th><th>Mã tem / Voucher</th><th>SĐT</th><th>Thiết bị / IP</th><th>Quy tắc</th><th>Hành động</th><th className="right">Ngân sách bảo vệ</th><th>Lý do</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {(blockedData.items || []).map(b => {
                  const dispMeta = dispositionBadgeMeta(dispositions[`alert-${b.id}`]?.status)
                  return (
                    <tr
                      key={b.id}
                      className="clickable"
                      data-no-row-detail="true"
                      onClick={() => nav(`/fraud-alerts/${b.id}`)}
                    >
                      <td className="muted tnum">{fmtDateTime(b.createdAt)}</td>
                      <td className="mono" style={{ fontWeight: 600 }}>{b.campaignCode || '—'}</td>
                      <td className="mono">{b.entryCode || '—'}</td>
                      <td className="mono">{b.phone || '—'}</td>
                      <td className="mono muted">{b.deviceFingerprint || b.ipAddress || '—'}</td>
                      <td>{b.ruleName}</td>
                      <td>
                        <div className="row" style={{ gap: 4 }}>
                          <Badge text={b.actionTaken} css={b.actionTaken === 'Blocked' ? 'danger' : 'warning'} />
                          {dispMeta && <Badge text={dispMeta.text} css={dispMeta.css} />}
                        </div>
                      </td>
                      <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(b.estimatedSavedValue)}</td>
                      <td><div className="cell-ellipsis" title={b.reason}>{b.reason}</div></td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/fraud-alerts/${b.id}`)}>Chi tiết ›</button>
                      </td>
                    </tr>
                  )
                })}
                {(blockedData.items || []).length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 20 }}>Chưa có lượt vi phạm nào.</td></tr>}
              </tbody>
            </table>
          </div>
          <Pager page={blockedData.page} pageSize={pageSize} totalCount={blockedData.totalCount} totalPages={blockedData.totalPages}
            onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
        </div>
      )}

      {modalRule && <RuleModal initial={modalRule.id ? modalRule : null} onClose={() => setModalRule(null)} onSaved={(m) => { setModalRule(null); setMsg({ ok: true, text: m }); load(page, pageSize) }} />}
    </div>
  )
}

function RuleModal({ initial, onClose, onSaved }) {
  const [f, setF] = useState({
    ruleCode: initial?.ruleCode || '',
    ruleName: initial?.ruleName || '',
    ruleType: initial?.ruleType ?? 0,
    maxThreshold: initial?.maxThreshold ?? 5,
    windowHours: initial?.windowHours ?? 24,
    action: initial?.action ?? 0,
    isActive: initial?.isActive ?? true,
    description: initial?.description || ''
  })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      const payload = { ...f, ruleType: Number(f.ruleType), maxThreshold: Number(f.maxThreshold), windowHours: Number(f.windowHours), action: Number(f.action) }
      const r = initial ? await api.updateAntiFraudRule(initial.id, payload) : await api.createAntiFraudRule(payload)
      onSaved(r.data.msg)
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title={initial ? `Sửa quy tắc ${initial.ruleCode}` : 'Thêm quy tắc Anti-Fraud mới'} onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu quy tắc</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Mã quy tắc"><input disabled={!!initial} placeholder="Tự sinh nếu để trống" value={f.ruleCode} onChange={e => setF({ ...f, ruleCode: e.target.value })} /></Field>
        <Field label="Tên quy tắc *"><input placeholder="VD: Chặn SĐT quay > 3 lần/ngày" value={f.ruleName} onChange={e => setF({ ...f, ruleName: e.target.value })} /></Field>
        <Field label="Loại kiểm soát">
          <select value={f.ruleType} onChange={e => setF({ ...f, ruleType: Number(e.target.value) })}>
            {FRAUD_TYPES.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
          </select>
        </Field>
        <Field label="Ngưỡng tối đa (lượt) *"><input type="number" min="1" value={f.maxThreshold} onChange={e => setF({ ...f, maxThreshold: e.target.value })} /></Field>
        <Field label="Cửa sổ thời gian (giờ)"><input type="number" min="1" value={f.windowHours} onChange={e => setF({ ...f, windowHours: e.target.value })} /></Field>
        <Field label="Hành động khi vi phạm">
          <select value={f.action} onChange={e => setF({ ...f, action: Number(e.target.value) })}>
            <option value={0}>Chặn ngay (Block)</option>
            <option value={1}>Ghi cảnh báo (Warn)</option>
          </select>
        </Field>
      </div>
      <div style={{ marginTop: 10 }}>
        <Field label="Mô tả chi tiết"><textarea rows={2} value={f.description} onChange={e => setF({ ...f, description: e.target.value })} /></Field>
        <label className="row" style={{ marginTop: 8, cursor: 'pointer' }}>
          <input type="checkbox" checked={f.isActive} onChange={e => setF({ ...f, isActive: e.target.checked })} />
          <span>Kích hoạt quy tắc này</span>
        </label>
      </div>
    </Modal>
  )
}

export function PromoBi() {
  const [tab, setTab] = useState('roi') // roi | ledger
  const [bi, setBi] = useState(null)
  const [deep, setDeep] = useState(null)
  const [ledger, setLedger] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [err, setErr] = useState('')

  const loadLedgers = async (p = 1, ps = 15) => {
    try {
      const r = await api.budgetLedgers({ page: p, pageSize: ps })
      setLedger(r.data)
    } catch { /* ignore */ }
  }

  useEffect(() => {
    Promise.all([api.promoBi(), api.deepBi().catch(() => ({ data: null }))])
      .then(([r, d]) => { setBi(r.data); setDeep(d?.data) })
      .catch(e => setErr(e.message))
    loadLedgers(1, 15)
  }, [])

  useVinaPageExport(
    tab === 'ledger'
      ? {
          title: 'Sổ cái Biến động Ngân sách Khuyến mãi (Budget Ledger)',
          onExportExcel: () => api.exportBudgetLedgersXlsx(),
          onExportPdf: () => api.exportBudgetLedgersPdf()
        }
      : {
          title: 'Báo cáo ROI Khuyến mãi, Kênh & Phễu Voucher BI',
          onExportExcel: () => api.exportBiExcel(),
          onExportPdf: () => api.exportBiPdf()
        },
    [tab]
  )

  if (err) return <Flash msg={{ ok: false, text: err }} />
  if (!bi) return <div className="card muted">Đang tổng hợp báo cáo ROI &amp; Redemption BI…</div>

  const s = bi.summary
  const maxGmv = Math.max(1, ...(bi.campaignRoi || []).map(c => c.estimatedGmv))
  const fn = deep?.funnel

  return (
    <>
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'roi' ? 'active' : ''}`} onClick={() => setTab('roi')}>
          1. Phễu Voucher, Kênh &amp; Phân tích ROI
        </button>
        <button type="button" className={`tab-btn ${tab === 'ledger' ? 'active' : ''}`} onClick={() => setTab('ledger')}>
          2. Sổ cái Ngân sách (Budget Ledger · {ledger.totalCount})
        </button>
      </div>

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Ngân sách đã chi &amp; Burn-rate</span><div className="kpi-icon"><Icon name="bar" size={17} /></div></div>
          <div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(s.totalBudgetUsed)}</div>
          <div className="kpi-sub"><span>Burn-rate: <strong>{s.burnRatePct}%</strong> / {fmtMoney(s.totalBudgetCap)}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">GMV Gia tăng &amp; Hệ số ROI</span><div className="kpi-icon"><Icon name="award" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 19 }}>{fmtMoney(s.estimatedGmv)}</div>
          <div className="kpi-sub"><span>ROI: <strong style={{ color: 'var(--ok)' }}>{s.netRoiMultiplier}x</strong> (+{s.netRoiPct}%)</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tỷ lệ đổi Voucher (Redemption)</span><div className="kpi-icon"><Icon name="ticket" size={17} /></div></div>
          <div className="kpi-val">{s.voucherRedemptionRatePct}%</div>
          <div className="kpi-sub"><span>{s.redeemedVouchers} / {s.totalVouchers} mã đã sử dụng</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Ngân sách bảo vệ Anti-Fraud</span><div className="kpi-icon"><Icon name="shield" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 19 }}>{fmtMoney(s.blockedFraudSavings)}</div>
          <div className="kpi-sub"><span>Chặn được {s.blockedFraudCount} lượt gian lận</span></div>
        </div>
      </div>

      {tab === 'roi' ? (
        <>
          {fn && (
            <div className="card">
              <div className="card-header">
                <h2 className="card-title">Phễu Chuyển đổi Voucher, Tem Serial &amp; Flash Sale Sell-through</h2>
                <span className="badge primary">Sell-through Flash Sale: {fn.flashSaleSellThroughPct}%</span>
              </div>
              <div className="dl">
                <div className="dl-item"><span className="k">Voucher đã phát hành</span><span className="v tnum">{fn.voucherGenerated}</span></div>
                <div className="dl-item"><span className="k">Voucher khả dụng</span><span className="v tnum">{fn.voucherUnused}</span></div>
                <div className="dl-item"><span className="k">Voucher đã đổi (Redeemed)</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fn.voucherRedeemed}</span></div>
                <div className="dl-item"><span className="k">Thu hồi (Voided)</span><span className="v tnum">{fn.voucherVoided}</span></div>
                <div className="dl-item"><span className="k">Serial QR đã phát / quét</span><span className="v tnum">{fn.serialIssued} / {fn.serialScanned}</span></div>
              </div>
            </div>
          )}

          <div className="charts-grid">
            <div className="card">
              <div className="card-header">
                <h1 className="card-title">So sánh GMV vs Chi phí Khuyến mãi theo Chiến dịch</h1>
              </div>
              <svg viewBox="0 0 460 190" style={{ width: '100%', height: 190 }}>
                {(bi.campaignRoi || []).slice(0, 6).map((c, i) => {
                  const y = 10 + i * 30
                  const wGmv = Math.max(8, (c.estimatedGmv / maxGmv) * 200)
                  const wCost = Math.max(4, (c.totalPromoCost / maxGmv) * 200)
                  return (
                    <g key={c.id}>
                      <text x="4" y={y + 14} fontSize="11" fill="#334155" fontWeight="600">{c.code}</text>
                      <rect x="115" y={y + 2} width={wGmv} height="9" rx="3" fill="#b45309" />
                      <rect x="115" y={y + 13} width={wCost} height="6" rx="2" fill="#059669" />
                      <text x="325" y={y + 13} fontSize="11" fill="#0f172a" fontWeight="700" className="tnum">{c.roiMultiplier}x · {fmtMoney(c.estimatedGmv)}</text>
                    </g>
                  )
                })}
              </svg>
            </div>

            <div className="card">
              <div className="card-header"><h2 className="card-title">Hiệu quả theo Kênh bán (Channel Redemption)</h2></div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Kênh bán</th><th className="right">CD</th><th className="right">Redeem %</th><th className="right">Chi phí</th><th className="right">ROI</th></tr></thead>
                  <tbody>
                    {(bi.byChannel || []).map(ch => (
                      <tr key={ch.channel}>
                        <td><strong>{ch.channel}</strong></td>
                        <td className="right tnum">{ch.campaigns}</td>
                        <td className="right tnum">{ch.redemptionRatePct}%</td>
                        <td className="right tnum">{fmtMoney(ch.promoCost)}</td>
                        <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{ch.roiMultiplier}x</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Bảng phân tích ROI, Burn-rate &amp; Redemption chi tiết từng Chiến dịch</h2>
              <span className="muted">GMV / Tổng chi phí KM (Giải thưởng + Voucher đã đổi)</span>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã CD</th><th>Tên chiến dịch</th><th>Kênh</th><th>Trạng thái</th><th className="right">Đã chi</th><th className="right">Burn %</th><th className="right">GMV ước tính</th><th className="right">ROI</th><th className="right">Redeem Voucher %</th></tr></thead>
                <tbody>
                  {(bi.campaignRoi || []).map(c => (
                    <tr key={c.id}>
                      <td className="mono" style={{ fontWeight: 700 }}>{c.code}</td>
                      <td><div className="cell-ellipsis" style={{ fontWeight: 600 }}>{c.name}</div></td>
                      <td><span className="pill">{c.channel}</span></td>
                      <td><Badge text={c.statusText} css={c.statusCss} /></td>
                      <td className="right tnum">{fmtMoney(c.totalPromoCost)}</td>
                      <td className="right tnum" style={{ color: c.burnRatePct >= 100 ? 'var(--err)' : c.burnRatePct >= 80 ? 'var(--warn)' : 'var(--ok)', fontWeight: 700 }}>{c.burnRatePct}%</td>
                      <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(c.estimatedGmv)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{c.roiMultiplier}x</td>
                      <td className="right tnum">{c.redemptionRatePct}% ({c.vouchersRedeemed}/{c.vouchersTotal})</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      ) : (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Sổ cái Ngân sách Khuyến mãi (Budget Burn Ledger · {ledger.totalCount})</h2>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Thời điểm</th><th>Chiến dịch</th><th>Loại bút toán</th><th>Tham chiếu</th><th className="right">Số tiền</th><th className="right">Số dư còn</th><th>Diễn giải</th></tr></thead>
              <tbody>
                {(ledger.items || []).map(l => (
                  <tr key={l.id}>
                    <td className="tnum muted">{fmtDateTime(l.createdAt)}</td>
                    <td className="mono"><strong>{l.campaignCode}</strong></td>
                    <td><Badge text={l.entryType} css={l.entryType === 'FreezeAlert' ? 'danger' : l.entryType === 'Reserve' ? 'warning' : l.entryType === 'Refund' ? 'info' : 'success'} /></td>
                    <td className="mono">{l.refCode}</td>
                    <td className="right tnum">{fmtMoney(l.amount)}</td>
                    <td className="right tnum">{fmtMoney(l.balanceAfter)}</td>
                    <td>{l.note}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={ledger.page} pageSize={ledger.pageSize} totalCount={ledger.totalCount} totalPages={ledger.totalPages} onPage={p => loadLedgers(p, ledger.pageSize)} onPageSize={ps => loadLedgers(1, ps)} />
        </div>
      )}
    </>
  )
}

export function Orgs({ onSwitched }) {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [f, setF] = useState({ code: '', name: '', taxCode: '', channelScope: 'Omnichannel' })
  const [editing, setEditing] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.orgs({ q, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const orgRows = data.items || []
  useVinaPageExport({
    title: 'Quản trị Tổ chức & Multi-Tenant',
    onExportExcel: () => api.exportTableXlsx({
      title: 'Danh sách Tổ chức Multi-Tenant',
      fileName: 'orgs-minipromo.xlsx',
      columns: [
        { header: 'Mã Org', key: 'code', width: 16 },
        { header: 'Tên tổ chức', key: 'name', width: 32 },
        { header: 'MST', key: 'taxCode', width: 16 },
        { header: 'Phạm vi kênh', key: 'channelScope', width: 20 }
      ],
      rows: orgRows
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH TỔ CHỨC & MULTI-TENANT MINIPROMO',
      subtitle: `Trang ${data.page} · Tổng ${data.totalCount} tổ chức`,
      fileName: 'orgs-minipromo.pdf',
      columns: [
        { header: 'Mã Org', key: 'code', width: 16 },
        { header: 'Tên tổ chức', key: 'name', width: 30 },
        { header: 'MST', key: 'taxCode', width: 16 },
        { header: 'Phạm vi kênh', key: 'channelScope', width: 20 }
      ],
      rows: orgRows
    })
  }, [orgRows, data.page, data.totalCount])

  const switchTo = async (id) => {
    try {
      const r = await api.switchOrg(id)
      setMsg({ ok: true, text: r.data.msg })
      await load()
      onSwitched?.()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Thêm Tổ chức / Nhãn hàng (Multi-Tenant Org)</h1></div>
        <div className="form-grid" style={{ alignItems: 'flex-end' }}>
          <Field label="Mã Org"><input placeholder="VD: ORG-RETAIL-HCM" value={f.code} onChange={e => setF({ ...f, code: e.target.value })} /></Field>
          <Field label="Tên tổ chức / thương hiệu *"><input placeholder="VD: Chi nhánh Bán lẻ Miền Nam" value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
          <Field label="Mã số thuế"><input value={f.taxCode} onChange={e => setF({ ...f, taxCode: e.target.value })} /></Field>
          <Field label="Phạm vi kênh"><input value={f.channelScope} onChange={e => setF({ ...f, channelScope: e.target.value })} /></Field>
          <div><button type="button" className="btn sm" onClick={async () => {
            try {
              const r = await api.createOrg(f)
              setF({ code: '', name: '', taxCode: '', channelScope: 'Omnichannel' })
              setMsg({ ok: true, text: r.data.msg }); load(); onSwitched?.()
            } catch (e) { setMsg({ ok: false, text: e.message }) }
          }}><Icon name="plus" size={14} /> Tạo tổ chức</button></div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách Tổ chức & Chuyển đổi Tenant</h2>
          <div className="row" style={{ gap: 8 }}>
            <input style={{ width: 220 }} placeholder="Tìm tên/mã tổ chức..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
            <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /></button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã Org</th><th>Tên tổ chức</th><th>MST / Kênh</th><th>API Key (Masked)</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {(data.items || []).map(o => (
                <tr key={o.id}>
                  <td className="mono" style={{ fontWeight: 700 }}>{o.code || 'DEFAULT'}</td>
                  <td><strong>{o.name}</strong> {o.current && <Badge text="Đang hoạt động" css="success" />}</td>
                  <td className="mono muted">{o.taxCode || '—'} · {o.channelScope || 'Omnichannel'}</td>
                  <td className="mono muted">{o.apiKeyMasked}</td>
                  <td><Badge text={o.isActive ? 'Hoạt động' : 'Tạm khóa'} css={o.isActive ? 'primary' : 'secondary'} /></td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      {!o.current && <button type="button" className="btn sm" onClick={() => switchTo(o.id)}>Chuyển sang Org</button>}
                      <button type="button" className="btn ghost xs" onClick={() => setEditing(o)}><Icon name="edit" size={12} /></button>
                      <button type="button" className="btn ghost xs" onClick={async () => {
                        const r = await api.rotateOrgKey(o.id)
                        setMsg({ ok: true, text: `API Key mới: ${r.data.apiKeyMasked}` }); load()
                      }}>Xoay Key</button>
                      <button type="button" className="btn gray xs" onClick={async () => {
                        if (!confirm(`Xóa tổ chức ${o.name}?`)) return
                        try { const r = await api.deleteOrg(o.id); setMsg({ ok: true, text: r.data.msg }); load(); onSwitched?.() }
                        catch (e) { setMsg({ ok: false, text: e.message }) }
                      }}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {editing && (
        <Modal title={`Sửa tổ chức ${editing.code || ''}`} onClose={() => setEditing(null)} footer={
          <><button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button><button type="button" className="btn sm" onClick={async () => {
            try {
              const r = await api.updateOrg(editing.id, editing)
              setEditing(null); setMsg({ ok: true, text: r.data.msg }); load(); onSwitched?.()
            } catch (e) { setMsg({ ok: false, text: e.message }) }
          }}>Lưu</button></>
        }>
          <div className="form-grid">
            <Field label="Mã Org"><input value={editing.code || ''} onChange={e => setEditing({ ...editing, code: e.target.value })} /></Field>
            <Field label="Tên tổ chức *"><input value={editing.name || ''} onChange={e => setEditing({ ...editing, name: e.target.value })} /></Field>
            <Field label="Mã số thuế"><input value={editing.taxCode || ''} onChange={e => setEditing({ ...editing, taxCode: e.target.value })} /></Field>
            <Field label="Phạm vi kênh"><input value={editing.channelScope || ''} onChange={e => setEditing({ ...editing, channelScope: e.target.value })} /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}
