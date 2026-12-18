import React, { useEffect, useState } from 'react'
import { useOutletContext, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDateTime } from '../api'
import { Icon, Badge, Flash, Field, Pager, Drawer, QrImg } from '../components/Ui'
import { VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui'

export function Entries() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [win, setWin] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selected, setSelected] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.entries({ q, result: win === '' ? undefined : Number(win), page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, win])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Lịch sử Lượt chơi & Trao thưởng',
    onExportExcel: () => api.exportTableXlsx({
      title: 'Lịch sử lượt chơi khuyến mãi',
      sheetName: 'LuotChoi',
      fileName: 'luot-choi-khuyen-mai.xlsx',
      columns: [
        { header: 'Mã tem', key: 'code', width: 20 },
        { header: 'Chiến dịch', key: 'campaign', width: 28 },
        { header: 'Khách hàng', key: 'customerName', width: 22 },
        { header: 'SĐT', key: 'phone', width: 15 },
        { header: 'Giải thưởng', key: 'prizeName', width: 24 },
        { header: 'Trao thưởng', key: 'claimText', width: 16 }
      ],
      rows
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'LỊCH SỬ LƯỢT CHƠI & TRAO THƯỞNG',
      subtitle: `Trang ${data.page} · Tổng ${data.totalCount} lượt chơi`,
      fileName: 'luot-choi-khuyen-mai.pdf',
      columns: [
        { header: 'Mã tem', key: 'code', width: 16 },
        { header: 'Chiến dịch', key: 'campaign', width: 22 },
        { header: 'Khách hàng', key: 'customerName', width: 18 },
        { header: 'Giải thưởng', key: 'prizeName', width: 20 },
        { header: 'Trao thưởng', key: 'claimText', width: 14 }
      ],
      rows
    })
  }, [rows, data.page, data.totalCount])

  return (
    <>
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Lịch sử lượt chơi & Trao thưởng</h1>
        </div>

        <VinaSavedViewsBar
          appCode="minipromo"
          screenKey="entries"
          apiBaseUrl="/api/v1/saved-views"
          currentFilters={{ q, win }}
          defaultViews={[
            { id: 'winners-only', name: 'Trúng thưởng', isPinned: true, filters: { win: '1' } },
            { id: 'losers-only', name: 'Chưa trúng', isPinned: false, filters: { win: '0' } }
          ]}
          onApplyView={(f) => {
            setQ(f.q || '')
            setWin(f.win !== undefined ? String(f.win) : '')
            setPage(1)
          }}
          onResetFilters={() => {
            setQ('')
            setWin('')
            setPage(1)
          }}
        />

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 280 }}>
            <label>Tìm mã tem, SĐT, tên khách hoặc giải thưởng</label>
            <input placeholder="VD: TET-8801, 0903..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Kết quả quay</label>
            <select value={win} onChange={e => { setWin(e.target.value); setPage(1) }}>
              <option value="">— Tất cả kết quả —</option>
              <option value="1">Trúng thưởng</option>
              <option value="0">Chưa trúng</option>
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã tem</th><th>Chiến dịch</th><th>Khách hàng</th><th>Thiết bị</th><th>Kết quả</th><th>Trao thưởng</th><th>Thời điểm</th><th></th></tr></thead>
            <tbody>
              {rows.map(e => (
                <tr key={e.id} className="clickable" onClick={() => setSelected(e)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{e.code}</td>
                  <td><div className="cell-ellipsis">{e.campaign}</div></td>
                  <td>{e.customerName || '—'}{e.phone ? ` · ${e.phone}` : ''}</td>
                  <td className="mono muted">{e.deviceFingerprint || '—'}</td>
                  <td>{e.win ? <Badge text={e.prizeName} css="success" /> : <span className="muted">Trượt</span>}</td>
                  <td>{e.win ? <Badge text={e.claimText} css={e.claim === 2 ? 'success' : 'warning'} /> : <span className="muted">—</span>}</td>
                  <td className="muted tnum">{fmtDateTime(e.createdAt)}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có lượt chơi.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>
      {selected && <EntryDetailDrawer entry={selected} onClose={() => setSelected(null)} onChanged={() => load(page, pageSize)} />}
    </>
  )
}

export function EntryDetailDrawer({ entry, onClose, onChanged }) {
  const [e, setE] = useState(entry)
  const [notes, setNotes] = useState(entry.claimNotes || '')
  const [msg, setMsg] = useState(null)

  const claim = async (status) => {
    try {
      await api.setClaim(e.id, status, notes)
      setE({ ...e, claim: status, claimText: status === 2 ? 'Đã trao' : 'Chờ trao', claimNotes: notes })
      setMsg({ ok: true, text: 'Đã cập nhật trạng thái trao thưởng.' })
      onChanged?.()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <Drawer title={`Lượt chơi ${e.code}`} subtitle={e.campaign}
      badge={e.win ? <Badge text="Trúng thưởng" css="success" /> : <Badge text="Không trúng" css="secondary" />}
      onClose={onClose}
      footer={e.win && e.claim === 1 ? <button type="button" className="btn success sm" onClick={() => claim(2)}>Xác nhận đã trao thưởng</button> : null}>
      <Flash msg={msg} />
      <div className="dl">
        <div className="dl-item"><span className="k">Mã tem / QR</span><span className="v mono">{e.code}</span></div>
        <div className="dl-item"><span className="k">Chiến dịch</span><span className="v">{e.campaign}</span></div>
        <div className="dl-item"><span className="k">Khách hàng</span><span className="v">{e.customerName || 'Khách vãng lai'}</span></div>
        <div className="dl-item"><span className="k">Số điện thoại</span><span className="v mono">{e.phone || '—'}</span></div>
        <div className="dl-item"><span className="k">Thiết bị</span><span className="v mono">{e.deviceFingerprint || '—'}</span></div>
        <div className="dl-item"><span className="k">Giải thưởng</span><span className="v">{e.prizeName || 'Không trúng'}</span></div>
        <div className="dl-item"><span className="k">Trạng thái trao</span><span className="v">{e.claimText}</span></div>
        <div className="dl-item"><span className="k">Thời điểm quay</span><span className="v tnum">{fmtDateTime(e.createdAt)}</span></div>
      </div>
      {e.win && (
        <Field label="Ghi chú bàn giao / Biên bản trao thưởng">
          <input value={notes} onChange={ev => setNotes(ev.target.value)} placeholder="VD: Đã giao qua bưu điện / Nhận tại quầy..." />
        </Field>
      )}
    </Drawer>
  )
}

// Fingerprint thiết bị ổn định (hash UA + màn hình + múi giờ + ngôn ngữ + canvas), không dùng số ngẫu nhiên.
function computeDeviceFingerprint() {
  try {
    let canvasSig = ''
    try {
      const cv = document.createElement('canvas')
      const ctx = cv.getContext('2d')
      ctx.textBaseline = 'top'
      ctx.font = "14px 'Arial'"
      ctx.fillText('MiniPromo-fp-✓', 2, 2)
      canvasSig = cv.toDataURL()
    } catch { /* canvas bị chặn */ }
    const raw = [
      navigator.userAgent, navigator.language, navigator.platform || '',
      screen.width + 'x' + screen.height + 'x' + screen.colorDepth,
      new Date().getTimezoneOffset(), navigator.hardwareConcurrency || '', canvasSig
    ].join('||')
    let h1 = 0xdeadbeef, h2 = 0x41c6ce57
    for (let i = 0; i < raw.length; i++) {
      const ch = raw.charCodeAt(i)
      h1 = Math.imul(h1 ^ ch, 2654435761)
      h2 = Math.imul(h2 ^ ch, 1597334677)
    }
    h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507) ^ Math.imul(h2 ^ (h2 >>> 13), 3266489909)
    h2 = Math.imul(h2 ^ (h2 >>> 16), 2246822507) ^ Math.imul(h1 ^ (h1 >>> 13), 3266489909)
    return 'FP-' + (h2 >>> 0).toString(16).padStart(8, '0') + (h1 >>> 0).toString(16).padStart(8, '0')
  } catch {
    return ''
  }
}

export function Play() {
  const outletCtx = useOutletContext() || {}
  const isAuthenticated = Boolean(outletCtx.authenticated)
  const { code: routeCode } = useParams()
  const [searchParams] = useSearchParams()
  const initialCode = routeCode || searchParams.get('code') || 'TET2026'
  const [camps, setCamps] = useState([])
  const [campInfo, setCampInfo] = useState(null)
  const [f, setF] = useState({
    campaignCode: initialCode,
    code: '',
    name: '',
    phone: '',
    deviceFingerprint: computeDeviceFingerprint()
  })
  const [res, setRes] = useState(null)
  const [err, setErr] = useState(null)

  const up = (k, v) => setF(prev => ({ ...prev, [k]: v }))

  useEffect(() => {
    if (!isAuthenticated) return
    api.campaigns().then(r => setCamps(Array.isArray(r.data) ? r.data : (r.data.items || []))).catch(() => {})
  }, [isAuthenticated])

  useEffect(() => {
    if (routeCode) up('campaignCode', routeCode)
  }, [routeCode])

  useEffect(() => {
    if (!f.campaignCode.trim()) return
    api.campaignByCode(f.campaignCode.trim()).then(r => setCampInfo(r.data)).catch(() => setCampInfo(null))
  }, [f.campaignCode])

  const doPlay = async () => {
    try {
      const r = await api.play(f)
      setRes(r.data)
      setErr(null)
      api.campaignByCode(f.campaignCode.trim()).then(x => setCampInfo(x.data)).catch(() => {})
    } catch (e) { setErr(e.message); setRes(null) }
  }

  useVinaPageExport({
    title: `Cơ cấu Giải thưởng Cổng Quay (${campInfo?.code || f.campaignCode})`,
    onExportExcel: () => api.exportTableXlsx({
      title: `Cơ cấu Giải thưởng Chiến dịch ${campInfo?.name || f.campaignCode}`,
      sheetName: 'CoCauGiaiThuong',
      fileName: `MiniPromo-Play-${f.campaignCode}.xlsx`,
      columns: [
        { header: 'Hạng giải', key: 'tier', width: 18 },
        { header: 'Tên giải thưởng', key: 'name', width: 32 },
        { header: 'Giá trị (đ)', key: 'value', width: 18 },
        { header: 'Còn lại', key: 'remaining', width: 12 },
        { header: 'Tổng suất', key: 'quantity', width: 12 }
      ],
      rows: campInfo?.prizes?.length ? campInfo.prizes : [{ tier: 'Thông tin', name: campInfo?.name || f.campaignCode, value: res?.value || 0, remaining: 0, quantity: 0 }]
    }),
    onExportPdf: () => api.exportTablePdf({
      title: `CƠ CẤU GIẢI THƯỞNG CỔNG QUAY QR — ${campInfo?.code || f.campaignCode}`,
      subtitle: res ? `Kết quả quay gần nhất: ${res.win ? res.prize : 'Chưa trúng'} — ${res.msg}` : `Trạng thái: ${campInfo?.statusText || 'Đang tải'}`,
      fileName: `MiniPromo-Play-${f.campaignCode}.pdf`,
      columns: [
        { header: 'Hạng giải', key: 'tier', width: 18 },
        { header: 'Tên giải thưởng', key: 'name', width: 30 },
        { header: 'Giá trị', key: 'value', width: 16 },
        { header: 'Còn', key: 'remaining', width: 10 },
        { header: 'Tổng', key: 'quantity', width: 10 }
      ],
      rows: campInfo?.prizes?.length ? campInfo.prizes : [{ tier: 'Chiến dịch', name: campInfo?.name || f.campaignCode, value: res?.value || 0, remaining: 0, quantity: 0 }]
    })
  }, [campInfo, f.campaignCode, res])

  return (
    <>
      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h1 className="card-title">Cổng Quay thưởng Công khai (100% React SPA)</h1>
            {campInfo && <Badge text={campInfo.live ? 'ĐANG MỞ LIVE' : campInfo.statusText} css={campInfo.live ? 'success' : campInfo.statusCss} />}
          </div>
          <div className="form-grid">
            <Field label="Chọn hoặc nhập Mã chiến dịch *">
              {camps.length > 0 ? (
                <select value={f.campaignCode} onChange={e => up('campaignCode', e.target.value)}>
                  {camps.map(c => <option key={c.id} value={c.code}>{c.code} — {c.name} ({c.statusText})</option>)}
                  {!camps.some(c => c.code === f.campaignCode) && <option value={f.campaignCode}>{f.campaignCode}</option>}
                </select>
              ) : (
                <input placeholder="VD: TET2026" value={f.campaignCode} onChange={e => up('campaignCode', e.target.value)} />
              )}
            </Field>
            <Field label="Mã tem / QR dự thưởng (1 mã chơi 1 lần) *">
              <input placeholder="VD: TEM-2026-999" value={f.code} onChange={e => up('code', e.target.value)} />
            </Field>
            <Field label="Họ tên khách hàng"><input placeholder="VD: Nguyễn Văn An" value={f.name} onChange={e => up('name', e.target.value)} /></Field>
            <Field label="Số điện thoại (kiểm soát Anti-Fraud)"><input placeholder="VD: 0903112233" value={f.phone} onChange={e => up('phone', e.target.value)} /></Field>
            <Field label="Device Fingerprint"><input value={f.deviceFingerprint} readOnly title="Tự động nhận diện từ thiết bị" /></Field>
          </div>
          <div className="row" style={{ marginTop: 14, justifyContent: 'space-between' }}>
            <button type="button" className="btn sm" onClick={doPlay}><Icon name="spark" size={14} /> Quay số trúng thưởng</button>
            <span className="muted">Dùng Crypto RNG + Guard Anti-Fraud & BudgetCap nguyên tử</span>
          </div>
        </div>

        <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
          <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
            <div>
              <div className="muted" style={{ color: 'var(--brand)', fontWeight: 700, fontSize: 11, textTransform: 'uppercase' }}>Cơ cấu giải thưởng công khai</div>
              <h2 style={{ margin: '4px 0 8px', fontSize: 16 }}>{campInfo?.name || f.campaignCode}</h2>
              {campInfo?.prizes?.length > 0 ? (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 5 }}>
                  {campInfo.prizes.map(p => (
                    <div key={p.id} className="row" style={{ justifyContent: 'space-between', fontSize: 12.5 }}>
                      <span><strong>{p.tier}:</strong> {p.name}</span>
                      <span className="mono">{fmtMoney(p.value)} · Còn {p.remaining}/{p.quantity}</span>
                    </div>
                  ))}
                </div>
              ) : <p className="muted">Chưa tải được cơ cấu giải thưởng.</p>}
            </div>
            <QrImg text={`${window.location.origin}/play/${encodeURIComponent(f.campaignCode)}`} size={86} />
          </div>
        </div>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} />}
      {res && (
        <div className="card" style={{ borderLeft: `4px solid ${res.win ? 'var(--ok)' : 'var(--text-muted)'}` }}>
          <h2 style={{ marginTop: 0, color: res.win ? 'var(--ok)' : 'var(--text)' }}>{res.win ? `Chúc mừng trúng thưởng: ${res.prize}` : 'Chúc bạn may mắn lần sau'}</h2>
          {res.win && <p>Giá trị giải thưởng: <strong>{fmtMoney(res.value)}</strong></p>}
          <p className="muted" style={{ marginBottom: 0 }}>{res.msg}</p>
        </div>
      )}
    </>
  )
}
