import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDate, fmtDateTime } from './api'

const Icon = ({ name, size = 16 }) => {
  const p = { width: size, height: size, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', strokeWidth: 2, strokeLinecap: 'round', strokeLinejoin: 'round', 'aria-hidden': true }
  switch (name) {
    case 'brand': return <svg {...p}><polyline points="20 12 20 22 4 22 4 12" /><rect x="2" y="7" width="20" height="5" /><line x1="12" y1="22" x2="12" y2="7" /><path d="M12 7H7.5a2.5 2.5 0 0 1 0-5C11 2 12 7 12 7z" /><path d="M12 7h4.5a2.5 2.5 0 0 0 0-5C13 2 12 7 12 7z" /></svg>
    case 'dash': return <svg {...p}><rect x="3" y="3" width="7" height="9" rx="1" /><rect x="14" y="3" width="7" height="5" rx="1" /><rect x="14" y="12" width="7" height="9" rx="1" /><rect x="3" y="16" width="7" height="5" rx="1" /></svg>
    case 'flag': return <svg {...p}><path d="M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1z" /><line x1="4" y1="22" x2="4" y2="15" /></svg>
    case 'ticket': return <svg {...p}><path d="M2 9a3 3 0 0 1 0 6v2a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-2a3 3 0 0 1 0-6V7a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2Z" /><path d="M13 5v2M13 17v2M13 11v2" /></svg>
    case 'spark': return <svg {...p}><circle cx="12" cy="12" r="10" /><circle cx="12" cy="12" r="3" /><line x1="12" y1="2" x2="12" y2="5" /><line x1="12" y1="19" x2="12" y2="22" /><line x1="2" y1="12" x2="5" y2="12" /><line x1="19" y1="12" x2="22" y2="12" /></svg>
    case 'award': return <svg {...p}><circle cx="12" cy="8" r="7" /><polyline points="8.21 13.89 7 23 12 20 17 23 15.79 13.88" /></svg>
    case 'list': return <svg {...p}><line x1="8" y1="6" x2="21" y2="6" /><line x1="8" y1="12" x2="21" y2="12" /><line x1="8" y1="18" x2="21" y2="18" /><line x1="3" y1="6" x2="3.01" y2="6" /><line x1="3" y1="12" x2="3.01" y2="12" /><line x1="3" y1="18" x2="3.01" y2="18" /></svg>
    case 'search': return <svg {...p}><circle cx="11" cy="11" r="8" /><line x1="21" y1="21" x2="16.65" y2="16.65" /></svg>
    case 'menu': return <svg {...p}><line x1="3" y1="12" x2="21" y2="12" /><line x1="3" y1="6" x2="21" y2="6" /><line x1="3" y1="18" x2="21" y2="18" /></svg>
    case 'ext': return <svg {...p}><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6" /><polyline points="15 3 21 3 21 9" /><line x1="10" y1="14" x2="21" y2="3" /></svg>
    case 'plus': return <svg {...p}><line x1="12" y1="5" x2="12" y2="19" /><line x1="5" y1="12" x2="19" y2="12" /></svg>
    case 'excel': return <svg {...p}><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z" /><polyline points="14 2 14 8 20 8" /><line x1="9" y1="13" x2="15" y2="19" /><line x1="15" y1="13" x2="9" y2="19" /></svg>
    case 'pdf': return <svg {...p}><polyline points="6 9 6 2 18 2 18 9" /><path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" /><rect x="6" y="14" width="12" height="8" /></svg>
    case 'close': return <svg {...p}><line x1="18" y1="6" x2="6" y2="18" /><line x1="6" y1="6" x2="18" y2="18" /></svg>
    default: return <svg {...p}><circle cx="12" cy="12" r="9" /></svg>
  }
}

function Badge({ text, css }) { return <span className={`badge ${css || 'secondary'}`}>{text}</span> }
function Flash({ msg }) { return msg ? <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>{msg.text}</div> : null }
function Field({ label, children }) { return <div style={{ flex: 1, minWidth: 0 }}><label>{label}</label>{children}</div> }

function Drawer({ title, subtitle, badge, onClose, children, footer }) {
  useEffect(() => {
    const h = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="drawer-bg" onClick={onClose}>
      <aside className="drawer-panel" role="dialog" aria-modal="true" onClick={e => e.stopPropagation()}>
        <div className="drawer-head">
          <div>
            <div className="row" style={{ gap: 8 }}>
              <h2 className="drawer-title">{title}</h2>
              {badge}
            </div>
            {subtitle && <div className="drawer-sub">{subtitle}</div>}
          </div>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng chi tiết"><Icon name="close" size={14} /></button>
        </div>
        <div className="drawer-body">{children}</div>
        {footer && <div className="drawer-foot">{footer}</div>}
      </aside>
    </div>
  )
}

function Modal({ title, onClose, children, footer }) {
  useEffect(() => {
    const h = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="modal-head">
          <h2>{title}</h2>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng"><Icon name="close" size={14} /></button>
        </div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}

const MODULES = [
  {
    key: 'overview', label: 'Tổng quan', icon: 'dash', path: '/',
    match: (p) => p === '/',
    subs: [{ to: '/', label: 'Bảng điều khiển', icon: 'dash', end: true }]
  },
  {
    key: 'campaigns', label: 'Chiến dịch & Giải thưởng', icon: 'flag', path: '/campaigns',
    match: (p) => p.startsWith('/campaigns') || p.startsWith('/play'),
    subs: [
      { to: '/campaigns', label: 'Danh sách chiến dịch', icon: 'flag' },
      { to: '/play', label: 'Cổng quay thưởng', icon: 'spark' }
    ]
  },
  {
    key: 'entries', label: 'Lượt chơi & Voucher', icon: 'ticket', path: '/entries',
    match: (p) => p.startsWith('/entries') || p.startsWith('/vouchers'),
    subs: [
      { to: '/entries', label: 'Lịch sử lượt chơi', icon: 'list' },
      { to: '/vouchers', label: 'Kho mã Voucher', icon: 'ticket' }
    ]
  }
]

function Layout() {
  const loc = useLocation()
  const nav = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => activeMod.subs.find(s => s.to === loc.pathname) || activeMod.subs[0], [activeMod, loc.pathname])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault(); setCmdOpen(o => !o); setCmdQ('')
      } else if (e.key === 'Escape') {
        setCmdOpen(false)
      }
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const cmdItems = useMemo(() => {
    const all = [
      { label: 'Bảng điều khiển khuyến mãi', cat: 'Tổng quan', to: '/' },
      { label: 'Quản lý Chiến dịch & Giải thưởng', cat: 'Chiến dịch', to: '/campaigns' },
      { label: 'Tạo chiến dịch khuyến mãi mới', cat: 'Thao tác', to: '/campaigns?new=1' },
      { label: 'Cổng quay thưởng khách hàng', cat: 'Chiến dịch', to: '/play' },
      { label: 'Lịch sử lượt chơi & Trao thưởng', cat: 'Lượt chơi', to: '/entries' },
      { label: 'Kho mã Voucher & Kiểm tra hợp lệ', cat: 'Voucher', to: '/vouchers' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

  const filteredSubs = activeMod.subs.filter(s => !subFilter || s.label.toLowerCase().includes(subFilter.toLowerCase()))

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <div className="vc-brand" onClick={() => nav('/')}>
          <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
          <div>
            <div className="vc-brand-name">MiniPromo</div>
            <div className="vc-brand-sub">Khuyến mãi & Quay thưởng</div>
          </div>
        </div>

        <nav className="vc-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(m => (
            <button key={m.key} type="button" className={`vc-top-tab ${activeMod.key === m.key ? 'active' : ''}`} onClick={() => nav(m.path)}>
              <Icon name={m.icon} size={15} />
              <span>{m.label}</span>
            </button>
          ))}
        </nav>

        <div className="vc-top-right">
          <button type="button" className="vc-top-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
            <Icon name="search" size={14} />
            <span>Tìm nhanh</span>
            <span className="vc-kbd">Ctrl+K</span>
          </button>
          <a className="vc-top-btn" href="https://minisso.onrender.com/portal" target="_blank" rel="noopener noreferrer">
            <span>Portal</span>
            <Icon name="ext" size={13} />
          </a>
        </div>
      </header>

      <div className="vc-body">
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">{activeMod.label}</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(c => !c)} aria-label="Thu gọn menu">
              <Icon name="menu" size={15} />
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc chức năng..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu phân hệ">
            {filteredSubs.map(s => (
              <NavLink key={s.to} to={s.to} end={s.end} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                <Icon name={s.icon} size={16} />
                <span>{s.label}</span>
              </NavLink>
            ))}
          </nav>
          <div className="vc-sidebar-foot">
            <span>VinaCore Promo</span>
            <span className="badge primary">v2.0</span>
          </div>
        </aside>

        <main className="vc-main">
          <div className="vc-subbar">
            <div className="breadcrumb">
              <span>{activeMod.label}</span>
              <span>/</span>
              <strong>{activeSub?.label}</strong>
            </div>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn ghost sm" onClick={() => api.exportPromoXlsx().catch(e => alert(e.message))}><Icon name="excel" size={14} /> Xuất Excel (.xlsx)</button>
              <button type="button" className="btn ghost sm" onClick={() => api.exportPromoPdf().catch(e => alert(e.message))}><Icon name="pdf" size={14} /> In / Tải PDF</button>
              <button type="button" className="btn ghost sm" onClick={() => nav('/play')}><Icon name="spark" size={14} /> Quay thử ngay</button>
              <button type="button" className="btn sm" onClick={() => nav('/campaigns?new=1')}><Icon name="plus" size={14} /> Tạo chiến dịch</button>
            </div>
          </div>
          <div className="content-body"><Outlet /></div>
        </main>
      </div>

      {cmdOpen && (
        <div className="modal-bg" onClick={() => setCmdOpen(false)}>
          <div className="modal cmd-modal" onClick={e => e.stopPropagation()}>
            <input autoFocus className="cmd-input" placeholder="Tìm chiến dịch, voucher, quay thưởng..." value={cmdQ} onChange={e => setCmdQ(e.target.value)} />
            <div className="cmd-list">
              {cmdItems.map((it, i) => (
                <button key={i} type="button" className="cmd-item" onClick={() => { setCmdOpen(false); nav(it.to) }}>
                  <span>{it.label}</span>
                  <span className="pill">{it.cat}</span>
                </button>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

/* ── 1. Dashboard ──────────────────────────────────────────────────────────── */
function Dashboard() {
  const [d, setD] = useState(null)
  const [camps, setCamps] = useState([])
  const [entries, setEntries] = useState([])
  const [openCampId, setOpenCampId] = useState(null)
  const [openEntry, setOpenEntry] = useState(null)

  const load = async () => {
    const [rd, rc, re] = await Promise.all([api.dashboard(), api.campaigns(), api.entries()])
    setD(rd.data); setCamps(rc.data); setEntries(re.data)
  }
  useEffect(() => { load() }, [])

  if (!d) return <div className="card muted">Đang tải tổng quan khuyến mãi…</div>

  const maxPlays = Math.max(1, ...d.top.map(t => t.plays))
  const pendingClaims = entries.filter(e => e.win && e.claim === 1).length
  const claimedCount = entries.filter(e => e.win && e.claim === 2).length
  const loseCount = entries.filter(e => !e.win).length
  const maxBreak = Math.max(1, pendingClaims, claimedCount, loseCount)

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng chiến dịch</span><div className="kpi-icon"><Icon name="flag" size={17} /></div></div>
          <div className="kpi-val">{d.campaigns}</div>
          <div className="kpi-sub"><span>Đang chạy: {d.running}</span><span className="delta-up">LIVE</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng lượt chơi</span><div className="kpi-icon"><Icon name="spark" size={17} /></div></div>
          <div className="kpi-val">{d.totalPlays}</div>
          <div className="kpi-sub"><span>Mã tem đã kích hoạt</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Lượt trúng thưởng</span><div className="kpi-icon"><Icon name="award" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--brand)' }}>{d.totalWins}</div>
          <div className="kpi-sub"><span>Tỷ lệ trúng: {d.totalPlays ? Math.round((d.totalWins / d.totalPlays) * 100) : 0}%</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Giá trị giải đã trao</span><div className="kpi-icon"><Icon name="ticket" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 20 }}>{fmtMoney(d.valueAwarded)}</div>
          <div className="kpi-sub"><span>Chờ trao: {pendingClaims} lượt</span></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h2 className="card-title">Hiệu suất Top chiến dịch</h2><span className="muted">Theo số lượt tham gia</span></div>
          <svg viewBox="0 0 460 130" style={{ width: '100%', height: 140 }} role="img" aria-label="Hiệu suất chiến dịch">
            {d.top.slice(0, 4).map((t, i) => {
              const y = 12 + i * 30
              const w = Math.max(10, (t.plays / maxPlays) * 230)
              return (
                <g key={i}>
                  <text x="4" y={y + 15} fontSize="12" fill="#475569" fontWeight="600">{t.campaign.slice(0, 18)}</text>
                  <rect x="135" y={y + 3} width="230" height="16" rx="5" fill="#fffbeb" />
                  <rect x="135" y={y + 3} width={w} height="16" rx="5" fill="#b45309" />
                  <text x="378" y={y + 15} fontSize="12" fill="#0f172a" fontWeight="700">{t.plays} lượt ({t.wins} trúng)</text>
                </g>
              )
            })}
          </svg>
        </div>

        <div className="card">
          <div className="card-header"><h2 className="card-title">Phân loại kết quả & Trao thưởng</h2></div>
          <svg viewBox="0 0 360 130" style={{ width: '100%', height: 140 }} role="img" aria-label="Phân loại kết quả">
            {[
              { lbl: 'Đã trao thưởng', v: claimedCount, c: '#059669' },
              { lbl: 'Chờ trao thưởng', v: pendingClaims, c: '#d97706' },
              { lbl: 'Chưa trúng', v: loseCount, c: '#94a3b8' }
            ].map((b, i) => (
              <g key={b.lbl}>
                <text x="4" y={16 + i * 36 + 12} fontSize="12" fill="#475569" fontWeight="600">{b.lbl}</text>
                <rect x="120" y={16 + i * 36} width="180" height="16" rx="5" fill="#f1f5f9" />
                <rect x="120" y={16 + i * 36} width={Math.max(8, (b.v / maxBreak) * 180)} height="16" rx="5" fill={b.c} />
                <text x="312" y={16 + i * 36 + 12} fontSize="12" fill="#0f172a" fontWeight="700">{b.v}</text>
              </g>
            ))}
          </svg>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách chiến dịch nổi bật</h2>
          <span className="muted">Nhấp vào chiến dịch để cấu hình giải thưởng, ngân sách & phát hành Voucher</span>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã</th><th>Tên chiến dịch</th><th>Thời gian</th><th className="right">Cơ cấu giải</th><th>Trạng thái</th><th></th></tr></thead>
            <tbody>
              {camps.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setOpenCampId(c.id)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{c.code}</td>
                  <td><strong>{c.name}</strong></td>
                  <td className="tnum muted">{fmtDate(c.fromDate)} → {fmtDate(c.toDate)}</td>
                  <td className="right tnum">{c.prizes} hạng</td>
                  <td><Badge text={c.statusText} css={c.statusCss} />{c.live && <span className="badge success" style={{ marginLeft: 6 }}>LIVE</span>}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Lượt chơi gần đây</h2>
          <span className="muted">Nhấp vào dòng để xem chi tiết & xác nhận trao thưởng</span>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã dự thưởng</th><th>Chiến dịch</th><th>Khách hàng</th><th>Kết quả</th><th>Trao thưởng</th><th></th></tr></thead>
            <tbody>
              {entries.slice(0, 6).map(e => (
                <tr key={e.id} className="clickable" onClick={() => setOpenEntry(e)}>
                  <td className="mono">{e.code}</td>
                  <td>{e.campaign}</td>
                  <td>{e.customerName || 'Khách vãng lai'}{e.phone ? ` · ${e.phone}` : ''}</td>
                  <td>{e.win ? <Badge text={e.prizeName} css="success" /> : <span className="muted">Không trúng</span>}</td>
                  <td>{e.win ? <Badge text={e.claimText} css={e.claim === 2 ? 'success' : 'warning'} /> : <span className="muted">—</span>}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {openCampId && <CampaignDetailDrawer id={openCampId} onClose={() => setOpenCampId(null)} onChanged={load} />}
      {openEntry && <EntryDetailDrawer entry={openEntry} onClose={() => setOpenEntry(null)} onChanged={load} />}
    </>
  )
}

/* ── 2. Campaigns & Detail Drawer ──────────────────────────────────────────── */
function Campaigns() {
  const [searchParams, setSearchParams] = useSearchParams()
  const [rows, setRows] = useState([])
  const [open, setOpen] = useState(null)
  const [show, setShow] = useState(false)

  const load = () => api.campaigns().then(r => setRows(r.data))
  useEffect(() => { load() }, [])
  useEffect(() => {
    if (searchParams.get('new') === '1') {
      setShow(true)
      setSearchParams({}, { replace: true })
    }
  }, [searchParams, setSearchParams])

  return (
    <>
      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Danh sách chiến dịch khuyến mãi</h1>
          </div>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportPromoXlsx().catch(e => alert(e.message))}><Icon name="excel" size={14} /> Xuất Excel (.xlsx)</button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportPromoPdf().catch(e => alert(e.message))}><Icon name="pdf" size={14} /> In / Tải PDF</button>
            <button type="button" className="btn sm" onClick={() => setShow(true)}><Icon name="plus" size={14} /> Tạo chiến dịch</button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã</th><th>Tên chiến dịch</th><th>Thời gian áp dụng</th><th className="right">Giải</th><th>Trạng thái</th><th></th></tr></thead>
            <tbody>
              {rows.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setOpen(c.id)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{c.code}</td>
                  <td><strong>{c.name}</strong></td>
                  <td className="tnum muted">{fmtDate(c.fromDate)} → {fmtDate(c.toDate)}</td>
                  <td className="right tnum">{c.prizes}</td>
                  <td><Badge text={c.statusText} css={c.statusCss} />{c.live && <span className="badge success" style={{ marginLeft: 6 }}>LIVE</span>}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={6} className="muted" style={{ padding: 20 }}>Chưa có chiến dịch.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      {open && <CampaignDetailDrawer id={open} onClose={() => setOpen(null)} onChanged={load} />}
      {show && <CampaignFormModal onClose={() => setShow(false)} onSaved={() => { setShow(false); load() }} />}
    </>
  )
}

function CampaignDetailDrawer({ id, onClose, onChanged }) {
  const nav = useNavigate()
  const [c, setC] = useState(null)
  const [msg, setMsg] = useState(null)
  const [pf, setPf] = useState({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
  const [vf, setVf] = useState({ count: 5, prefix: '', discountValue: 100000 })

  const load = () => api.campaign(id).then(r => setC(r.data))
  useEffect(() => { load() }, [id])

  const flash = (ok, text) => { setMsg({ ok, text }); setTimeout(() => setMsg(null), 3500) }
  const act = async (fn, okMsg) => {
    try { const r = await fn(); flash(true, okMsg || r.data?.msg || 'Thành công'); await load(); onChanged() }
    catch (e) { flash(false, e.message) }
  }

  const addPrize = async () => {
    try {
      await api.addPrize(id, { ...pf, value: Number(pf.value), quantity: Number(pf.quantity), weight: Number(pf.weight) })
      setPf({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
      flash(true, 'Đã thêm hạng giải.')
      await load(); onChanged()
    } catch (e) { flash(false, e.message) }
  }

  const genVouchers = async () => {
    try {
      const r = await api.generateVouchers(id, { count: Number(vf.count), prefix: vf.prefix || c.code, discountValue: Number(vf.discountValue) })
      flash(true, r.data.msg)
    } catch (e) { flash(false, e.message) }
  }

  if (!c) return <Drawer title="Đang tải chiến dịch…" onClose={onClose}><p className="muted">Đang tải…</p></Drawer>

  const steps = [{ i: 0, l: 'Nháp' }, { i: 1, l: 'Đang chạy' }, { i: 2, l: 'Kết thúc' }]

  return (
    <Drawer title={`${c.name}`} subtitle={`Mã chiến dịch: ${c.code}`} badge={<>{<Badge text={c.statusText} css={c.status === 1 ? 'success' : 'secondary'} />}{c.live && <Badge text="LIVE" css="success" />}</>} onClose={onClose}
      footer={
        <>
          <div className="row" style={{ gap: 6 }}>
            {c.status === 0 && <button type="button" className="btn sm" onClick={() => act(() => api.setStatus(id, 1), 'Đã kích hoạt chiến dịch.')} disabled={c.prizes.length === 0}>Kích hoạt chạy</button>}
            {c.status === 1 && <button type="button" className="btn gray sm" onClick={() => act(() => api.setStatus(id, 2), 'Đã kết thúc chiến dịch.')}>Kết thúc chiến dịch</button>}
          </div>
          <div className="row" style={{ gap: 6 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportCampaignReportPdf(id).catch(e => flash(false, e.message))}><Icon name="pdf" size={14} /> In / Tải PDF Quyết toán</button>
            <button type="button" className="btn ghost sm" onClick={() => { onClose(); nav(`/play?code=${encodeURIComponent(c.code)}`) }}>Quay thử ngay</button>
          </div>
        </>
      }>
      <Flash msg={msg} />

      <div className="stepper">
        {steps.map((s, idx) => (
          <div key={s.i} className={`step-node ${c.status > s.i ? 'done' : c.status === s.i ? 'active' : ''}`}>
            <div className="step-dot">{c.status > s.i ? '✓' : idx + 1}</div>
            <span className="step-label">{s.l}</span>
            {idx < steps.length - 1 && <div className="step-line" />}
          </div>
        ))}
      </div>

      <div className="dl">
        <div className="dl-item"><span className="k">Lượt chơi</span><span className="v tnum">{c.plays} lượt</span></div>
        <div className="dl-item"><span className="k">Lượt trúng</span><span className="v tnum">{c.wins} trúng</span></div>
        <div className="dl-item"><span className="k">Đã trao giải</span><span className="v tnum">{fmtMoney(c.valueAwarded)}</span></div>
        <div className="dl-item"><span className="k">Trần ngân sách</span><span className="v tnum">{c.budgetCap > 0 ? fmtMoney(c.budgetCap) : 'Không giới hạn'}</span></div>
      </div>

      <div className="section-h">Cơ cấu giải thưởng ({c.prizes.length})</div>
      <div className="table-wrap" style={{ marginBottom: 14 }}>
        <table>
          <thead><tr><th>Hạng</th><th>Giải thưởng</th><th className="right">Giá trị</th><th className="right">Còn / Tổng</th><th className="right">Trọng số</th></tr></thead>
          <tbody>
            {c.prizes.map(p => (
              <tr key={p.id}>
                <td>{p.tier}</td>
                <td><strong>{p.name}</strong></td>
                <td className="right tnum">{fmtMoney(p.value)}</td>
                <td className="right tnum">{p.remaining}/{p.quantity}</td>
                <td className="right tnum">{p.weight}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {c.status === 0 && (
        <div className="card" style={{ background: 'var(--surface-subtle)' }}>
          <div className="section-h" style={{ marginTop: 0 }}>Thêm hạng giải thưởng</div>
          <div className="form-grid">
            <Field label="Hạng giải"><input placeholder="VD: Giải Ba" value={pf.tier} onChange={e => setPf({ ...pf, tier: e.target.value })} /></Field>
            <Field label="Tên giải *"><input placeholder="VD: Voucher 500K" value={pf.name} onChange={e => setPf({ ...pf, name: e.target.value })} /></Field>
            <Field label="Giá trị (đ)"><input type="number" value={pf.value} onChange={e => setPf({ ...pf, value: e.target.value })} /></Field>
            <Field label="Số suất"><input type="number" min="1" value={pf.quantity} onChange={e => setPf({ ...pf, quantity: e.target.value })} /></Field>
            <Field label="Trọng số"><input type="number" min="1" value={pf.weight} onChange={e => setPf({ ...pf, weight: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}><button type="button" className="btn sm" onClick={addPrize} disabled={!pf.name.trim()}>+ Thêm giải</button></div>
        </div>
      )}

      <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)', marginBottom: 0 }}>
        <div className="section-h" style={{ marginTop: 0 }}>Phát hành lô mã Voucher cho chiến dịch</div>
        <div className="form-grid">
          <Field label="Số lượng mã"><input type="number" min="1" max="500" value={vf.count} onChange={e => setVf({ ...vf, count: e.target.value })} /></Field>
          <Field label="Tiền tố mã"><input placeholder={c.code} value={vf.prefix} onChange={e => setVf({ ...vf, prefix: e.target.value })} /></Field>
          <Field label="Mệnh giá (đ)"><input type="number" min="1000" value={vf.discountValue} onChange={e => setVf({ ...vf, discountValue: e.target.value })} /></Field>
        </div>
        <div style={{ marginTop: 10 }}><button type="button" className="btn sm" onClick={genVouchers}><Icon name="ticket" size={14} /> Phát hành Voucher</button></div>
      </div>
    </Drawer>
  )
}

function CampaignFormModal({ onClose, onSaved }) {
  const [f, setF] = useState({ name: '', code: '', description: '', loseWeight: 100, budgetCap: 50000000 })
  const [err, setErr] = useState('')
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    try {
      if (!f.name.trim()) { setErr('Cần tên chiến dịch.'); return }
      await api.createCampaign({ ...f, loseWeight: Number(f.loseWeight), budgetCap: Number(f.budgetCap) })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Tạo chiến dịch khuyến mãi mới" onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Tạo chiến dịch</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Tên chiến dịch *"><input placeholder="VD: Tri ân khách hàng Q3" value={f.name} onChange={e => up('name', e.target.value)} /></Field>
        <Field label="Mã công khai"><input placeholder="Tự sinh nếu để trống" value={f.code} onChange={e => up('code', e.target.value)} /></Field>
        <Field label="Trọng số 'không trúng'"><input type="number" value={f.loseWeight} onChange={e => up('loseWeight', e.target.value)} /></Field>
        <Field label="Trần ngân sách (0 = không giới hạn)"><input type="number" value={f.budgetCap} onChange={e => up('budgetCap', e.target.value)} /></Field>
      </div>
      <div style={{ marginTop: 10 }}>
        <Field label="Mô tả"><input value={f.description} onChange={e => up('description', e.target.value)} /></Field>
      </div>
    </Modal>
  )
}

/* ── 3. Entries & Entry Detail Drawer ──────────────────────────────────────── */
function Entries() {
  const [rows, setRows] = useState([])
  const [win, setWin] = useState('')
  const [selected, setSelected] = useState(null)

  const load = () => api.entries(null, win === '' ? null : Number(win)).then(r => setRows(r.data))
  useEffect(() => { load() }, [win])

  return (
    <>
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Lịch sử lượt chơi & Trao thưởng</h1>
          <div className="row" style={{ gap: 8 }}>
            <select style={{ maxWidth: 180 }} value={win} onChange={e => setWin(e.target.value)}>
              <option value="">— Tất cả kết quả —</option>
              <option value="1">Trúng thưởng</option>
              <option value="0">Chưa trúng</option>
            </select>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableXlsx({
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
            }).catch(e => alert(e.message))}><Icon name="excel" size={14} /> Xuất Excel (.xlsx)</button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'LỊCH SỬ LƯỢT CHƠI & TRAO THƯỞNG',
              subtitle: `Tổng ${rows.length} lượt chơi`,
              fileName: 'luot-choi-khuyen-mai.pdf',
              columns: [
                { header: 'Mã tem', key: 'code', width: 16 },
                { header: 'Chiến dịch', key: 'campaign', width: 22 },
                { header: 'Khách hàng', key: 'customerName', width: 18 },
                { header: 'Giải thưởng', key: 'prizeName', width: 20 },
                { header: 'Trao thưởng', key: 'claimText', width: 14 }
              ],
              rows
            }).catch(e => alert(e.message))}><Icon name="pdf" size={14} /> In / Tải PDF</button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã tem</th><th>Chiến dịch</th><th>Khách hàng</th><th>Kết quả</th><th>Trao thưởng</th><th>Thời điểm</th><th></th></tr></thead>
            <tbody>
              {rows.map(e => (
                <tr key={e.id} className="clickable" onClick={() => setSelected(e)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{e.code}</td>
                  <td>{e.campaign}</td>
                  <td>{e.customerName || '—'}{e.phone ? ` · ${e.phone}` : ''}</td>
                  <td>{e.win ? <Badge text={e.prizeName} css="success" /> : <span className="muted">Trượt</span>}</td>
                  <td>{e.win ? <Badge text={e.claimText} css={e.claim === 2 ? 'success' : 'warning'} /> : <span className="muted">—</span>}</td>
                  <td className="muted tnum">{fmtDateTime(e.createdAt)}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={7} className="muted" style={{ padding: 20 }}>Chưa có lượt chơi.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {selected && <EntryDetailDrawer entry={selected} onClose={() => setSelected(null)} onChanged={load} />}
    </>
  )
}

function EntryDetailDrawer({ entry, onClose, onChanged }) {
  const [e, setE] = useState(entry)
  const [msg, setMsg] = useState(null)

  const claim = async (status) => {
    try {
      await api.setClaim(e.id, status)
      setE({ ...e, claim: status, claimText: status === 2 ? 'Đã trao' : 'Chờ trao' })
      setMsg({ ok: true, text: 'Đã cập nhật trạng thái trao thưởng.' })
      onChanged()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <Drawer title={`Lượt chơi ${e.code}`} subtitle={e.campaign} badge={e.win ? <Badge text="Trúng thưởng" css="success" /> : <Badge text="Không trúng" css="secondary" />} onClose={onClose}
      footer={e.win && e.claim === 1 ? <button type="button" className="btn success sm" onClick={() => claim(2)}>Xác nhận đã trao thưởng</button> : null}>
      <Flash msg={msg} />
      <div className="dl">
        <div className="dl-item"><span className="k">Mã tem / QR</span><span className="v mono">{e.code}</span></div>
        <div className="dl-item"><span className="k">Chiến dịch</span><span className="v">{e.campaign}</span></div>
        <div className="dl-item"><span className="k">Khách hàng</span><span className="v">{e.customerName || 'Khách vãng lai'}</span></div>
        <div className="dl-item"><span className="k">Số điện thoại</span><span className="v mono">{e.phone || '—'}</span></div>
        <div className="dl-item"><span className="k">Giải thưởng</span><span className="v">{e.prizeName || 'Không trúng'}</span></div>
        <div className="dl-item"><span className="k">Trạng thái trao</span><span className="v">{e.claimText}</span></div>
      </div>
    </Drawer>
  )
}

/* ── 4. Vouchers Pool & Redemption ─────────────────────────────────────────── */
function Vouchers() {
  const [rows, setRows] = useState([])
  const [status, setStatus] = useState('')
  const [selected, setSelected] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.vouchers(null, status === '' ? null : Number(status)).then(r => setRows(r.data))
  useEffect(() => { load() }, [status])

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Kho mã Voucher & Đổi thưởng</h1>
          <div className="row" style={{ gap: 8 }}>
            <select style={{ maxWidth: 180 }} value={status} onChange={e => setStatus(e.target.value)}>
              <option value="">— Tất cả trạng thái —</option>
              <option value="0">Chưa sử dụng</option>
              <option value="1">Đã sử dụng</option>
            </select>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableXlsx({
              title: 'Kho mã Voucher',
              sheetName: 'KhoVoucher',
              fileName: 'kho-voucher.xlsx',
              columns: [
                { header: 'Mã Voucher', key: 'code', width: 20 },
                { header: 'Chiến dịch', key: 'campaign', width: 28 },
                { header: 'Mệnh giá', key: 'discountValue', width: 16 },
                { header: 'Trạng thái', key: 'statusText', width: 16 },
                { header: 'Người sử dụng', key: 'redeemedBy', width: 22 }
              ],
              rows
            }).catch(e => alert(e.message))}><Icon name="excel" size={14} /> Xuất Excel (.xlsx)</button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'KHO MÃ VOUCHER & ĐỔI THƯỞNG',
              subtitle: `Tổng ${rows.length} mã voucher`,
              fileName: 'kho-voucher.pdf',
              columns: [
                { header: 'Mã Voucher', key: 'code', width: 18 },
                { header: 'Chiến dịch', key: 'campaign', width: 24 },
                { header: 'Mệnh giá', key: 'discountValue', width: 14, align: 'right' },
                { header: 'Trạng thái', key: 'statusText', width: 14 },
                { header: 'Người sử dụng', key: 'redeemedBy', width: 18 }
              ],
              rows
            }).catch(e => alert(e.message))}><Icon name="pdf" size={14} /> In / Tải PDF</button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã Voucher</th><th>Chiến dịch</th><th className="right">Mệnh giá</th><th>Hạn dùng</th><th>Trạng thái</th><th>Người sử dụng</th><th></th></tr></thead>
            <tbody>
              {rows.map(v => (
                <tr key={v.id} className="clickable" onClick={() => setSelected(v)}>
                  <td className="mono" style={{ fontWeight: 700 }}>{v.code}</td>
                  <td>{v.campaign} <span className="pill mono">{v.campaignCode}</span></td>
                  <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(v.discountValue)}</td>
                  <td className="tnum muted">{fmtDate(v.expiresAt)}</td>
                  <td><Badge text={v.statusText} css={v.statusCss} /></td>
                  <td className="muted">{v.redeemedBy || '—'}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={7} className="muted" style={{ padding: 20 }}>Chưa có mã voucher nào. Hãy mở chi tiết chiến dịch để phát hành lô voucher.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      {selected && <VoucherDetailDrawer v={selected} onClose={() => setSelected(null)} onRedeemed={(m) => { setMsg({ ok: true, text: m }); setSelected(null); load() }} />}
    </>
  )
}

function VoucherDetailDrawer({ v, onClose, onRedeemed }) {
  const [name, setName] = useState('Nguyễn Văn Khách')
  const [phone, setPhone] = useState('0909888777')
  const [err, setErr] = useState('')

  const redeem = async () => {
    try {
      const r = await api.redeemVoucher({ campaignCode: v.campaignCode, code: v.code, name, phone })
      onRedeemed(r.data.msg)
    } catch (e) { setErr(e.message) }
  }

  return (
    <Drawer title={`Voucher ${v.code}`} subtitle={v.campaign} badge={<Badge text={v.statusText} css={v.statusCss} />} onClose={onClose}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="dl">
        <div className="dl-item"><span className="k">Mã Voucher</span><span className="v mono">{v.code}</span></div>
        <div className="dl-item"><span className="k">Chiến dịch</span><span className="v">{v.campaign} ({v.campaignCode})</span></div>
        <div className="dl-item"><span className="k">Mệnh giá</span><span className="v tnum">{fmtMoney(v.discountValue)}</span></div>
        <div className="dl-item"><span className="k">Hạn sử dụng</span><span className="v tnum">{fmtDate(v.expiresAt)}</span></div>
      </div>
      {v.status === 0 ? (
        <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
          <div className="section-h" style={{ marginTop: 0 }}>Kiểm tra hợp lệ & Áp dụng Voucher</div>
          <div className="form-grid">
            <Field label="Tên khách hàng"><input value={name} onChange={e => setName(e.target.value)} /></Field>
            <Field label="Số điện thoại"><input value={phone} onChange={e => setPhone(e.target.value)} /></Field>
          </div>
          <div style={{ marginTop: 12 }}><button type="button" className="btn sm" onClick={redeem}>Xác nhận áp dụng Voucher</button></div>
        </div>
      ) : (
        <div className="dl">
          <div className="dl-item"><span className="k">Người sử dụng</span><span className="v">{v.redeemedBy || '—'}</span></div>
          <div className="dl-item"><span className="k">Thời điểm đổi</span><span className="v tnum">{fmtDateTime(v.redeemedAt)}</span></div>
        </div>
      )}
    </Drawer>
  )
}

/* ── 5. Play Simulator ─────────────────────────────────────────────────────── */
function Play() {
  const [searchParams] = useSearchParams()
  const [f, setF] = useState({ campaignCode: searchParams.get('code') || 'TET2026', code: '', name: '', phone: '' })
  const [res, setRes] = useState(null)
  const [err, setErr] = useState(null)
  const up = (k, v) => setF({ ...f, [k]: v })

  const doPlay = async () => {
    try { const r = await api.play(f); setRes(r.data); setErr(null) }
    catch (e) { setErr(e.message); setRes(null) }
  }

  return (
    <>
      <div className="card">
        <div className="card-header"><h1 className="card-title">Cổng quay thưởng khách hàng</h1></div>
        <div className="form-grid">
          <Field label="Mã chiến dịch *"><input value={f.campaignCode} onChange={e => up('campaignCode', e.target.value)} /></Field>
          <Field label="Mã tem / QR (mỗi mã chơi 1 lần) *"><input placeholder="VD: TEM-2026-999" value={f.code} onChange={e => up('code', e.target.value)} /></Field>
          <Field label="Tên khách hàng"><input value={f.name} onChange={e => up('name', e.target.value)} /></Field>
          <Field label="Số điện thoại"><input value={f.phone} onChange={e => up('phone', e.target.value)} /></Field>
        </div>
        <div style={{ marginTop: 14 }}><button type="button" className="btn sm" onClick={doPlay}><Icon name="spark" size={14} /> Quay số trúng thưởng</button></div>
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

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<Layout />}>
        <Route index element={<Dashboard />} />
        <Route path="campaigns" element={<Campaigns />} />
        <Route path="entries" element={<Entries />} />
        <Route path="vouchers" element={<Vouchers />} />
        <Route path="play" element={<Play />} />
      </Route>
    </Routes>
  )
}
