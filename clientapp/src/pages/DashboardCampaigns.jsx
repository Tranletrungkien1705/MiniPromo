import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDate, fmtDateTime, CAMP_STATUSES, CHANNELS } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal, Drawer, QrImg } from '../components/Ui'
import { VinaWorkflowMap, VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui'
import { EntryDetailDrawer } from './EntriesPlay'

export function Dashboard() {
  const nav = useNavigate()
  const [d, setD] = useState(null)
  const [camps, setCamps] = useState([])
  const [entries, setEntries] = useState([])
  const [pipeStats, setPipeStats] = useState({
    orgsCount: 0,
    rulesCount: 0,
    bundlesCount: 0,
    filingsCount: 0,
    vouchersCount: 0,
    flashItemsCount: 0,
    activeLocksCount: 0,
    fraudRulesCount: 0,
    ledgersCount: 0,
    burnRatePct: 0,
    roiMultiplier: 0
  })
  const [openCampId, setOpenCampId] = useState(null)
  const [openEntry, setOpenEntry] = useState(null)
  const [dashFilter, setDashFilter] = useState({ status: '', channel: '' })

  const load = async () => {
    const [rd, rc, re] = await Promise.all([api.dashboard(), api.campaigns({ page: 1, pageSize: 15 }), api.entries({ page: 1, pageSize: 15 })])
    setD(rd.data)
    setCamps(rc.data.items || rc.data || [])
    setEntries(re.data.items || re.data || [])

    const [orgsRes, rulesRes, bundlesRes, filingsRes, vouchersRes, fsRes, fraudRes, ledgersRes, biRes] = await Promise.allSettled([
      api.orgs({ page: 1, pageSize: 1 }),
      api.rules({ page: 1, pageSize: 1 }),
      api.bundles({ page: 1, pageSize: 1 }),
      api.tradeFilings({ page: 1, pageSize: 1 }),
      api.vouchers({ page: 1, pageSize: 1 }),
      api.flashSales(),
      api.antiFraudRules({ page: 1, pageSize: 1 }),
      api.budgetLedgers({ page: 1, pageSize: 1 }),
      api.promoBi()
    ])
    const val = (r) => (r.status === 'fulfilled' ? r.value?.data : null)
    const fsData = val(fsRes)
    const biData = val(biRes)
    const flashSlots = fsData?.slots || []
    const flashItemsCount = flashSlots.reduce((acc, s) => acc + (s.items?.length || 0), 0)
    const activeLocksCount = (fsData?.reservations || []).filter(x => x.status === 'Reserved' || x.status === 'Locked').length

    setPipeStats({
      orgsCount: val(orgsRes)?.totalCount ?? (val(orgsRes)?.items?.length || 1),
      rulesCount: val(rulesRes)?.totalCount ?? 0,
      bundlesCount: val(bundlesRes)?.totalCount ?? 0,
      filingsCount: val(filingsRes)?.totalCount ?? 0,
      vouchersCount: val(vouchersRes)?.totalCount ?? 0,
      flashItemsCount,
      activeLocksCount,
      fraudRulesCount: val(fraudRes)?.totalCount ?? 0,
      ledgersCount: val(ledgersRes)?.totalCount ?? 0,
      burnRatePct: biData?.summary?.burnRatePct ?? 0,
      roiMultiplier: biData?.summary?.netRoiMultiplier ?? 0
    })
  }
  useEffect(() => { load() }, [])

  useVinaPageExport({
    title: 'Bảng điều khiển Khuyến mãi & Ngân sách',
    onExportExcel: () => api.exportPromoXlsx(),
    onExportPdf: () => api.exportPromoPdf()
  }, [])

  if (!d) return <div className="card muted">Đang tải tổng quan khuyến mãi…</div>

  const maxPlays = Math.max(1, ...(d.top || []).map(t => t.plays))
  const pendingClaims = entries.filter(e => e.win && e.claim === 1).length
  const claimedCount = entries.filter(e => e.win && e.claim === 2).length
  const loseCount = entries.filter(e => !e.win).length
  const maxBreak = Math.max(1, pendingClaims, claimedCount, loseCount)

  const workflowSteps = [
    {
      id: 'b1',
      stepNo: 1,
      phase: 'input',
      title: 'Khai báo Tổ chức, Kênh & Ngân sách',
      subtitle: `${pipeStats.orgsCount} tổ chức/tenant · ${d.campaigns} chiến dịch & trần BudgetCap`,
      role: 'Marketing',
      count: pipeStats.orgsCount,
      countLabel: 'tổ chức',
      status: 'ok',
      to: '/masters/orgs'
    },
    {
      id: 'b2',
      stepNo: 2,
      phase: 'input',
      title: 'Thiết lập Quy tắc, Combo & Stacking',
      subtitle: `${pipeStats.rulesCount} quy tắc Rule Engine · ${pipeStats.bundlesCount} gói Combo`,
      role: 'Marketing',
      count: pipeStats.rulesCount + pipeStats.bundlesCount,
      countLabel: 'rule/combo',
      status: 'ok',
      to: '/rules'
    },
    {
      id: 'b3',
      stepNo: 3,
      phase: 'approve',
      title: 'Kiểm tra MarginGuard & Duyệt NĐ81',
      subtitle: `${pipeStats.filingsCount} hồ sơ Sở Công Thương · ${d.pendingApproval ?? 0} CD chờ duyệt`,
      role: 'Tài chính',
      count: pipeStats.filingsCount + (d.pendingApproval ?? 0),
      pendingCount: d.pendingApproval ?? 0,
      countLabel: (d.pendingApproval ?? 0) > 0 ? 'chờ duyệt' : 'hồ sơ NĐ81',
      status: (d.pendingApproval ?? 0) > 0 ? 'warn' : 'ok',
      to: '/legal-claims',
      passLabel: 'Phát hành Voucher',
      passRoute: '/vouchers',
      failLabel: 'Sửa Chiến dịch',
      failRoute: '/campaigns'
    },
    {
      id: 'b4',
      stepNo: 4,
      phase: 'process',
      title: 'Phát hành Voucher / Flash Sale / Tem quay',
      subtitle: `${pipeStats.vouchersCount} mã Voucher · ${pipeStats.flashItemsCount} slot Flash Sale`,
      role: 'Vận hành',
      count: pipeStats.vouchersCount + pipeStats.flashItemsCount,
      countLabel: 'mã & slot',
      status: 'ok',
      to: '/vouchers'
    },
    {
      id: 'b5',
      stepNo: 5,
      phase: 'process',
      title: 'Kiểm định Anti-Fraud & Giữ chỗ Tồn kho',
      subtitle: `${pipeStats.fraudRulesCount} quy tắc chặn · Đã chặn ${d.blockedFraudCount ?? 0} lượt gian lận`,
      role: 'Hệ thống',
      count: pipeStats.fraudRulesCount + pipeStats.activeLocksCount,
      pendingCount: d.blockedFraudCount ?? 0,
      countLabel: 'quy tắc/lock',
      status: (d.blockedFraudCount ?? 0) > 0 ? 'danger' : 'ok',
      to: '/anti-fraud',
      passLabel: 'Chốt Ngân sách',
      passRoute: '/campaigns',
      failLabel: 'Hồ sơ Gian lận NĐ81',
      failRoute: '/antifraud-nd81'
    },
    {
      id: 'b6',
      stepNo: 6,
      phase: 'finance',
      title: 'Theo dõi Burn-Rate & Chốt Chi phí KM',
      subtitle: `Burn-rate ${pipeStats.burnRatePct}% · ${pipeStats.ledgersCount} bút toán sổ cái ngân sách`,
      role: 'Kế toán',
      count: pipeStats.ledgersCount,
      countLabel: 'bút toán',
      status: pipeStats.burnRatePct >= 80 ? 'warn' : 'ok',
      to: '/campaigns',
      passLabel: 'Báo cáo ROI',
      passRoute: '/reports',
      failLabel: 'Kiểm tra Stacking',
      failRoute: '/simulator'
    },
    {
      id: 'b7',
      stepNo: 7,
      phase: 'done',
      title: 'Phễu Voucher & ROI Chiến dịch',
      subtitle: `ROI ${pipeStats.roiMultiplier}x · ${d.totalPlays} lượt quay · ${d.totalWins} trúng thưởng`,
      role: 'Quản lý',
      count: d.totalPlays,
      countLabel: 'lượt · ROI',
      status: 'ok',
      to: '/reports'
    }
  ]

  const activeWfId = (d.pendingApproval ?? 0) > 0 ? 'b3' : (d.blockedFraudCount ?? 0) > 0 ? 'b5' : 'b4'

  return (
    <>
      <VinaWorkflowMap
        title="Luồng Khuyến mãi Đa kênh & Flash Sale (7 Bước Đầu – Cuối)"
        subtitle="Theo dõi thời gian thực từ Khai báo Kênh & Ngân sách → Stacking NĐ81 → Phát hành → Anti-Fraud → Quyết toán ROI. Chọn vai trò để lọc hoặc nhấp trực tiếp để mở màn hình."
        steps={workflowSteps}
        activeStepId={activeWfId}
        onSelectStep={(step) => {
          const target = step?.route || step?.to
          if (target) nav(target)
        }}
      />
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng chiến dịch</span><div className="kpi-icon"><Icon name="flag" size={17} /></div></div>
          <div className="kpi-val">{d.campaigns}</div>
          <div className="kpi-sub"><span>LIVE: {d.running} · Chờ duyệt: {d.pendingApproval ?? 0} · Tạm dừng: {d.paused ?? 0}</span><span className="delta-up">LIVE</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng lượt quay / Chơi</span><div className="kpi-icon"><Icon name="spark" size={17} /></div></div>
          <div className="kpi-val">{d.totalPlays}</div>
          <div className="kpi-sub"><span>Tỷ lệ trúng: {d.totalPlays ? Math.round((d.totalWins / d.totalPlays) * 100) : 0}% ({d.totalWins} trúng)</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Giá trị giải đã trao</span><div className="kpi-icon"><Icon name="award" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 20 }}>{fmtMoney(d.valueAwarded)}</div>
          <div className="kpi-sub"><span>Chờ trao: {pendingClaims} lượt</span></div>
        </div>
        <div className="kpi" style={{ cursor: 'pointer' }} onClick={() => nav('/anti-fraud')}>
          <div className="kpi-top"><span className="kpi-label">Lượt gian lận đã chặn</span><div className="kpi-icon"><Icon name="shield" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--err)' }}>{d.blockedFraudCount ?? 0}</div>
          <div className="kpi-sub"><span>Nhấn xem log Anti-Fraud ›</span></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h2 className="card-title">Hiệu suất Top chiến dịch</h2><span className="muted">Theo số lượt tham gia</span></div>
          <svg viewBox="0 0 460 140" style={{ width: '100%', height: 148 }} role="img" aria-label="Hiệu suất chiến dịch">
            {(d.top || []).slice(0, 4).map((t, i) => {
              const y = 12 + i * 32
              const w = Math.max(10, (t.plays / maxPlays) * 215)
              return (
                <g key={i}>
                  <text x="4" y={y + 15} fontSize="11.5" fill="#475569" fontWeight="600">{t.campaign.slice(0, 20)}</text>
                  <rect x="145" y={y + 3} width="215" height="16" rx="5" fill="#fffbeb" />
                  <rect x="145" y={y + 3} width={w} height="16" rx="5" fill="#b45309" />
                  <text x="368" y={y + 15} fontSize="11.5" fill="#0f172a" fontWeight="700">{t.plays} lượt ({t.wins} trúng)</text>
                </g>
              )
            })}
          </svg>
        </div>

        <div className="card">
          <div className="card-header"><h2 className="card-title">Phân loại kết quả & Trao thưởng</h2></div>
          <svg viewBox="0 0 360 140" style={{ width: '100%', height: 148 }} role="img" aria-label="Phân loại kết quả">
            {[
              { lbl: 'Đã trao thưởng', v: claimedCount, c: '#059669' },
              { lbl: 'Chờ trao thưởng', v: pendingClaims, c: '#d97706' },
              { lbl: 'Chưa trúng', v: loseCount, c: '#94a3b8' }
            ].map((b, i) => (
              <g key={b.lbl}>
                <text x="4" y={18 + i * 38 + 12} fontSize="12" fill="#475569" fontWeight="600">{b.lbl}</text>
                <rect x="120" y={18 + i * 38} width="180" height="16" rx="5" fill="#f1f5f9" />
                <rect x="120" y={18 + i * 38} width={Math.max(8, (b.v / maxBreak) * 180)} height="16" rx="5" fill={b.c} />
                <text x="312" y={18 + i * 38 + 12} fontSize="12" fill="#0f172a" fontWeight="700">{b.v}</text>
              </g>
            ))}
          </svg>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Chiến dịch khuyến mãi & Kiểm soát Ngân sách</h2>
          <button type="button" className="btn ghost sm" onClick={() => nav('/campaigns')}>Xem tất cả & Phê duyệt ›</button>
        </div>
        <VinaSavedViewsBar
          appCode="minipromo"
          screenKey="dashboard-campaigns"
          apiBaseUrl="/api/v1/saved-views"
          currentFilters={dashFilter}
          defaultViews={[
            { id: 'dash-live', name: 'Đang chạy Live', isPinned: true, filters: { status: '1', channel: '' } },
            { id: 'dash-tiktok', name: 'TikTok Shop', isPinned: false, filters: { status: '', channel: 'TikTok Shop' } }
          ]}
          onApplyView={(f) => setDashFilter({ status: f.status !== undefined ? String(f.status) : '', channel: f.channel || '' })}
          onResetFilters={() => setDashFilter({ status: '', channel: '' })}
        />
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead><tr><th>Mã</th><th>Tên chiến dịch</th><th>Kênh</th><th>Thời gian</th><th className="right">Ngân sách đã chi / Trần</th><th>Trạng thái</th><th></th></tr></thead>
            <tbody>
              {camps
                .filter(c => (!dashFilter.status || String(c.status) === dashFilter.status) && (!dashFilter.channel || c.channel === dashFilter.channel))
                .slice(0, 8)
                .map(c => (
                <tr key={c.id} className="clickable" data-no-row-detail="true" onClick={() => nav(`/campaigns/${encodeURIComponent(c.code)}`)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{c.code}</td>
                  <td><div className="cell-ellipsis" style={{ fontWeight: 600 }}>{c.name}</div></td>
                  <td><span className="pill">{c.channel || 'Omnichannel'}</span></td>
                  <td className="tnum muted">{fmtDate(c.fromDate)} → {fmtDate(c.toDate)}</td>
                  <td className="right tnum">{fmtMoney(c.budgetUsed)} / {c.budgetCap > 0 ? fmtMoney(c.budgetCap) : '∞'}</td>
                  <td><Badge text={c.statusText} css={c.statusCss} />{c.live && <span className="badge success" style={{ marginLeft: 5 }}>LIVE</span>}</td>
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
                  <td className="cell-ellipsis">{e.campaign}</td>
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

export function Campaigns() {
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [channel, setChannel] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [open, setOpen] = useState(null)
  const [formCamp, setFormCamp] = useState(null) // null = closed, {} = new, {id...} = edit
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.campaigns({ q, status, channel, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, status, channel])
  useEffect(() => {
    if (searchParams.get('new') === '1') {
      setSearchParams({}, { replace: true })
      nav('/campaigns/new', { replace: true })
    }
  }, [searchParams, setSearchParams, nav])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Quản lý Chiến dịch Khuyến mãi & Ngân sách',
    onExportExcel: () => api.exportTableXlsx({
      title: 'Danh sách Chiến dịch Khuyến mãi & Ngân sách',
      sheetName: 'ChienDichKM',
      fileName: 'MiniPromo-Campaigns.xlsx',
      columns: [
        { header: 'Mã CD', key: 'code', width: 16 },
        { header: 'Tên chiến dịch', key: 'name', width: 32 },
        { header: 'Kênh', key: 'channel', width: 16 },
        { header: 'Đã chi (đ)', key: 'budgetUsed', width: 18 },
        { header: 'Trần ngân sách', key: 'budgetCap', width: 18 },
        { header: 'Burn %', key: 'burnRatePct', width: 12 },
        { header: 'Lượt chơi', key: 'plays', width: 12 },
        { header: 'Trạng thái', key: 'statusText', width: 18 }
      ],
      rows
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH CHIẾN DỊCH KHUYẾN MÃI & NGÂN SÁCH',
      subtitle: `Trang ${data.page} · Tổng ${data.totalCount} chiến dịch`,
      fileName: 'MiniPromo-Campaigns.pdf',
      columns: [
        { header: 'Mã CD', key: 'code', width: 14 },
        { header: 'Tên chiến dịch', key: 'name', width: 28 },
        { header: 'Kênh', key: 'channel', width: 14 },
        { header: 'Đã chi', key: 'budgetUsed', width: 16 },
        { header: 'Burn %', key: 'burnRatePct', width: 10 },
        { header: 'Trạng thái', key: 'statusText', width: 16 }
      ],
      rows
    })
  }, [rows, data.page, data.totalCount])

  const del = async (e, c) => {
    e.stopPropagation()
    if (!confirm(`Xóa chiến dịch ${c.code} (${c.name})?`)) return
    try {
      const r = await api.deleteCampaign(c.id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="stage-grid">
        {[{ v: '', l: 'Tất cả trạng thái' }, ...CAMP_STATUSES.map(s => ({ v: String(s.value), l: s.label }))].map(st => (
          <button key={st.v} type="button" className={`stage-pill-card ${status === st.v ? 'active' : ''}`}
            onClick={() => { setStatus(st.v); setPage(1) }}>
            <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--text-muted)' }}>Lọc trạng thái</div>
            <div style={{ fontSize: 13.5, fontWeight: 700, marginTop: 2 }}>{st.l}</div>
          </button>
        ))}
      </div>

      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Quản lý Chiến dịch Khuyến mãi & Ngân sách</h1>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn sm" onClick={() => nav('/campaigns/new')}><Icon name="plus" size={14} /> Tạo chiến dịch</button>
          </div>
        </div>

        <VinaSavedViewsBar
          appCode="minipromo"
          screenKey="campaigns"
          apiBaseUrl="/api/v1/saved-views"
          currentFilters={{ q, status, channel }}
          defaultViews={[
            { id: 'live-campaigns', name: 'Đang chạy Live', isPinned: true, filters: { status: '1' } },
            { id: 'pending-cfo', name: 'Chờ duyệt Ngân sách', isPinned: true, filters: { status: '3' } },
            { id: 'draft-campaigns', name: 'Bản nháp', isPinned: false, filters: { status: '0' } },
            { id: 'tiktok-shop', name: 'Kênh TikTok Shop', isPinned: false, filters: { channel: 'TikTok Shop' } },
          ]}
          onApplyView={(f) => {
            setQ(f.q || '')
            setStatus(f.status !== undefined ? String(f.status) : '')
            setChannel(f.channel || '')
            setPage(1)
          }}
          onResetFilters={() => {
            setQ('')
            setStatus('')
            setChannel('')
            setPage(1)
          }}
        />

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 280 }}>
            <label>Tìm theo mã / tên chiến dịch</label>
            <input placeholder="VD: TET2026, Flash Sale..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Kênh triển khai</label>
            <select value={channel} onChange={e => { setChannel(e.target.value); setPage(1) }}>
              <option value="">— Tất cả kênh —</option>
              {CHANNELS.map(ch => <option key={ch} value={ch}>{ch}</option>)}
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Tìm kiếm</button>
        </div>

        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead><tr><th>Mã</th><th>Tên chiến dịch</th><th>Kênh</th><th>Thời gian</th><th className="right">Giải</th><th className="right">Ngân sách / Burn %</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {rows.map(c => {
                const pct = Math.min(100, c.burnRatePct || 0)
                return (
                  <tr key={c.id} className="clickable" data-no-row-detail="true" onClick={() => nav(`/campaigns/${encodeURIComponent(c.code)}`)}>
                    <td className="mono" style={{ fontWeight: 700 }}>{c.code}</td>
                    <td><div className="cell-ellipsis" style={{ fontWeight: 600 }}>{c.name}</div></td>
                    <td><span className="pill">{c.channel || 'Omnichannel'}</span></td>
                    <td className="tnum muted">{fmtDate(c.fromDate)} → {fmtDate(c.toDate)}</td>
                    <td className="right tnum">{c.prizes}</td>
                    <td className="right tnum" style={{ minWidth: 165 }}>
                      <div style={{ fontSize: 12, fontWeight: 600 }}>{fmtMoney(c.budgetUsed)} / {c.budgetCap > 0 ? fmtMoney(c.budgetCap) : '∞'}</div>
                      {c.budgetCap > 0 && (
                        <div className="prog-track" style={{ marginTop: 4 }}>
                          <div className="prog-fill" style={{ width: `${pct}%`, background: pct >= 100 ? 'var(--err)' : pct >= 80 ? 'var(--warn)' : 'var(--ok)' }} />
                        </div>
                      )}
                    </td>
                    <td><Badge text={c.statusText} css={c.statusCss} />{c.live && <span className="badge success" style={{ marginLeft: 5 }}>LIVE</span>}</td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        <button type="button" className="btn ghost xs" title="Mở không gian chi tiết" onClick={() => nav(`/campaigns/${encodeURIComponent(c.code)}`)}>Chi tiết ›</button>
                        <button type="button" className="btn gray xs" title="Xóa" onClick={(e) => del(e, c)}><Icon name="trash" size={12} /></button>
                      </div>
                    </td>
                  </tr>
                )
              })}
              {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có chiến dịch phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {open && <CampaignDetailDrawer id={open} onClose={() => setOpen(null)} onChanged={() => load(page, pageSize)} />}
      {formCamp && <CampaignFormModal initial={formCamp.id ? formCamp : null} onClose={() => setFormCamp(null)} onSaved={(m) => { setFormCamp(null); setMsg({ ok: true, text: m }); load(page, pageSize) }} />}
    </>
  )
}

export function CampaignDetailDrawer({ id, onClose, onChanged }) {
  const nav = useNavigate()
  const [c, setC] = useState(null)
  const [msg, setMsg] = useState(null)
  const [pf, setPf] = useState({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
  const [editPrizeId, setEditPrizeId] = useState(null)
  const [vf, setVf] = useState({ count: 5, prefix: '', discountValue: 100000, minOrderAmount: 300000, isStackable: true })
  const [rejectReason, setRejectReason] = useState('')

  const load = () => api.campaign(id).then(r => setC(r.data))
  useEffect(() => { load() }, [id])

  const flash = (ok, text) => { setMsg({ ok, text }); setTimeout(() => setMsg(null), 4000) }
  const act = async (fn, okMsg) => {
    try { const r = await fn(); flash(true, okMsg || r.data?.msg || 'Thành công'); await load(); onChanged?.() }
    catch (e) { flash(false, e.message) }
  }

  const savePrize = async () => {
    try {
      const payload = { ...pf, value: Number(pf.value), quantity: Number(pf.quantity), weight: Number(pf.weight) }
      if (editPrizeId) await api.updatePrize(editPrizeId, payload)
      else await api.addPrize(id, payload)
      setPf({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
      setEditPrizeId(null)
      flash(true, editPrizeId ? 'Đã cập nhật giải thưởng.' : 'Đã thêm hạng giải.')
      await load(); onChanged?.()
    } catch (e) { flash(false, e.message) }
  }

  const genVouchers = async () => {
    try {
      const r = await api.generateVouchers(id, {
        count: Number(vf.count), prefix: vf.prefix || c.code,
        discountType: 0, discountValue: Number(vf.discountValue),
        minOrderAmount: Number(vf.minOrderAmount), isStackable: vf.isStackable
      })
      flash(true, r.data.msg)
      await load(); onChanged?.()
    } catch (e) { flash(false, e.message) }
  }

  if (!c) return <Drawer title="Đang tải chiến dịch…" onClose={onClose}><p className="muted">Đang tải…</p></Drawer>

  const stepIdx = c.status === 0 ? 0 : c.status === 3 ? 1 : (c.status === 1 || c.status === 4) ? 2 : 3
  const steps = ['Nháp', 'Chờ duyệt', c.status === 4 ? 'Tạm dừng' : 'Đang chạy Live', 'Kết thúc']

  return (
    <Drawer title={c.name} subtitle={`Mã chiến dịch: ${c.code} · Kênh: ${c.channel || 'Omnichannel'}`}
      badge={<><Badge text={c.statusText} css={c.statusCss} />{c.live && <Badge text="LIVE" css="success" />}</>}
      onClose={onClose}
      footer={
        <>
          <div className="row" style={{ gap: 6 }}>
            {(c.status === 0 || c.status === 4) && (
              <button type="button" className="btn warning sm" onClick={() => act(() => api.submitApproval(id, { actor: 'Marketing Lead' }))}>Trình duyệt</button>
            )}
            {(c.status === 0 || c.status === 3 || c.status === 4) && (
              <button type="button" className="btn success sm" onClick={() => act(() => api.approveCampaign(id, { actor: 'CFO / Duyệt ngân sách' }))}>Phê duyệt & Chạy Live</button>
            )}
            {c.status === 3 && (
              <>
                <input style={{ width: 150, padding: '4px 8px', fontSize: 12 }} placeholder="Lý do từ chối..." value={rejectReason} onChange={e => setRejectReason(e.target.value)} />
                <button type="button" className="btn danger sm" onClick={() => act(() => api.rejectCampaign(id, { reason: rejectReason }))}>Từ chối</button>
              </>
            )}
            {c.status === 1 && <button type="button" className="btn warning sm" onClick={() => act(() => api.pauseCampaign(id, { reason: 'Tạm dừng kiểm tra' }))}>Tạm dừng</button>}
            {(c.status === 1 || c.status === 4 || c.status === 3) && <button type="button" className="btn gray sm" onClick={() => act(() => api.endCampaign(id))}>Kết thúc</button>}
          </div>
          <div className="row" style={{ gap: 6 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportCampaignReportPdf(id).catch(e => flash(false, e.message))}><Icon name="pdf" size={14} /> PDF Quyết toán</button>
            <button type="button" className="btn ghost sm" onClick={() => { onClose(); nav(`/play/${encodeURIComponent(c.code)}`) }}>Quay thử ngay</button>
          </div>
        </>
      }>
      <Flash msg={msg} />
      {c.pauseReason && <div className="flash err">{c.pauseReason}</div>}
      {c.rejectReason && <div className="flash err">Lý do trả sửa: {c.rejectReason}</div>}

      <div className="stepper">
        {steps.map((lbl, idx) => (
          <div key={lbl} className={`step-node ${stepIdx > idx ? 'done' : stepIdx === idx ? 'active' : ''}`}>
            <div className="step-dot">{stepIdx > idx ? '✓' : idx + 1}</div>
            <span className="step-label">{lbl}</span>
            {idx < steps.length - 1 && <div className="step-line" />}
          </div>
        ))}
      </div>

      <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center', marginBottom: 14, gap: 12 }}>
        <div className="dl" style={{ flex: 1, marginBottom: 0 }}>
          <div className="dl-item"><span className="k">Lượt chơi / Trúng</span><span className="v tnum">{c.plays} / {c.wins} trúng</span></div>
          <div className="dl-item"><span className="k">Đã chi (Giải + Voucher)</span><span className="v tnum">{fmtMoney(c.budgetUsed)}</span></div>
          <div className="dl-item"><span className="k">Trần ngân sách (Cap)</span><span className="v tnum">{c.budgetCap > 0 ? fmtMoney(c.budgetCap) : 'Không giới hạn'}</span></div>
          <div className="dl-item"><span className="k">Burn Rate</span><span className="v tnum" style={{ color: c.burnRatePct >= 100 ? 'var(--err)' : 'var(--ok)' }}>{c.burnRatePct ?? 0}%</span></div>
        </div>
        <QrImg text={`${window.location.origin}/play/${encodeURIComponent(c.code)}`} size={84} />
      </div>

      <div className="section-h">Cơ cấu giải thưởng ({c.prizes.length})</div>
      <div className="table-wrap" style={{ marginBottom: 14 }}>
        <table>
          <thead><tr><th>Hạng</th><th>Giải thưởng</th><th className="right">Giá trị</th><th className="right">Còn / Tổng</th><th className="right">Trọng số</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {c.prizes.map(p => (
              <tr key={p.id}>
                <td>{p.tier}</td>
                <td><strong>{p.name}</strong></td>
                <td className="right tnum">{fmtMoney(p.value)}</td>
                <td className="right tnum">{p.remaining}/{p.quantity}</td>
                <td className="right tnum">{p.weight}</td>
                <td className="right">
                  <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                    <button type="button" className="btn ghost xs" onClick={() => { setEditPrizeId(p.id); setPf({ name: p.name, tier: p.tier, value: p.value, quantity: p.quantity, weight: p.weight }) }}><Icon name="edit" size={11} /></button>
                    {p.awarded === 0 && (
                      <button type="button" className="btn gray xs" onClick={() => act(() => api.deletePrize(p.id), 'Đã xóa giải.')}><Icon name="trash" size={11} /></button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {c.status !== 2 && (
        <div className="card" style={{ background: 'var(--surface-subtle)' }}>
          <div className="section-h" style={{ marginTop: 0 }}>
            <span>{editPrizeId ? 'Cập nhật hạng giải' : 'Thêm hạng giải thưởng'}</span>
            {editPrizeId && <button type="button" className="btn gray xs" onClick={() => { setEditPrizeId(null); setPf({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 }) }}>Hủy sửa</button>}
          </div>
          <div className="form-grid">
            <Field label="Hạng giải"><input placeholder="VD: Giải Ba" value={pf.tier} onChange={e => setPf({ ...pf, tier: e.target.value })} /></Field>
            <Field label="Tên giải *"><input placeholder="VD: Voucher 500K" value={pf.name} onChange={e => setPf({ ...pf, name: e.target.value })} /></Field>
            <Field label="Giá trị (đ)"><input type="number" value={pf.value} onChange={e => setPf({ ...pf, value: e.target.value })} /></Field>
            <Field label="Số suất"><input type="number" min="1" value={pf.quantity} onChange={e => setPf({ ...pf, quantity: e.target.value })} /></Field>
            <Field label="Trọng số"><input type="number" min="1" value={pf.weight} onChange={e => setPf({ ...pf, weight: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}><button type="button" className="btn sm" onClick={savePrize} disabled={!pf.name.trim()}>{editPrizeId ? 'Lưu cập nhật giải' : '+ Thêm giải'}</button></div>
        </div>
      )}

      <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)', marginBottom: 0 }}>
        <div className="section-h" style={{ marginTop: 0 }}>Phát hành nhanh lô mã Voucher</div>
        <div className="form-grid">
          <Field label="Số lượng mã"><input type="number" min="1" max="500" value={vf.count} onChange={e => setVf({ ...vf, count: e.target.value })} /></Field>
          <Field label="Tiền tố mã"><input placeholder={c.code} value={vf.prefix} onChange={e => setVf({ ...vf, prefix: e.target.value })} /></Field>
          <Field label="Mệnh giá (đ)"><input type="number" min="1000" value={vf.discountValue} onChange={e => setVf({ ...vf, discountValue: e.target.value })} /></Field>
          <Field label="Đơn tối thiểu (đ)"><input type="number" min="0" value={vf.minOrderAmount} onChange={e => setVf({ ...vf, minOrderAmount: e.target.value })} /></Field>
        </div>
        <div className="row" style={{ marginTop: 10, justifyContent: 'space-between' }}>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
            <input type="checkbox" checked={vf.isStackable} onChange={e => setVf({ ...vf, isStackable: e.target.checked })} />
            <span>Cho phép cộng dồn (Stackable)</span>
          </label>
          <button type="button" className="btn sm" onClick={genVouchers}><Icon name="ticket" size={14} /> Phát hành lô Voucher</button>
        </div>
      </div>
    </Drawer>
  )
}

function CampaignFormModal({ initial, onClose, onSaved }) {
  const toIsoDate = (d) => d ? new Date(d).toISOString().slice(0, 10) : ''
  const [f, setF] = useState({
    name: initial?.name || '',
    code: initial?.code || '',
    channel: initial?.channel || 'Omnichannel',
    description: initial?.description || '',
    fromDate: toIsoDate(initial?.fromDate) || new Date().toISOString().slice(0, 10),
    toDate: toIsoDate(initial?.toDate) || new Date(Date.now() + 30 * 86400000).toISOString().slice(0, 10),
    loseWeight: initial?.loseWeight ?? 100,
    budgetCap: initial?.budgetCap ?? 50000000,
    estimatedGmv: initial?.estimatedGmv ?? 250000000
  })
  const [err, setErr] = useState('')
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    try {
      if (!f.name.trim()) { setErr('Cần tên chiến dịch.'); return }
      const payload = { ...f, loseWeight: Number(f.loseWeight), budgetCap: Number(f.budgetCap), estimatedGmv: Number(f.estimatedGmv) }
      const r = initial ? await api.updateCampaign(initial.id, payload) : await api.createCampaign(payload)
      onSaved(r.data.msg || (initial ? 'Đã cập nhật chiến dịch.' : 'Đã tạo chiến dịch.'))
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title={initial ? `Sửa chiến dịch ${initial.code}` : 'Tạo chiến dịch khuyến mãi mới'} onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>{initial ? 'Lưu thay đổi' : 'Tạo chiến dịch'}</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Tên chiến dịch *"><input placeholder="VD: Tri ân khách hàng Q3" value={f.name} onChange={e => up('name', e.target.value)} /></Field>
        <Field label="Mã công khai"><input disabled={!!initial} placeholder="Tự sinh nếu để trống" value={f.code} onChange={e => up('code', e.target.value)} /></Field>
        <Field label="Kênh triển khai">
          <select value={f.channel} onChange={e => up('channel', e.target.value)}>
            {CHANNELS.map(ch => <option key={ch} value={ch}>{ch}</option>)}
          </select>
        </Field>
        <Field label="Từ ngày"><input type="date" value={f.fromDate} onChange={e => up('fromDate', e.target.value)} /></Field>
        <Field label="Đến ngày"><input type="date" value={f.toDate} onChange={e => up('toDate', e.target.value)} /></Field>
        <Field label="Trọng số 'không trúng'"><input type="number" value={f.loseWeight} onChange={e => up('loseWeight', e.target.value)} /></Field>
        <Field label="Trần ngân sách (0 = không giới hạn)"><input type="number" value={f.budgetCap} onChange={e => up('budgetCap', e.target.value)} /></Field>
        <Field label="GMV mục tiêu (đ)"><input type="number" value={f.estimatedGmv} onChange={e => up('estimatedGmv', e.target.value)} /></Field>
      </div>
      <div style={{ marginTop: 10 }}>
        <Field label="Mô tả thể lệ"><textarea rows={2} value={f.description} onChange={e => up('description', e.target.value)} /></Field>
      </div>
    </Modal>
  )
}
