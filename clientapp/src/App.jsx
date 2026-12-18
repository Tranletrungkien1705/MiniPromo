import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Routes, Route, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Icon, Modal } from './components/Ui'
import {
  VinaNotifBell,
  VinaRowDetailHost,
  VinaLanguageSwitcher,
  VinaCopilotDrawer,
  VinaPageExportProvider,
  VinaSkyTopbar,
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
import FraudAlertDetailPage from './pages/FraudAlertDetailPage'
import StackingRuleDetailPage from './pages/StackingRuleDetailPage'
import AntiFraudNd81Page from './pages/AntiFraudNd81Page'
import RoutingFormsPage from './pages/RoutingFormsPage'

const MODULES = [
  {
    key: 'setup', label: 'Đầu vào & Thiết lập', icon: 'flag', path: '/campaigns',
    match: (p) => p.startsWith('/masters/orgs') || p.startsWith('/campaigns') || p.startsWith('/rules') || p.startsWith('/stacking-rules') || p.startsWith('/flash-sales') || p.startsWith('/serial-batches') || p.startsWith('/routing-forms'),
    subs: [
      { to: '/masters/orgs', label: 'Tổ chức, Kênh & Multi-Tenant', icon: 'org', group: 'Chuẩn bị chương trình' },
      { to: '/campaigns', label: 'Chiến dịch & Trần Ngân sách', icon: 'flag', group: 'Chuẩn bị chương trình' },
      { to: '/rules', label: 'Quy tắc & Ma trận Stacking', icon: 'list', group: 'Chuẩn bị chương trình' },
      { to: '/flash-sales', label: 'Flash Sale, Combo & Serial', icon: 'spark', group: 'Chuẩn bị chương trình' },
      { to: '/routing-forms', label: 'Định tuyến, Round-Robin & No-Show', icon: 'list', group: 'Chuẩn bị chương trình' }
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
    match: (p) => p.startsWith('/anti-fraud') || p.startsWith('/antifraud-nd81') || p.startsWith('/fraud-alerts') || p.startsWith('/entries') || p.startsWith('/simulator'),
    subs: [
      { to: '/anti-fraud', label: 'Anti-Fraud & Giữ chỗ Tồn kho', icon: 'shield', group: 'Chống gian lận & Kiểm soát' },
      { to: '/antifraud-nd81', label: 'Chống Gian lận & NĐ 81/128', icon: 'shield', group: 'Chống gian lận & Kiểm soát' },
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

function Layout({ orgState, reloadOrgs }) {
  const loc = useLocation()
  const nav = useNavigate()
  const isPublicPlay = useMemo(() => {
    const p = loc.pathname.toLowerCase()
    return p === '/play' || p.startsWith('/play/')
  }, [loc.pathname])
  const [ssoError, setSsoError] = useState(() => new URLSearchParams(window.location.search).get('sso_error') || '')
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
    } catch (err) {
      console.warn('[MiniPromo] Không thể kiểm tra phiên đăng nhập:', err?.message || err)
      flash(false, 'Không thể kết nối máy chủ xác thực.')
    }
    setSession(prev => ({ ...prev, authenticated: false, checked: true }))
    return null
  }, [flash])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch (err) {
      console.warn('[MiniPromo] Lỗi gọi API đăng xuất:', err?.message || err)
      flash(false, 'Không thể gọi API đăng xuất máy chủ, đã xóa phiên cục bộ.')
    }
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
      try { sessionStorage.removeItem('vc_sso_retried') } catch (err) { console.debug('[MiniPromo] sessionStorage unavailable:', err?.message || err) }
      reloadOrgs?.()
      return
    }
    if (isPublicPlay) return
    if (!session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch (err) { console.debug('[MiniPromo] sessionStorage unavailable:', err?.message || err) }
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch (err) {
      console.warn('[MiniPromo] SSO retry check failed:', err?.message || err)
    }
  }, [session.checked, session.authenticated, ssoError, startSsoLogin, isPublicPlay])

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => {
    const p = loc.pathname.toLowerCase()
    if (p.startsWith('/stacking-rules')) return ALL_SUBS.find(s => s.to === '/rules') || activeMod.subs[0]
    if (p.startsWith('/fraud-alerts')) return ALL_SUBS.find(s => s.to === '/anti-fraud') || activeMod.subs[0]
    if (p.startsWith('/serial-batches')) return ALL_SUBS.find(s => s.to === '/flash-sales') || activeMod.subs[0]
    return ALL_SUBS.find(s => loc.pathname === s.to || (s.to !== '/' && p.startsWith(s.to.toLowerCase()))) || activeMod.subs[0]
  }, [activeMod, loc.pathname])

  const skyGroups = useMemo(() => [
    {
      id: 'overview',
      label: 'Tổng quan & ROI',
      items: MODULES[3].subs.map(s => ({ id: s.to, label: s.label, to: s.to, end: s.end }))
    },
    {
      id: 'setup',
      label: 'Chuẩn bị CT',
      items: MODULES[0].subs.map(s => ({ id: s.to, label: s.label, to: s.to }))
    },
    {
      id: 'issue',
      label: 'Duyệt & Phát hành',
      items: MODULES[1].subs.map(s => ({ id: s.to, label: s.label, to: s.to }))
    },
    {
      id: 'control',
      label: 'Chống gian lận',
      items: MODULES[2].subs.map(s => ({ id: s.to, label: s.label, to: s.to }))
    }
  ], [])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault(); setCmdOpen(o => !o); setCmdQ('')
      } else if (e.key === 'Escape') {
        setCmdOpen(false)
        setSessionModalOpen(false)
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
      { label: 'Chống Gian lận Voucher & Hồ sơ Sở CT NĐ 81/128', cat: 'Bảo vệ & Pháp lý', to: '/antifraud-nd81' },
      { label: 'Form Định tuyến, Weighted Round-Robin & Khôi phục No-Show', cat: 'Phân bổ Sales', to: '/routing-forms' },
      { label: 'Quản trị Tổ chức & Chuyển Tenant', cat: 'Hệ thống', to: '/masters/orgs' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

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
  const copilotRoleLabel = (session?.authenticated && session?.roles?.length) ? session.roles.join(', ') : 'Trade Marketing · Brand Mgr · Admin'

  if (isPublicPlay && !session.authenticated) {
    return (
      <div className="vsky-shell">
        <main className="vsky-main" style={{ paddingTop: 16 }}>
          <div className="vc-subbar">
            <div className="breadcrumb">
              <strong>MiniPromo</strong>
              <span>/</span>
              <span>Cổng Quay thưởng Tem QR Công khai</span>
            </div>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn ghost sm" onClick={startSsoLogin}>
                Đăng nhập quản trị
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
            <Outlet context={{ flash, authenticated: false }} />
          </div>
        </main>
      </div>
    )
  }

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
    <div className="vsky-shell">
      <VinaRowDetailHost />
      <VinaSkyTopbar
        brandName="MiniPromo"
        brandMark="MP"
        brandIcon={<Icon name="brand" size={16} />}
        onBrandClick={() => nav('/')}
        groups={skyGroups}
        activePath={loc.pathname}
        onNavigate={(item) => { if (item.to) nav(item.to) }}
        showAppSwitcher={true}
        rightSlot={
          <>
            <VinaNotifBell />
            <VinaLanguageSwitcher />
            {orgState.items?.length > 0 && (
              <select
                aria-label="Chuyển tổ chức"
                className="vc-org-select"
                value={orgState.currentOrgId || orgState.items[0]?.id || ''}
                onChange={e => handleOrgSwitch(e.target.value)}
              >
                {orgState.items.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
                {orgState.currentOrgId && !orgState.items.some(o => String(o.id) === String(orgState.currentOrgId)) && (
                  <option value={orgState.currentOrgId}>Tổ chức hiện tại</option>
                )}
              </select>
            )}
            <button type="button" className="vc-top-btn promo-cmd-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
              <Icon name="search" size={13} /> <span className="vc-kbd">Ctrl+K</span>
            </button>
            <button type="button" className="vc-top-btn promo-user-btn" onClick={() => setSessionModalOpen(true)}>
              {session.tenant ? `[${session.tenant}] ` : ''}{session.name || session.email || 'Tài khoản'}
            </button>
            <button type="button" className="vc-top-btn" onClick={handleLogout}>
              <Icon name="logOut" size={14} /> <span className="promo-logout-lbl">Đăng xuất</span>
            </button>
          </>
        }
      />

      <main className="vsky-main">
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
          <Outlet context={{ flash, authenticated: true }} />
        </div>
      </main>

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

  return (
    <VinaPageExportProvider>
      <Routes>
        <Route path="/" element={<Layout orgState={orgState} reloadOrgs={reloadOrgs} />}>
          <Route index element={<Dashboard />} />
          <Route path="campaigns" element={<Campaigns />} />
          <Route path="campaigns/new" element={<CampaignCreatePage />} />
          <Route path="campaigns/:code" element={<CampaignDetailPage />} />
          <Route path="entries" element={<Entries />} />
          <Route path="vouchers" element={<Vouchers />} />
          <Route path="rules" element={<RulesAndStackingPage />} />
          <Route path="stacking-rules/:id" element={<StackingRuleDetailPage />} />
          <Route path="flash-sales" element={<FlashSalesBundlesPage />} />
          <Route path="flash-sales/:slotCode" element={<FlashSaleDetailPage />} />
          <Route path="serial-batches/:code" element={<SerialBatchDetailPage />} />
          <Route path="anti-fraud" element={<AntiFraud />} />
          <Route path="antifraud-nd81" element={<AntiFraudNd81Page />} />
          <Route path="fraud-alerts/:id" element={<FraudAlertDetailPage />} />
          <Route path="legal-claims" element={<Decree81AndClaimsPage />} />
          <Route path="routing-forms" element={<RoutingFormsPage />} />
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
