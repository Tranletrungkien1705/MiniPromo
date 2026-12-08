import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Icon } from './components/Ui'
import { submitVinaConsent, VinaConsentCheckbox, VinaCopilotDrawer } from './vinacore-ui'
import { Dashboard, Campaigns } from './pages/DashboardCampaigns'
import { Entries, Play } from './pages/EntriesPlay'
import { Vouchers, CartSimulator } from './pages/VouchersSimulator'
import { AntiFraud, PromoBi, Orgs } from './pages/AntiFraudBiOrgs'
import RulesAndStackingPage from './pages/RulesAndStackingPage'
import FlashSalesBundlesPage from './pages/FlashSalesBundlesPage'
import Decree81AndClaimsPage from './pages/Decree81AndClaimsPage'

const MODULES = [
  {
    key: 'setup', label: 'Đầu vào & Thiết lập', icon: 'flag', path: '/campaigns',
    match: (p) => p.startsWith('/masters/orgs') || p.startsWith('/campaigns') || p.startsWith('/rules') || p.startsWith('/flash-sales'),
    subs: [
      { to: '/masters/orgs', label: 'Tổ chức, Kênh & Multi-Tenant', icon: 'org', group: 'Tầng 1 · Đầu vào & Thiết lập (B1–B2)' },
      { to: '/campaigns', label: 'Chiến dịch & Trần Ngân sách', icon: 'flag', group: 'Tầng 1 · Đầu vào & Thiết lập (B1–B2)' },
      { to: '/rules', label: 'Quy tắc & Ma trận Stacking', icon: 'list', group: 'Tầng 1 · Đầu vào & Thiết lập (B1–B2)' },
      { to: '/flash-sales', label: 'Flash Sale, Combo & Serial', icon: 'spark', group: 'Tầng 1 · Đầu vào & Thiết lập (B1–B2)' }
    ]
  },
  {
    key: 'issue', label: 'Duyệt NĐ81 & Phát hành', icon: 'ticket', path: '/vouchers',
    match: (p) => p.startsWith('/legal-claims') || p.startsWith('/vouchers') || p.toLowerCase().startsWith('/play'),
    subs: [
      { to: '/legal-claims', label: 'MarginGuard & Sở Công Thương NĐ81', icon: 'award', group: 'Tầng 2 · Duyệt NĐ81 & Phát hành (B3–B4)' },
      { to: '/vouchers', label: 'Kho & Lô phát hành Voucher', icon: 'ticket', group: 'Tầng 2 · Duyệt NĐ81 & Phát hành (B3–B4)' },
      { to: '/play', label: 'Cổng quay thưởng Tem QR', icon: 'spark', group: 'Tầng 2 · Duyệt NĐ81 & Phát hành (B3–B4)' }
    ]
  },
  {
    key: 'control', label: 'Anti-Fraud & Kiểm soát', icon: 'shield', path: '/anti-fraud',
    match: (p) => p.startsWith('/anti-fraud') || p.startsWith('/entries') || p.startsWith('/simulator'),
    subs: [
      { to: '/anti-fraud', label: 'Anti-Fraud & Giữ chỗ Tồn kho', icon: 'shield', group: 'Tầng 3 · Anti-Fraud & Kiểm soát (B5–B6)' },
      { to: '/entries', label: 'Lịch sử lượt chơi & Trao thưởng', icon: 'list', group: 'Tầng 3 · Anti-Fraud & Kiểm soát (B5–B6)' },
      { to: '/simulator', label: 'Giả lập Xếp chồng NĐ81', icon: 'cart', group: 'Tầng 3 · Anti-Fraud & Kiểm soát (B5–B6)' }
    ]
  },
  {
    key: 'overview', label: 'Quản trị & Báo cáo ROI', icon: 'dash', path: '/',
    match: (p) => p === '/' || p.startsWith('/reports'),
    subs: [
      { to: '/', label: 'Bảng điều khiển (Pipeline 7 bước)', icon: 'dash', end: true, group: 'Tầng 4 · Quản trị & Báo cáo ROI (B7)' },
      { to: '/reports', label: 'Phễu Voucher, Sổ cái & ROI BI', icon: 'bar', group: 'Tầng 4 · Quản trị & Báo cáo ROI (B7)' }
    ]
  }
]

const ALL_SUBS = MODULES.flatMap(m => m.subs)

function Layout({ orgState, reloadOrgs, onOpenPrivacy }) {
  const loc = useLocation()
  const nav = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => ALL_SUBS.find(s => loc.pathname === s.to || (s.to !== '/' && loc.pathname.toLowerCase().startsWith(s.to.toLowerCase()))) || activeMod.subs[0], [activeMod, loc.pathname])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault(); setCmdOpen(o => !o); setCmdQ('')
      } else if (e.key === 'Escape') setCmdOpen(false)
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const cmdItems = useMemo(() => {
    const all = [
      { label: 'Bảng điều khiển tổng quan', cat: 'Điều hành', to: '/' },
      { label: 'Báo cáo ROI & Redemption BI', cat: 'Báo cáo BI', to: '/reports' },
      { label: 'Quản lý Chiến dịch & Phê duyệt Ngân sách', cat: 'Chiến dịch', to: '/campaigns' },
      { label: 'Tạo chiến dịch khuyến mãi mới', cat: 'Thao tác', to: '/campaigns?new=1' },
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

  const handleOrgSwitch = async (id) => {
    await api.switchOrg(id)
    window.location.reload()
  }

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <div className="row" style={{ gap: 8, flexWrap: 'nowrap' }}>
          <button
            type="button"
            className="mobile-menu-btn"
            aria-label="Mở menu"
            onClick={() => setMobileNavOpen(o => !o)}
          >
            ☰
          </button>
          <div className="vc-brand" onClick={() => nav('/')}>
            <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
            <div>
              <div className="vc-brand-name">MiniPromo</div>
              <div className="vc-brand-sub">Khuyến mãi · Voucher · Anti-Fraud</div>
            </div>
          </div>
        </div>

        <nav className="vc-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(m => (
            <button key={m.key} type="button"
              className={`vc-top-tab ${activeMod.key === m.key ? 'active' : ''}`}
              onClick={() => nav(m.path)}>
              <Icon name={m.icon} size={15} />
              <span>{m.label}</span>
            </button>
          ))}
        </nav>

        <div className="vc-top-right">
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
          <button type="button" className="vc-top-btn" onClick={() => api.exportPromoXlsx().catch(e => alert(e.message))}>
            <Icon name="excel" size={13} /> <span>Xuất Excel (.xlsx)</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={() => api.exportPromoPdf().catch(e => alert(e.message))}>
            <Icon name="pdf" size={13} /> <span>In / Tải PDF</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={onOpenPrivacy}>
            <span>NĐ 13/2023</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
            <Icon name="search" size={13} /> <span className="vc-kbd">Ctrl+K</span>
          </button>
        </div>
      </header>

      <div className="vc-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} aria-hidden="true" />}
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''} ${mobileNavOpen ? 'mobile-open' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">Danh mục & Nghiệp vụ</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(c => !c)} aria-label="Thu gọn menu">
              <Icon name="menu" size={15} />
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc chức năng / Master..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu chức năng">
            {filteredSubs.map((s, idx) => {
              const showGroup = idx === 0 || filteredSubs[idx - 1].group !== s.group
              return (
                <React.Fragment key={s.to}>
                  {showGroup && <div className="vc-nav-group">{s.group}</div>}
                  <NavLink to={s.to} end={s.end} onClick={() => setMobileNavOpen(false)} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                    <Icon name={s.icon} size={15} />
                    <span>{s.label}</span>
                  </NavLink>
                </React.Fragment>
              )
            })}
          </nav>
          <div className="vc-sidebar-foot">
            <span>Promo Engine</span>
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
              <button type="button" className="btn ghost sm" onClick={() => api.exportPromoXlsx().catch(e => alert(e.message))}>
                <Icon name="excel" size={14} /> Xuất Excel (.xlsx)
              </button>
              <button type="button" className="btn ghost sm" onClick={() => api.exportPromoPdf().catch(e => alert(e.message))}>
                <Icon name="pdf" size={14} /> In / Tải PDF
              </button>
              <button type="button" className="btn ghost sm" onClick={() => nav('/simulator')}>
                <Icon name="cart" size={14} /> Giả lập Xếp chồng
              </button>
              <button type="button" className="btn sm" onClick={() => nav('/campaigns?new=1')}>
                <Icon name="plus" size={14} /> Tạo chiến dịch
              </button>
            </div>
          </div>
          <div className="content-body">
            <Outlet />
          </div>
        </main>
      </div>

      {cmdOpen && (
        <div className="modal-bg" onClick={() => setCmdOpen(false)}>
          <div className="modal cmd-modal" onClick={e => e.stopPropagation()}>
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

function PrivacyConsentModal({ onClose, onSaved }) {
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [tier1, setTier1] = useState(false)
  const [tier2, setTier2] = useState(false)
  const [attempted, setAttempted] = useState(false)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')

  const handleSubmit = async (e) => {
    e.preventDefault()
    setAttempted(true)
    if (!tier1) return
    setBusy(true)
    setErr('')
    try {
      await submitVinaConsent('', {
        email: email.trim(),
        fullName: fullName.trim(),
        role: 'Trade Marketing',
        systemCode: 'MiniPromo',
        consentProfileAndLogin: tier1,
        consentPreferencesAndAiHistory: tier2
      })
      onSaved?.('Đã lưu đồng thuận dữ liệu cá nhân NĐ 13/2023.')
      onClose()
    } catch (ex) {
      setErr(ex.message || 'Không thể lưu đồng thuận.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="modal-bg" onClick={onClose}>
      <div className="modal" style={{ width: 'min(540px, 96vw)' }} onClick={(e) => e.stopPropagation()}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
          <h3 style={{ margin: 0 }}>Đồng thuận Dữ liệu Cá nhân (NĐ 13/2023/NĐ-CP)</h3>
          <button type="button" className="btn ghost sm" onClick={onClose}>Đóng</button>
        </div>
        {err && <div className="badge danger" style={{ marginBottom: 10 }}>{err}</div>}
        <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div className="form-grid">
            <div>
              <label>Họ và tên *</label>
              <input className="input" required value={fullName} onChange={(e) => setFullName(e.target.value)} placeholder="Nguyễn Trade Marketing" />
            </div>
            <div>
              <label>Email *</label>
              <input className="input" type="email" required value={email} onChange={(e) => setEmail(e.target.value)} placeholder="marketing@minipromo.vn" />
            </div>
          </div>
          <VinaConsentCheckbox
            consentProfileAndLogin={tier1}
            consentPreferencesAndAiHistory={tier2}
            onChangeTier1={setTier1}
            onChangeTier2={setTier2}
            showError={attempted}
            disabled={busy}
          />
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={onClose}>Đóng</button>
            <button type="submit" className="btn sm" disabled={busy || !tier1}>
              {busy ? 'Đang lưu...' : 'Xác nhận Đồng thuận'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}

export default function App() {
  const [orgState, setOrgState] = useState({ currentOrgId: '', items: [] })
  const [privacyOpen, setPrivacyOpen] = useState(false)
  const [consentMsg, setConsentMsg] = useState('')
  const reloadOrgs = () => api.orgs().then(r => setOrgState(r.data)).catch(() => {})
  useEffect(() => { reloadOrgs() }, [])
  useEffect(() => {
    if (!consentMsg) return
    const t = setTimeout(() => setConsentMsg(''), 4000)
    return () => clearTimeout(t)
  }, [consentMsg])

  return (
    <>
      <Routes>
        <Route path="/" element={<Layout orgState={orgState} reloadOrgs={reloadOrgs} onOpenPrivacy={() => setPrivacyOpen(true)} />}>
          <Route index element={<Dashboard />} />
          <Route path="campaigns" element={<Campaigns />} />
          <Route path="entries" element={<Entries />} />
          <Route path="vouchers" element={<Vouchers />} />
          <Route path="rules" element={<RulesAndStackingPage />} />
          <Route path="flash-sales" element={<FlashSalesBundlesPage />} />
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
      {consentMsg && (
        <div style={{ position: 'fixed', top: 68, right: 16, zIndex: 1300, background: '#059669', color: '#fff', padding: '10px 14px', borderRadius: 10, fontWeight: 600 }}>
          {consentMsg}
        </div>
      )}
      {privacyOpen && <PrivacyConsentModal onClose={() => setPrivacyOpen(false)} onSaved={setConsentMsg} />}
      <VinaCopilotDrawer
        botName="PromoCopilot"
        roleLabel="Trade Marketing · Brand Mgr · Admin"
        providerLabel="Gemini 3.5 Flash AI"
        authToken="demo-promo"
        suggestedPrompts={[
          'Đánh giá xếp chồng giỏ hàng 2.000.000đ hạng VIP theo NĐ 81',
          'Kiểm tra tiến độ tiêu thụ ngân sách các chiến dịch hiện tại',
          'Danh sách hồ sơ Sở Công Thương NĐ 81/2018',
          'Tạo chiến dịch mới Flash Sale Cuối Tuần ngân sách 50 triệu trên TikTok Shop'
        ]}
        welcomeMessage="Xin chào! Tôi là PromoCopilot — tính xếp chồng giỏ hàng NĐ 81, theo dõi ngân sách chiến dịch, hồ sơ Sở Công Thương và tạo chiến dịch nháp (qua Thẻ Xác Nhận)."
      />
    </>
  )
}
