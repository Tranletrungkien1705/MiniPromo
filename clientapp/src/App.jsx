import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Icon, Modal } from './components/Ui'
import {
  VinaAppSwitcherButton,
  VinaNotifBell,
  VinaRowDetailHost,
  VinaLanguageSwitcher,
  VinaCopilotDrawer,
  VinaPageExportProvider,
  useVinaPageExportContext
} from './vinacore-ui'
import { Dashboard, Campaigns } from './pages/DashboardCampaigns'
import { Entries, Play } from './pages/EntriesPlay'
import { Vouchers, CartSimulator } from './pages/VouchersSimulator'
import { AntiFraud, PromoBi, Orgs } from './pages/AntiFraudBiOrgs'
import RulesAndStackingPage from './pages/RulesAndStackingPage'
import FlashSalesBundlesPage from './pages/FlashSalesBundlesPage'
import Decree81AndClaimsPage from './pages/Decree81AndClaimsPage'
import { CampaignCreatePage, CampaignDetailPage, FlashSaleDetailPage, SerialBatchDetailPage } from './pages/PromoDetailPages'

const MODULES = [
  {
    key: 'setup', label: 'Đầu vào & Thiết lập', icon: 'flag', path: '/campaigns',
    match: (p) => p.startsWith('/masters/orgs') || p.startsWith('/campaigns') || p.startsWith('/rules') || p.startsWith('/flash-sales') || p.startsWith('/serial-batches'),
    subs: [
      { to: '/masters/orgs', label: 'Tổ chức, Kênh & Multi-Tenant', icon: 'org', group: 'Chuẩn bị chương trình' },
      { to: '/campaigns', label: 'Chiến dịch & Trần Ngân sách', icon: 'flag', group: 'Chuẩn bị chương trình' },
      { to: '/rules', label: 'Quy tắc & Ma trận Stacking', icon: 'list', group: 'Chuẩn bị chương trình' },
      { to: '/flash-sales', label: 'Flash Sale, Combo & Serial', icon: 'spark', group: 'Chuẩn bị chương trình' }
    ]
  },
  {
    key: 'issue', label: 'Duyệt NĐ81 & Phát hành', icon: 'ticket', path: '/vouchers',
    match: (p) => p.startsWith('/legal-claims') || p.startsWith('/vouchers') || p.toLowerCase().startsWith('/play'),
    subs: [
      { to: '/legal-claims', label: 'MarginGuard & Sở Công Thương NĐ81', icon: 'award', group: 'Duyệt & Phát hành' },
      { to: '/vouchers', label: 'Kho & Lô phát hành Voucher', icon: 'ticket', group: 'Duyệt & Phát hành' },
      { to: '/play', label: 'Cổng quay thưởng Tem QR', icon: 'spark', group: 'Duyệt & Phát hành' }
    ]
  },
  {
    key: 'control', label: 'Anti-Fraud & Kiểm soát', icon: 'shield', path: '/anti-fraud',
    match: (p) => p.startsWith('/anti-fraud') || p.startsWith('/entries') || p.startsWith('/simulator'),
    subs: [
      { to: '/anti-fraud', label: 'Anti-Fraud & Giữ chỗ Tồn kho', icon: 'shield', group: 'Chống gian lận & Kiểm soát' },
      { to: '/entries', label: 'Lịch sử lượt chơi & Trao thưởng', icon: 'list', group: 'Chống gian lận & Kiểm soát' },
      { to: '/simulator', label: 'Giả lập Xếp chồng NĐ81', icon: 'cart', group: 'Chống gian lận & Kiểm soát' }
    ]
  },
  {
    key: 'overview', label: 'Quản trị & Báo cáo ROI', icon: 'dash', path: '/',
    match: (p) => p === '/' || p.startsWith('/reports'),
    subs: [
      { to: '/', label: 'Bảng điều khiển tổng quan', icon: 'dash', end: true, group: 'Tổng quan & Báo cáo' },
      { to: '/reports', label: 'Phễu Voucher, Sổ cái & ROI BI', icon: 'bar', group: 'Tổng quan & Báo cáo' }
    ]
  }
]

const ALL_SUBS = MODULES.flatMap(m => m.subs)
const findSub = (p) => ALL_SUBS.find(s => p === s.to || (s.to !== '/' && p.toLowerCase().startsWith(s.to.toLowerCase())))
// Màn hình không dạng bảng/báo cáo: tuyệt đối không hiển thị nút xuất tệp
const EXPORT_BLOCKED_PREFIXES = ['/simulator', '/play']

function Layout({ orgState }) {
  const loc = useLocation()
  const nav = useNavigate()
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [ssoError, setSsoError] = useState(() => new URLSearchParams(window.location.search).get('sso_error') || '')
  const [openGroups, setOpenGroups] = useState({}) // mặc định đóng hết nhóm menu
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoAuthority: 'https://minisso-pw2f.onrender.com',
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: 'https://minisso-pw2f.onrender.com/register',
    ssoPortalUrl: 'https://minisso-pw2f.onrender.com/portal'
  })
  const [sessionModalOpen, setSessionModalOpen] = useState(false)
  const [flashMsg, setFlashMsg] = useState(null)
  const [exportBusy, setExportBusy] = useState('')
  const cmdDownOnBackdrop = useRef(false)
  const { exportConfig } = useVinaPageExportContext()

  const flash = useCallback((ok, text) => {
    setFlashMsg({ ok, text })
    setTimeout(() => {
      setFlashMsg(cur => (cur?.text === text ? null : cur))
    }, 5500)
  }, [])

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true }))
        return data
      }
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true }))
    return null
  }, [])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) {
      window.location.assign(ssoLogoutUrl)
    }
  }

  useEffect(() => {
    fetchSession()
  }, [])

  useEffect(() => {
    const params = new URLSearchParams(window.location.search)
    const ssoErr = params.get('sso_error')
    if (ssoErr) {
      setSsoError(ssoErr)
      params.delete('sso_error')
      const clean = `${window.location.pathname}${params.toString() ? `?${params}` : ''}${window.location.hash}`
      window.history.replaceState({}, '', clean)
    }
  }, [])

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch {
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch {}
      return
    }
    if (!session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch {}
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch {}
  }, [session.checked, session.authenticated, ssoError, startSsoLogin])

  useEffect(() => { setMobileNavOpen(false) }, [loc.pathname])

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => ALL_SUBS.find(s => loc.pathname === s.to || (s.to !== '/' && loc.pathname.toLowerCase().startsWith(s.to.toLowerCase()))) || activeMod.subs[0], [activeMod, loc.pathname])

  const toggleGroup = (g) => setOpenGroups((cur) => ({ ...cur, [g]: !cur[g] }))

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault(); setCmdOpen(o => !o); setCmdQ('')
      } else if (e.key === 'Escape') {
        setCmdOpen(false)
        setSessionModalOpen(false)
        setMobileNavOpen(false)
      }
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const cmdItems = useMemo(() => {
    const all = [
      { label: 'Bảng điều khiển tổng quan', cat: 'Điều hành', to: '/' },
      { label: 'Báo cáo ROI & Redemption BI', cat: 'Báo cáo BI', to: '/reports' },
      { label: 'Quản lý Chiến dịch & Phê duyệt Ngân sách', cat: 'Chiến dịch', to: '/campaigns' },
      { label: 'Tạo chiến dịch khuyến mãi mới', cat: 'Thao tác', to: '/campaigns/new' },
      { label: 'Cổng quay thưởng khách hàng', cat: 'Công khai', to: '/play' },
      { label: 'Lịch sử lượt chơi & Trao thưởng', cat: 'Vận hành', to: '/entries' },
      { label: 'Kho mã Voucher & Phát hành lô hàng loạt', cat: 'Voucher', to: '/vouchers' },
      { label: 'Giả lập Giỏ hàng & Xếp chồng Voucher', cat: 'Simulator', to: '/simulator' },
      { label: 'Quy tắc Chống gian lận (Anti-Fraud) & Nhật ký chặn', cat: 'Bảo vệ', to: '/anti-fraud' },
      { label: 'Quản trị Tổ chức & Chuyển Tenant', cat: 'Hệ thống', to: '/masters/orgs' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

  const filteredSubs = ALL_SUBS.filter(s => !subFilter || s.label.toLowerCase().includes(subFilter.toLowerCase()))
  const filterActive = subFilter.trim().length > 0
  const navGroups = filteredSubs.reduce((acc, s) => {
    const last = acc[acc.length - 1]
    if (last && last.group === s.group) last.items.push(s)
    else acc.push({ group: s.group, items: [s] })
    return acc
  }, [])
  const exportAllowed = !EXPORT_BLOCKED_PREFIXES.some(p => loc.pathname.toLowerCase().startsWith(p))
  const showExcel = exportAllowed && !!exportConfig?.onExportExcel
  const showPdf = exportAllowed && !!exportConfig?.onExportPdf

  const handleOrgSwitch = async (id) => {
    await api.switchOrg(id)
    window.location.reload()
  }

  const handleScreenExport = async (kind) => {
    if (exportBusy) return
    const handler = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf
    if (!handler) {
      flash(false, `Màn hình "${activeSub?.label || 'hiện tại'}" chưa sẵn sàng dữ liệu để xuất ${kind.toUpperCase()}.`)
      return
    }
    setExportBusy(kind)
    try {
      await handler()
      flash(true, `Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'} cho màn hình: ${exportConfig?.title || activeSub?.label}.`)
    } catch (e) {
      flash(false, e?.message || 'Xuất tệp thất bại.')
    } finally {
      setExportBusy('')
    }
  }

  const ssoAuthority = session?.ssoAuthority || 'https://minisso-pw2f.onrender.com'
  const ssoPortalUrl = session?.ssoPortalUrl || `${ssoAuthority}/portal`
  const copilotRoleLabel = (session?.authenticated && session?.roles?.length) ? session.roles.join(', ') : 'Trade Marketing · Brand Mgr · Admin'

  if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 24, textAlign: 'center', fontSize: 15, fontWeight: 600 }}>
        Đang đồng bộ phiên đăng nhập tập trung MiniSSO...
      </div>
    )
  }

  if (!session.authenticated) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 20 }}>
        <div className="card" style={{ maxWidth: 420, width: '100%', textAlign: 'center', marginBottom: 0 }}>
          <h2 className="card-title" style={{ marginBottom: 8 }}>MiniPromo</h2>
          <p className="muted" style={{ marginBottom: 14 }}>
            Đăng nhập tập trung MiniSSO chưa hoàn tất ({ssoError}). Vui lòng thử lại.
          </p>
          <div style={{ display: 'grid', gap: 10 }}>
            <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className={`vc-shell ${sidebarCollapsed ? 'sidebar-collapsed' : ''}`}>
      <VinaRowDetailHost />
      <header className="vc-topbar">
        <div className="vc-topbar-left">
          <button
            type="button"
            className="mobile-menu-btn"
            aria-label="Mở menu"
            aria-expanded={mobileNavOpen}
            onClick={() => setMobileNavOpen(o => !o)}
          >
            <Icon name="menu" size={18} />
          </button>
          <button
            type="button"
            className="vc-tb-btn vc-tb-icon vc-desktop-toggle"
            title={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            aria-label={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            aria-pressed={sidebarCollapsed}
            onClick={() => setSidebarCollapsed(c => !c)}
          >
            <Icon name={sidebarCollapsed ? 'panelLeftOpen' : 'panelLeftClose'} size={18} />
          </button>
          <VinaAppSwitcherButton />
          <div className="vc-brand" onClick={() => nav('/')}>
            <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
            <div>
              <div className="vc-brand-name">MiniPromo</div>
              <div className="vc-brand-sub">Khuyến mãi · Voucher · Anti-Fraud</div>
            </div>
          </div>
        </div>

        <div className="vc-top-context">
          <span className="vc-top-context-group">{activeMod.label}</span>
          <span style={{ color: '#94a3b8' }}>/</span>
          <strong>{activeSub?.label}</strong>
        </div>

        <div className="vc-top-right">
          <VinaNotifBell />
          <VinaLanguageSwitcher />
          {orgState.items?.length > 0 && (
            <select
              aria-label="Chuyển tổ chức"
              className="vc-org-select"
              value={orgState.currentOrgId || ''}
              onChange={e => handleOrgSwitch(e.target.value)}
            >
              {orgState.items.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
            </select>
          )}
          <button type="button" className="vc-top-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
            <Icon name="search" size={13} /> <span className="vc-kbd">Ctrl+K</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={() => setSessionModalOpen(true)}>
            {session.tenant ? `[${session.tenant}] ` : ''}{session.name || session.email || 'Tài khoản'}
          </button>
          <button type="button" className="vc-top-btn" onClick={handleLogout}>
            <Icon name="logOut" size={14} /> <span>Đăng xuất</span>
          </button>
        </div>
      </header>

      <div className="vc-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} aria-hidden="true" />}
        <aside className={`vc-sidebar ${sidebarCollapsed ? 'collapsed' : ''} ${mobileNavOpen ? 'mobile-open' : ''}`} aria-label="Điều hướng MiniPromo">
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">Danh mục &amp; Nghiệp vụ</span>
            <button type="button" className="vc-sidebar-close" aria-label="Đóng menu" onClick={() => setMobileNavOpen(false)}>
              <Icon name="close" size={15} />
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc chức năng / Master..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu chức năng">
            {navGroups.map(g => {
              const isOpen = filterActive || Boolean(openGroups[g.group])
              return (
                <div key={g.group} className="vc-nav-section">
                  <button
                    type="button"
                    className={`vc-nav-group vc-nav-group-btn${isOpen ? ' is-open' : ''}`}
                    aria-expanded={isOpen}
                    onClick={() => toggleGroup(g.group)}
                  >
                    <span className="vc-nav-group-label">{g.group}</span>
                    <span className="vc-nav-group-chev" aria-hidden="true">
                      <Icon name={isOpen ? 'chevronDown' : 'chevronRight'} size={15} />
                    </span>
                  </button>
                  {isOpen && g.items.map(s => (
                    <NavLink key={s.to} to={s.to} end={s.end} onClick={() => setMobileNavOpen(false)} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                      <Icon name={s.icon} size={15} />
                      <span>{s.label}</span>
                    </NavLink>
                  ))}
                </div>
              )
            })}
          </nav>
          <div className="vc-sidebar-foot">
            <a href={ssoPortalUrl} target="_blank" rel="noreferrer" style={{ color: 'var(--brand)', fontWeight: 600, textDecoration: 'none' }}>
              ← Cổng 39 App
            </a>
            <span className="badge primary">PRO TIER</span>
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
              {showExcel && (
                <button
                  type="button"
                  className="btn ghost sm"
                  disabled={!!exportBusy}
                  onClick={() => handleScreenExport('xlsx')}
                  title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeSub?.label || ''}`}
                >
                  <Icon name="excel" size={14} /> {exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}
                </button>
              )}
              {showPdf && (
                <button
                  type="button"
                  className="btn ghost sm"
                  disabled={!!exportBusy}
                  onClick={() => handleScreenExport('pdf')}
                  title={`In / Tải PDF · ${exportConfig?.title || activeSub?.label || ''}`}
                >
                  <Icon name="pdf" size={14} /> {exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}
                </button>
              )}
              <button type="button" className="btn ghost sm" onClick={() => nav('/simulator')}>
                <Icon name="cart" size={14} /> Giả lập Xếp chồng
              </button>
              <button type="button" className="btn sm" onClick={() => nav('/campaigns/new')}>
                <Icon name="plus" size={14} /> Tạo chiến dịch
              </button>
            </div>
          </div>
          <div className="content-body">
            {flashMsg && (
              <div className={`flash ${flashMsg.ok ? 'ok' : 'err'}`}>
                <span>{flashMsg.text}</span>
                <button type="button" className="btn xs gray" onClick={() => setFlashMsg(null)}>Đóng</button>
              </div>
            )}
            <Outlet context={{ flash }} />
          </div>
        </main>
      </div>

      {sessionModalOpen && (
        <Modal
          title="Tài khoản & Tổ chức (MiniSSO Tập trung)"
          small
          onClose={() => setSessionModalOpen(false)}
          footer={
            <>
              <button
                type="button"
                className="btn danger sm"
                onClick={() => {
                  setSessionModalOpen(false)
                  handleLogout()
                }}
              >
                Đăng xuất SSO
              </button>
              <a
                href={`${ssoAuthority}/privacy-consent`}
                target="_blank"
                rel="noreferrer"
                className="btn ghost sm"
                style={{ textDecoration: 'none' }}
              >
                Quản trị tài khoản &amp; NĐ 13
              </a>
              <button type="button" className="btn sm" onClick={() => setSessionModalOpen(false)}>Đóng</button>
            </>
          }
        >
          <div className="dl" style={{ marginBottom: 0 }}>
            <div className="dl-item"><span className="k">Tổ chức (Tenant)</span><span className="v"><b>{session?.tenant || 'VinaCore'}</b></span></div>
            <div className="dl-item"><span className="k">Người dùng</span><span className="v">{session?.name || '—'}</span></div>
            <div className="dl-item"><span className="k">Email</span><span className="v">{session?.email || '—'}</span></div>
            <div className="dl-item"><span className="k">Vai trò</span><span className="v mono">{(session?.roles || []).join(', ') || 'User'}</span></div>
          </div>
        </Modal>
      )}

      <VinaCopilotDrawer
        key={session?.email || 'guest'}
        botName="PromoCopilot"
        ssoLoginUrl="/api/auth/sso/login"
        roleLabel={copilotRoleLabel}
        providerLabel="Gemini 3.5 Flash AI"
        suggestedPrompts={[
          'Đánh giá xếp chồng giỏ hàng 2.000.000đ hạng VIP theo NĐ 81',
          'Kiểm tra tiến độ tiêu thụ ngân sách các chiến dịch hiện tại',
          'Danh sách hồ sơ Sở Công Thương NĐ 81/2018',
          'Tạo chiến dịch mới Flash Sale Cuối Tuần ngân sách 50 triệu trên TikTok Shop'
        ]}
        welcomeMessage="Xin chào! Tôi là PromoCopilot — tính xếp chồng giỏ hàng NĐ 81, theo dõi ngân sách chiến dịch, hồ sơ Sở Công Thương và tạo chiến dịch nháp (qua Thẻ Xác Nhận)."
      />

      {cmdOpen && (
        <div
          className="modal-bg"
          onMouseDown={e => { cmdDownOnBackdrop.current = e.target === e.currentTarget }}
          onClick={e => {
            if (cmdDownOnBackdrop.current && e.target === e.currentTarget) setCmdOpen(false)
            cmdDownOnBackdrop.current = false
          }}
        >
          <div className="modal cmd-modal">
            <input autoFocus className="cmd-input" placeholder="Tìm chiến dịch, voucher, anti-fraud, báo cáo..." value={cmdQ} onChange={e => setCmdQ(e.target.value)} />
            <div className="cmd-list">
              {cmdItems.map((it, i) => (
                <button key={i} type="button" className="cmd-item" onClick={() => { setCmdOpen(false); nav(it.to) }}>
                  <span>{it.label}</span>
                  <span className="pill">{it.cat}</span>
                </button>
              ))}
              {cmdItems.length === 0 && <div className="muted" style={{ padding: 14 }}>Không có kết quả phù hợp.</div>}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

export default function App() {
  const [orgState, setOrgState] = useState({ currentOrgId: '', items: [] })
  const reloadOrgs = () => api.orgs().then(r => setOrgState(r.data)).catch(() => {})
  useEffect(() => { reloadOrgs() }, [])

  return (
    <VinaPageExportProvider>
      <Routes>
        <Route path="/" element={<Layout orgState={orgState} />}>
          <Route index element={<Dashboard />} />
          <Route path="campaigns" element={<Campaigns />} />
          <Route path="campaigns/new" element={<CampaignCreatePage />} />
          <Route path="campaigns/:code" element={<CampaignDetailPage />} />
          <Route path="entries" element={<Entries />} />
          <Route path="vouchers" element={<Vouchers />} />
          <Route path="rules" element={<RulesAndStackingPage />} />
          <Route path="flash-sales" element={<FlashSalesBundlesPage />} />
          <Route path="flash-sales/:slotCode" element={<FlashSaleDetailPage />} />
          <Route path="serial-batches/:code" element={<SerialBatchDetailPage />} />
          <Route path="anti-fraud" element={<AntiFraud />} />
          <Route path="legal-claims" element={<Decree81AndClaimsPage />} />
          <Route path="simulator" element={<CartSimulator />} />
          <Route path="reports" element={<PromoBi />} />
          <Route path="masters/orgs" element={<Orgs onSwitched={reloadOrgs} />} />
          <Route path="play" element={<Play />} />
          <Route path="play/:code" element={<Play />} />
          <Route path="Play" element={<Play />} />
          <Route path="Play/:code" element={<Play />} />
        </Route>
      </Routes>
    </VinaPageExportProvider>
  )
}
