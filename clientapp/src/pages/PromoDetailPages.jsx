import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDate, fmtDateTime, CAMP_STATUSES, CHANNELS, FRAUD_TYPES } from '../api'
import { Icon, Badge, Flash, Field, QrImg } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'

const MEDIA_SPLIT_RX = /(?:\r?\n|;\s*(?=https?:|data:|\/)|,\s*(?=https?:|data:|\/))/i

function splitMediaUrls(raw) {
  if (!raw) return []
  return String(raw).split(MEDIA_SPLIT_RX).map(x => x.trim()).filter(Boolean)
}

function buildFlashSkuSvgDataUrl(code = 'SKU', name = 'Flash Sale', hex = '#d97706') {
  const safeCode = String(code || 'SKU').replace(/[<>&"']/g, '').slice(0, 18)
  const safeName = String(name || safeCode).replace(/[<>&"']/g, '').slice(0, 22)
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="160" height="100" viewBox="0 0 160 100"><defs><linearGradient id="fsg" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="${hex}"/><stop offset="100%" stop-color="#0f172a"/></linearGradient></defs><rect width="160" height="100" rx="10" fill="url(#fsg)"/><text x="12" y="34" font-family="monospace" font-size="11" font-weight="700" fill="#fde68a">${safeCode}</text><text x="12" y="64" font-family="sans-serif" font-size="12" font-weight="700" fill="#ffffff">${safeName}</text></svg>`
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
}

function readDetailMediaFileDataUrl(file) {
  return new Promise((resolve, reject) => {
    const r = new FileReader()
    r.onload = () => resolve(String(r.result || ''))
    r.onerror = () => reject(new Error('Không đọc được tệp.'))
    r.readAsDataURL(file)
  })
}

const toIsoDate = (d) => (d ? new Date(d).toISOString().slice(0, 10) : '')

function FullPageHeader({ backTo, backLabel, title, subtitle, badges, actions }) {
  const nav = useNavigate()
  return (
    <div className="card" style={{ marginBottom: 14 }}>
      <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap' }}>
        <div style={{ minWidth: 0, flex: '1 1 360px' }}>
          <button
            type="button"
            className="btn ghost xs"
            style={{ marginBottom: 8 }}
            onClick={() => nav(backTo)}
          >
            ← {backLabel}
          </button>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
            <h1 className="card-title" style={{ margin: 0, fontSize: 20 }}>{title}</h1>
            {badges}
          </div>
          {subtitle && <div className="muted" style={{ marginTop: 4, fontSize: 12.5 }}>{subtitle}</div>}
        </div>
        {actions && (
          <div className="row" style={{ gap: 8, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
            {actions}
          </div>
        )}
      </div>
    </div>
  )
}

export function CampaignCreatePage() {
  const nav = useNavigate()
  const [f, setF] = useState({
    name: '',
    code: '',
    channel: 'Omnichannel',
    description: '',
    fromDate: new Date().toISOString().slice(0, 10),
    toDate: new Date(Date.now() + 30 * 86400000).toISOString().slice(0, 10),
    loseWeight: 100,
    budgetCap: 50000000,
    estimatedGmv: 250000000,
    stackingGroup: 'DEFAULT',
    priority: 100
  })
  const [saving, setSaving] = useState(false)
  const [msg, setMsg] = useState(null)

  const up = (k, v) => setF((cur) => ({ ...cur, [k]: v }))

  const roiEst = useMemo(() => {
    const cap = Number(f.budgetCap || 0)
    const gmv = Number(f.estimatedGmv || 0)
    if (cap <= 0 || gmv <= 0) return { ratio: '—', pct: 0 }
    return { ratio: `${(gmv / cap).toFixed(1)}x`, pct: Math.round((cap / gmv) * 1000) / 10 }
  }, [f.budgetCap, f.estimatedGmv])

  const handleCreate = async (e) => {
    e?.preventDefault()
    if (!f.name.trim()) {
      setMsg({ ok: false, text: 'Vui lòng nhập tên chiến dịch khuyến mãi.' })
      return
    }
    setSaving(true)
    setMsg(null)
    try {
      const payload = {
        ...f,
        name: f.name.trim(),
        code: f.code.trim(),
        loseWeight: Number(f.loseWeight || 0),
        budgetCap: Number(f.budgetCap || 0),
        estimatedGmv: Number(f.estimatedGmv || 0),
        priority: Number(f.priority || 100)
      }
      const r = await api.createCampaign(payload)
      const createdId = r.data?.id
      let targetCode = payload.code
      if (!targetCode && createdId) {
        try {
          const detail = await api.campaign(createdId)
          targetCode = detail.data?.code || String(createdId)
        } catch {
          targetCode = String(createdId)
        }
      }
      nav(`/campaigns/${encodeURIComponent(targetCode || createdId || '')}`, { replace: true })
    } catch (err) {
      setMsg({ ok: false, text: err.message })
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={handleCreate}>
      <FullPageHeader
        backTo="/campaigns"
        backLabel="Danh sách Chiến dịch"
        title="Tạo Chiến dịch Khuyến mãi mới"
        subtitle="Thiết lập toàn diện cấu hình chiến dịch, trần ngân sách BudgetCap, nhóm xếp chồng NĐ 81 và mục tiêu GMV."
        badges={<Badge text="Nháp (Draft)" css="secondary" />}
        actions={
          <>
            <button type="button" className="btn ghost sm" onClick={() => nav('/campaigns')}>Hủy bỏ</button>
            <button type="submit" className="btn sm" disabled={saving}>
              <Icon name="plus" size={14} /> {saving ? 'Đang tạo...' : 'Tạo & Mở không gian chi tiết'}
            </button>
          </>
        }
      />

      <Flash msg={msg} />

      <div style={{ display: 'grid', gridTemplateColumns: 'minmax(0, 2fr) minmax(280px, 1fr)', gap: 14, alignItems: 'start' }}>
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">1. Thông tin chung &amp; Lịch triển khai</h2>
          </div>
          <div className="form-grid">
            <Field label="Tên chiến dịch *">
              <input
                required
                placeholder="VD: Siêu Sale Hè 2026 - Tri ân VIP"
                value={f.name}
                onChange={(e) => up('name', e.target.value)}
              />
            </Field>
            <Field label="Mã công khai (Code)">
              <input
                placeholder="Tự sinh nếu để trống (VD: SUMMER2026)"
                value={f.code}
                onChange={(e) => up('code', e.target.value.toUpperCase())}
              />
            </Field>
            <Field label="Kênh triển khai">
              <select value={f.channel} onChange={(e) => up('channel', e.target.value)}>
                {CHANNELS.map((ch) => <option key={ch} value={ch}>{ch}</option>)}
              </select>
            </Field>
            <Field label="Từ ngày *">
              <input type="date" value={f.fromDate} onChange={(e) => up('fromDate', e.target.value)} />
            </Field>
            <Field label="Đến ngày *">
              <input type="date" value={f.toDate} onChange={(e) => up('toDate', e.target.value)} />
            </Field>
            <Field label="Nhóm Stacking (NĐ 81)">
              <input value={f.stackingGroup} onChange={(e) => up('stackingGroup', e.target.value)} placeholder="DEFAULT / ORDER / SHIPPING" />
            </Field>
            <Field label="Độ ưu tiên (Priority)">
              <input type="number" min="1" value={f.priority} onChange={(e) => up('priority', e.target.value)} />
            </Field>
            <Field label="Trọng số 'không trúng' (Quay thưởng)">
              <input type="number" min="0" value={f.loseWeight} onChange={(e) => up('loseWeight', e.target.value)} />
            </Field>
          </div>

          <div className="section-h">2. Ngân sách &amp; Hiệu quả ROI mục tiêu</div>
          <div className="form-grid">
            <Field label="Trần ngân sách BudgetCap (đ · 0 = Không giới hạn)">
              <input type="number" min="0" value={f.budgetCap} onChange={(e) => up('budgetCap', e.target.value)} />
            </Field>
            <Field label="GMV mục tiêu dự kiến (đ)">
              <input type="number" min="0" value={f.estimatedGmv} onChange={(e) => up('estimatedGmv', e.target.value)} />
            </Field>
          </div>

          <div className="section-h">3. Thể lệ &amp; Điều kiện áp dụng</div>
          <Field label="Mô tả thể lệ chương trình">
            <textarea
              rows={4}
              placeholder="Ghi rõ điều kiện tham gia, phạm vi sản phẩm/SKU áp dụng, giới hạn voucher/khách hàng và quy định NĐ 81/2018..."
              value={f.description}
              onChange={(e) => up('description', e.target.value)}
            />
          </Field>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">Tóm tắt Kiểm soát Margin &amp; NĐ 81</h2>
          </div>
          <div className="dl" style={{ gridTemplateColumns: '1fr', marginBottom: 12 }}>
            <div className="dl-item">
              <span className="k">Trần ngân sách (Cap)</span>
              <span className="v tnum">{Number(f.budgetCap) > 0 ? fmtMoney(f.budgetCap) : 'Không giới hạn'}</span>
            </div>
            <div className="dl-item">
              <span className="k">GMV mục tiêu</span>
              <span className="v tnum">{fmtMoney(f.estimatedGmv)}</span>
            </div>
            <div className="dl-item">
              <span className="k">Hệ số ROI mục tiêu / Tỷ lệ chi KM</span>
              <span className="v tnum" style={{ color: roiEst.pct > 50 ? 'var(--err)' : 'var(--ok)' }}>
                {roiEst.ratio} ({roiEst.pct}% GMV)
              </span>
            </div>
            <div className="dl-item">
              <span className="k">Kênh &amp; Stacking</span>
              <span className="v">{f.channel} · Nhóm {f.stackingGroup || 'DEFAULT'}</span>
            </div>
          </div>
          <div style={{ fontSize: 12, color: 'var(--text-secondary)', lineHeight: 1.6, background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 8, padding: 10 }}>
            <strong>Lưu ý vận hành:</strong>
            <ul style={{ margin: '6px 0 0', paddingLeft: 18 }}>
              <li>Sau khi tạo, bạn sẽ vào thẳng không gian chi tiết 3 tab để khai báo <b>Cơ cấu giải thưởng/SKU</b>, <b>Phát hành lô Voucher</b>, <b>Anti-Fraud</b> và <b>Hồ sơ Sở Công Thương NĐ 81</b>.</li>
              <li>Tổng giá trị giải &ge; 100 triệu đ cần công bố Sở Công Thương trước ít nhất 7 ngày làm việc.</li>
              <li>Khấu trừ thuế TNCN 10% tự động cho phần giá trị giải thưởng vượt 10 triệu đ/lượt trúng.</li>
            </ul>
          </div>
        </div>
      </div>
    </form>
  )
}

export function CampaignDetailPage() {
  const { code } = useParams()
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const initialTab = searchParams.get('tab') || 'config'
  const [tab, setTab] = useState(['config', 'budget', 'legal'].includes(initialTab) ? initialTab : 'config')

  const [camp, setCamp] = useState(null)
  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)

  // Related datasets
  const [ledgers, setLedgers] = useState([])
  const [fraudRules, setFraudRules] = useState([])
  const [blockedLogs, setBlockedLogs] = useState([])
  const [filings, setFilings] = useState([])
  const [claims, setClaims] = useState([])
  const [vouchers, setVouchers] = useState([])
  const [flashSlots, setFlashSlots] = useState([])
  const [showAllLegal, setShowAllLegal] = useState(false)

  // Editable campaign form
  const [cfg, setCfg] = useState(null)
  const [rejectReason, setRejectReason] = useState('')

  // Prize & Voucher quick forms
  const [pf, setPf] = useState({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
  const [editPrizeId, setEditPrizeId] = useState(null)
  const [vf, setVf] = useState({ count: 5, prefix: '', discountValue: 100000, minOrderAmount: 300000, isStackable: true })

  // Quick Anti-Fraud rule form
  const [fraudForm, setFraudForm] = useState({ name: '', ruleType: 0, maxCount: 3, windowHours: 24, action: 'Block' })

  // Quick NĐ 81 Filing & PIT Claim forms
  const [filingForm, setFilingForm] = useState({
    filingNo: '',
    authorityName: 'Sở Công Thương TP.HCM',
    promoForm: 'Quay số may mắn >= 100Tr',
    totalPrizeValue: 100000000,
    maxDiscountPctApplied: 35,
    isConcentratedProgram: false,
    unclaimedPrizeValue: 0,
    filingStatus: 'Submitted'
  })
  const [claimForm, setClaimForm] = useState({
    customerName: '',
    phone: '',
    idCardNo: '',
    taxCode: '',
    prizeName: 'Giải Nhất 30Tr',
    prizeValue: 30000000
  })

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    setTimeout(() => setMsg((cur) => (cur?.text === text ? null : cur)), 5000)
  }, [])

  const changeTab = (nextTab) => {
    setTab(nextTab)
    setSearchParams({ tab: nextTab }, { replace: true })
  }

  const loadAll = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      let campId = null
      const decoded = decodeURIComponent(code || '').trim()
      try {
        const byCode = await api.campaignByCode(decoded)
        campId = byCode.data?.id
      } catch {
        if (/^\d+$/.test(decoded)) {
          campId = Number(decoded)
        } else {
          // Fallback search list by code
          const listRes = await api.campaigns({ q: decoded, page: 1, pageSize: 20 })
          const found = (listRes.data?.items || []).find((x) => String(x.code || '').toLowerCase() === decoded.toLowerCase())
          campId = found?.id || null
        }
      }

      if (!campId) {
        setLoadErr(`Không tìm thấy chiến dịch với mã "${decoded}".`)
        setCamp(null)
        return
      }

      const fullRes = await api.campaign(campId)
      const c = fullRes.data
      setCamp(c)
      setCfg({
        name: c.name || '',
        code: c.code || '',
        channel: c.channel || 'Omnichannel',
        description: c.description || '',
        fromDate: toIsoDate(c.fromDate),
        toDate: toIsoDate(c.toDate),
        loseWeight: c.loseWeight ?? 100,
        budgetCap: c.budgetCap ?? 0,
        estimatedGmv: c.estimatedGmv ?? 0,
        stackingGroup: c.stackingGroup || 'DEFAULT',
        priority: c.priority ?? 100
      })

      const [ledRes, frRes, blRes, filRes, clmRes, vouRes, fsRes] = await Promise.allSettled([
        api.budgetLedgers({ campaignId: c.id, page: 1, pageSize: 30 }),
        api.antiFraudRules({ page: 1, pageSize: 30 }),
        api.blockedEntries({ page: 1, pageSize: 30 }),
        api.tradeFilings({ page: 1, pageSize: 50 }),
        api.claims({ page: 1, pageSize: 50 }),
        api.vouchers({ campaignId: c.id, page: 1, pageSize: 20 }),
        api.flashSales()
      ])
      const unwrap = (r) => (r.status === 'fulfilled' ? r.value?.data : null)
      setLedgers(unwrap(ledRes)?.items || unwrap(ledRes) || [])
      setFraudRules(unwrap(frRes)?.items || unwrap(frRes) || [])
      setBlockedLogs(unwrap(blRes)?.items || unwrap(blRes) || [])
      setFilings(unwrap(filRes)?.items || unwrap(filRes) || [])
      setClaims(unwrap(clmRes)?.items || unwrap(clmRes) || [])
      setVouchers(unwrap(vouRes)?.items || unwrap(vouRes) || [])
      setFlashSlots((unwrap(fsRes)?.slots || []).filter((s) => !s.campaignId || s.campaignId === c.id))
    } catch (e) {
      setLoadErr(e.message || 'Không thể tải dữ liệu chiến dịch.')
    } finally {
      setLoading(false)
    }
  }, [code])

  useEffect(() => { loadAll() }, [loadAll])

  useVinaPageExport(
    camp
      ? {
          title: `Chiến dịch ${camp.code} — ${camp.name}`,
          onExportExcel: () => api.exportTableXlsx({
            title: `Cơ cấu giải thưởng & Ngân sách — ${camp.code}`,
            sheetName: 'ChienDichChiTiet',
            fileName: `MiniPromo-${camp.code}.xlsx`,
            columns: [
              { header: 'Hạng giải', key: 'tier', width: 16 },
              { header: 'Tên giải thưởng', key: 'name', width: 30 },
              { header: 'Giá trị (đ)', key: 'value', width: 16 },
              { header: 'Tổng suất', key: 'quantity', width: 12 },
              { header: 'Đã trao', key: 'awarded', width: 12 },
              { header: 'Còn lại', key: 'remaining', width: 12 },
              { header: 'Trọng số', key: 'weight', width: 12 }
            ],
            rows: camp.prizes || []
          }),
          onExportPdf: () => api.exportCampaignReportPdf(camp.id)
        }
      : null,
    [camp]
  )

  const act = async (fn, okMsg) => {
    try {
      const r = await fn()
      flash(true, okMsg || r.data?.msg || 'Thao tác thành công.')
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    }
  }

  const saveConfig = async () => {
    if (!cfg?.name?.trim()) {
      flash(false, 'Tên chiến dịch không được để trống.')
      return
    }
    await act(
      () => api.updateCampaign(camp.id, {
        ...cfg,
        loseWeight: Number(cfg.loseWeight || 0),
        budgetCap: Number(cfg.budgetCap || 0),
        estimatedGmv: Number(cfg.estimatedGmv || 0),
        priority: Number(cfg.priority || 100)
      }),
      `Đã lưu cấu hình chiến dịch ${camp.code}.`
    )
  }

  const savePrize = async () => {
    const payload = { ...pf, value: Number(pf.value), quantity: Number(pf.quantity), weight: Number(pf.weight) }
    await act(
      () => (editPrizeId ? api.updatePrize(editPrizeId, payload) : api.addPrize(camp.id, payload)),
      editPrizeId ? 'Đã cập nhật hạng giải thưởng.' : 'Đã thêm hạng giải thưởng mới.'
    )
    setPf({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 })
    setEditPrizeId(null)
  }

  const genVouchers = async () => {
    await act(
      () => api.generateVouchers(camp.id, {
        count: Number(vf.count),
        prefix: vf.prefix || camp.code,
        discountType: 0,
        discountValue: Number(vf.discountValue),
        minOrderAmount: Number(vf.minOrderAmount),
        isStackable: vf.isStackable
      }),
      `Đã phát hành ${vf.count} mã Voucher cho ${camp.code}.`
    )
  }

  const addFraudRule = async () => {
    if (!fraudForm.name.trim()) {
      flash(false, 'Vui lòng nhập tên quy tắc chống gian lận.')
      return
    }
    await act(
      () => api.createAntiFraudRule({
        ...fraudForm,
        campaignId: camp.id,
        ruleType: Number(fraudForm.ruleType),
        maxCount: Number(fraudForm.maxCount),
        windowHours: Number(fraudForm.windowHours),
        isActive: true
      }),
      'Đã tạo quy tắc Anti-Fraud mới.'
    )
    setFraudForm({ name: '', ruleType: 0, maxCount: 3, windowHours: 24, action: 'Block' })
  }

  const addFiling = async () => {
    if (!filingForm.filingNo.trim()) {
      flash(false, 'Cần số văn bản thông báo Sở Công Thương.')
      return
    }
    await act(
      () => api.upsertFiling({
        ...filingForm,
        campaignCode: camp.code,
        totalPrizeValue: Number(filingForm.totalPrizeValue),
        maxDiscountPctApplied: Number(filingForm.maxDiscountPctApplied),
        unclaimedPrizeValue: Number(filingForm.unclaimedPrizeValue)
      }),
      `Đã đăng ký hồ sơ NĐ 81 cho ${camp.code}.`
    )
    setFilingForm((cur) => ({ ...cur, filingNo: '' }))
  }

  const addClaim = async () => {
    if (!claimForm.customerName.trim()) {
      flash(false, 'Cần nhập tên khách hàng trúng thưởng.')
      return
    }
    await act(
      () => api.createClaim({
        ...claimForm,
        campaignCode: camp.code,
        prizeValue: Number(claimForm.prizeValue)
      }),
      'Đã lập hồ sơ trả thưởng & tự động tính thuế TNCN 10%.'
    )
    setClaimForm({ customerName: '', phone: '', idCardNo: '', taxCode: '', prizeName: 'Giải Nhất 30Tr', prizeValue: 30000000 })
  }

  if (loading && !camp) {
    return <div className="card muted">Đang tải không gian chi tiết chiến dịch {code}…</div>
  }

  if (loadErr || !camp) {
    return (
      <div className="card">
        <Flash msg={{ ok: false, text: loadErr || 'Không tìm thấy chiến dịch.' }} />
        <button type="button" className="btn sm" onClick={() => nav('/campaigns')}>← Quay lại danh sách Chiến dịch</button>
      </div>
    )
  }

  const stepIdx = camp.status === 0 ? 0 : camp.status === 3 ? 1 : (camp.status === 1 || camp.status === 4) ? 2 : 3
  const steps = ['Nháp', 'Chờ duyệt', camp.status === 4 ? 'Tạm dừng' : 'Đang chạy Live', 'Kết thúc']
  const burnPct = Math.min(100, Number(camp.burnRatePct || 0))
  const campFilings = showAllLegal ? filings : filings.filter((x) => String(x.campaignCode || '').toUpperCase() === String(camp.code || '').toUpperCase())
  const campClaims = showAllLegal ? claims : claims.filter((x) => String(x.campaignCode || '').toUpperCase() === String(camp.code || '').toUpperCase())
  const campLedgers = ledgers.filter((x) => !x.campaignId || x.campaignId === camp.id)

  return (
    <>
      <FullPageHeader
        backTo="/campaigns"
        backLabel="Danh sách Chiến dịch"
        title={`${camp.code} — ${camp.name}`}
        subtitle={`Kênh: ${camp.channel || 'Omnichannel'} · Hiệu lực: ${fmtDate(camp.fromDate)} → ${fmtDate(camp.toDate)} · Nhóm Stacking: ${camp.stackingGroup || 'DEFAULT'} (Priority ${camp.priority ?? 100})`}
        badges={
          <>
            <Badge text={camp.statusText} css={camp.statusCss} />
            {camp.live && <Badge text="LIVE" css="success" />}
            {camp.approvalText && <Badge text={`Duyệt: ${camp.approvalText}`} css="info" />}
          </>
        }
        actions={
          <>
            {(camp.status === 0 || camp.status === 4) && (
              <button type="button" className="btn warning sm" onClick={() => act(() => api.submitApproval(camp.id, { actor: 'Marketing Lead' }))}>
                Trình duyệt
              </button>
            )}
            {(camp.status === 0 || camp.status === 3 || camp.status === 4) && (
              <button type="button" className="btn success sm" onClick={() => act(() => api.approveCampaign(camp.id, { actor: 'CFO / Duyệt ngân sách' }))}>
                Phê duyệt &amp; Chạy Live
              </button>
            )}
            {camp.status === 3 && (
              <>
                <input
                  style={{ width: 160, height: 34, padding: '4px 8px', fontSize: 12 }}
                  placeholder="Lý do từ chối..."
                  value={rejectReason}
                  onChange={(e) => setRejectReason(e.target.value)}
                />
                <button type="button" className="btn danger sm" onClick={() => act(() => api.rejectCampaign(camp.id, { reason: rejectReason }))}>
                  Từ chối
                </button>
              </>
            )}
            {camp.status === 1 && (
              <button type="button" className="btn warning sm" onClick={() => act(() => api.pauseCampaign(camp.id, { reason: 'Tạm dừng kiểm tra vận hành' }))}>
                Tạm dừng
              </button>
            )}
            {(camp.status === 1 || camp.status === 4 || camp.status === 3) && (
              <button type="button" className="btn gray sm" onClick={() => act(() => api.endCampaign(camp.id))}>
                Kết thúc
              </button>
            )}
            <button type="button" className="btn ghost sm" onClick={() => api.exportCampaignReportPdf(camp.id).catch((e) => flash(false, e.message))}>
              <Icon name="pdf" size={14} /> PDF Quyết toán
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav(`/play/${encodeURIComponent(camp.code)}`)}>
              <Icon name="spark" size={14} /> Quay thử ngay
            </button>
          </>
        }
      />

      <Flash msg={msg} />
      {camp.pauseReason && <div className="flash err">Ghi chú tạm dừng: {camp.pauseReason}</div>}
      {camp.rejectReason && <div className="flash err">Lý do trả sửa: {camp.rejectReason}</div>}

      <div className="card" style={{ marginBottom: 14 }}>
        <div className="stepper" style={{ margin: '0 0 14px' }}>
          {steps.map((lbl, idx) => (
            <div key={lbl} className={`step-node ${stepIdx > idx ? 'done' : stepIdx === idx ? 'active' : ''}`}>
              <div className="step-dot">{stepIdx > idx ? '✓' : idx + 1}</div>
              <span className="step-label">{lbl}</span>
              {idx < steps.length - 1 && <div className="step-line" />}
            </div>
          ))}
        </div>

        <div style={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) auto', gap: 14, alignItems: 'center' }}>
          <div className="kpi-grid" style={{ marginBottom: 0 }}>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Lượt chơi / Trúng thưởng</span><div className="kpi-icon"><Icon name="spark" size={16} /></div></div>
              <div className="kpi-val tnum">{camp.plays ?? 0}</div>
              <div className="kpi-sub"><span>{camp.wins ?? 0} trúng · {camp.plays ? Math.round((camp.wins / camp.plays) * 100) : 0}% win rate</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Ngân sách đã chi / Trần</span><div className="kpi-icon"><Icon name="bar" size={16} /></div></div>
              <div className="kpi-val tnum" style={{ fontSize: 18, color: burnPct >= 100 ? 'var(--err)' : 'var(--brand)' }}>{fmtMoney(camp.budgetUsed)}</div>
              <div className="kpi-sub"><span>Cap: {camp.budgetCap > 0 ? fmtMoney(camp.budgetCap) : '∞'} · Burn {camp.burnRatePct ?? 0}%</span></div>
              {camp.budgetCap > 0 && (
                <div className="prog-track" style={{ marginTop: 6 }}>
                  <div className="prog-fill" style={{ width: `${burnPct}%`, background: burnPct >= 100 ? 'var(--err)' : burnPct >= 80 ? 'var(--warn)' : 'var(--ok)' }} />
                </div>
              )}
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">GMV mục tiêu</span><div className="kpi-icon"><Icon name="flag" size={16} /></div></div>
              <div className="kpi-val tnum" style={{ fontSize: 18 }}>{fmtMoney(camp.estimatedGmv)}</div>
              <div className="kpi-sub"><span>Giải: {fmtMoney(camp.valueAwarded)} · Voucher: {fmtMoney(camp.voucherRedeemedValue)}</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-top"><span className="kpi-label">Cơ cấu &amp; Pháp lý</span><div className="kpi-icon"><Icon name="award" size={16} /></div></div>
              <div className="kpi-val tnum">{(camp.prizes || []).length} giải</div>
              <div className="kpi-sub"><span>{vouchers.length} voucher · {filings.filter((x) => String(x.campaignCode || '').toUpperCase() === String(camp.code || '').toUpperCase()).length} hồ sơ NĐ81</span></div>
            </div>
          </div>

          <div style={{ textAlign: 'center', padding: 8, background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10 }}>
            <QrImg text={`${window.location.origin}/play/${encodeURIComponent(camp.code)}`} size={96} />
            <div className="muted mono" style={{ fontSize: 10.5, marginTop: 4 }}>QR Quay thưởng</div>
          </div>
        </div>
      </div>

      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'config' ? 'active' : ''}`} onClick={() => changeTab('config')}>
          1. Cấu hình &amp; Cơ cấu giải/SKU ({(camp.prizes || []).length})
        </button>
        <button type="button" className={`tab-btn ${tab === 'budget' ? 'active' : ''}`} onClick={() => changeTab('budget')}>
          2. Ngân sách &amp; Chống gian lận ({campLedgers.length} bút toán · {fraudRules.length} rule)
        </button>
        <button type="button" className={`tab-btn ${tab === 'legal' ? 'active' : ''}`} onClick={() => changeTab('legal')}>
          3. Hồ sơ NĐ 81 &amp; Trả thưởng PIT 10% ({campFilings.length} / {campClaims.length})
        </button>
      </div>

      {tab === 'config' && cfg && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Cấu hình Chiến dịch &amp; Tham số Stacking</h2>
              <button type="button" className="btn sm" onClick={saveConfig}>Lưu cấu hình</button>
            </div>
            <div className="form-grid">
              <Field label="Tên chiến dịch *"><input value={cfg.name} onChange={(e) => setCfg({ ...cfg, name: e.target.value })} /></Field>
              <Field label="Mã công khai"><input disabled value={cfg.code} /></Field>
              <Field label="Kênh triển khai">
                <select value={cfg.channel} onChange={(e) => setCfg({ ...cfg, channel: e.target.value })}>
                  {CHANNELS.map((ch) => <option key={ch} value={ch}>{ch}</option>)}
                </select>
              </Field>
              <Field label="Từ ngày"><input type="date" value={cfg.fromDate} onChange={(e) => setCfg({ ...cfg, fromDate: e.target.value })} /></Field>
              <Field label="Đến ngày"><input type="date" value={cfg.toDate} onChange={(e) => setCfg({ ...cfg, toDate: e.target.value })} /></Field>
              <Field label="Trần ngân sách (đ)"><input type="number" value={cfg.budgetCap} onChange={(e) => setCfg({ ...cfg, budgetCap: e.target.value })} /></Field>
              <Field label="GMV mục tiêu (đ)"><input type="number" value={cfg.estimatedGmv} onChange={(e) => setCfg({ ...cfg, estimatedGmv: e.target.value })} /></Field>
              <Field label="Trọng số 'không trúng'"><input type="number" value={cfg.loseWeight} onChange={(e) => setCfg({ ...cfg, loseWeight: e.target.value })} /></Field>
              <Field label="Nhóm Stacking"><input value={cfg.stackingGroup} onChange={(e) => setCfg({ ...cfg, stackingGroup: e.target.value })} /></Field>
              <Field label="Độ ưu tiên"><input type="number" value={cfg.priority} onChange={(e) => setCfg({ ...cfg, priority: e.target.value })} /></Field>
            </div>
            <div style={{ marginTop: 10 }}>
              <Field label="Mô tả thể lệ"><textarea rows={2} value={cfg.description} onChange={(e) => setCfg({ ...cfg, description: e.target.value })} /></Field>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Cơ cấu Giải thưởng ({(camp.prizes || []).length} hạng giải)</h2>
            </div>
            <div className="table-wrap" style={{ marginBottom: 14 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr><th>Hạng</th><th>Tên giải thưởng</th><th className="right">Giá trị</th><th className="right">Đã trao</th><th className="right">Còn / Tổng</th><th className="right">Trọng số</th><th className="right">Thao tác</th></tr>
                </thead>
                <tbody>
                  {(camp.prizes || []).map((p) => (
                    <tr key={p.id}>
                      <td>{p.tier || '—'}</td>
                      <td><strong>{p.name}</strong></td>
                      <td className="right tnum">{fmtMoney(p.value)}</td>
                      <td className="right tnum">{p.awarded}</td>
                      <td className="right tnum"><strong>{p.remaining}</strong> / {p.quantity}</td>
                      <td className="right tnum">{p.weight}</td>
                      <td className="right">
                        <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                          <button type="button" className="btn ghost xs" onClick={() => { setEditPrizeId(p.id); setPf({ name: p.name, tier: p.tier || '', value: p.value, quantity: p.quantity, weight: p.weight }) }}><Icon name="edit" size={12} /></button>
                          {p.awarded === 0 && (
                            <button type="button" className="btn gray xs" onClick={() => act(() => api.deletePrize(p.id), 'Đã xóa hạng giải.')}><Icon name="trash" size={12} /></button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                  {(camp.prizes || []).length === 0 && (
                    <tr><td colSpan={7} className="muted center" style={{ padding: 18 }}>Chưa khai báo hạng giải nào.</td></tr>
                  )}
                </tbody>
              </table>
            </div>

            {camp.status !== 2 && (
              <div style={{ background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10, padding: 12 }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                  <strong>{editPrizeId ? 'Cập nhật hạng giải đang chọn' : 'Thêm hạng giải mới'}</strong>
                  {editPrizeId && <button type="button" className="btn gray xs" onClick={() => { setEditPrizeId(null); setPf({ name: '', tier: '', value: 200000, quantity: 10, weight: 10 }) }}>Hủy sửa</button>}
                </div>
                <div className="form-grid">
                  <Field label="Hạng giải"><input placeholder="VD: Giải Đặc biệt" value={pf.tier} onChange={(e) => setPf({ ...pf, tier: e.target.value })} /></Field>
                  <Field label="Tên giải thưởng *"><input placeholder="VD: Voucher 1.000.000đ" value={pf.name} onChange={(e) => setPf({ ...pf, name: e.target.value })} /></Field>
                  <Field label="Giá trị (đ)"><input type="number" value={pf.value} onChange={(e) => setPf({ ...pf, value: e.target.value })} /></Field>
                  <Field label="Số suất"><input type="number" min="1" value={pf.quantity} onChange={(e) => setPf({ ...pf, quantity: e.target.value })} /></Field>
                  <Field label="Trọng số"><input type="number" min="1" value={pf.weight} onChange={(e) => setPf({ ...pf, weight: e.target.value })} /></Field>
                </div>
                <div style={{ marginTop: 10 }}>
                  <button type="button" className="btn sm" disabled={!pf.name.trim()} onClick={savePrize}>
                    {editPrizeId ? 'Lưu cập nhật giải' : '+ Thêm hạng giải'}
                  </button>
                </div>
              </div>
            )}
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(360px, 1fr))', gap: 14 }}>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">Phát hành nhanh Lô Voucher ({vouchers.length} mã hiện có)</h2>
                <button type="button" className="btn ghost xs" onClick={() => nav('/vouchers')}>Mở kho Voucher ›</button>
              </div>
              <div className="form-grid">
                <Field label="Số lượng mã"><input type="number" min="1" max="500" value={vf.count} onChange={(e) => setVf({ ...vf, count: e.target.value })} /></Field>
                <Field label="Tiền tố mã"><input placeholder={camp.code} value={vf.prefix} onChange={(e) => setVf({ ...vf, prefix: e.target.value })} /></Field>
                <Field label="Mệnh giá giảm (đ)"><input type="number" min="1000" value={vf.discountValue} onChange={(e) => setVf({ ...vf, discountValue: e.target.value })} /></Field>
                <Field label="Đơn tối thiểu (đ)"><input type="number" min="0" value={vf.minOrderAmount} onChange={(e) => setVf({ ...vf, minOrderAmount: e.target.value })} /></Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                  <input type="checkbox" checked={vf.isStackable} onChange={(e) => setVf({ ...vf, isStackable: e.target.checked })} />
                  <span>Cho phép cộng dồn (Stackable)</span>
                </label>
                <button type="button" className="btn sm" onClick={genVouchers}><Icon name="ticket" size={14} /> Phát hành lô Voucher</button>
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">Khung giờ Flash Sale / SKU liên kết ({flashSlots.length})</h2>
                <button type="button" className="btn ghost xs" onClick={() => nav('/flash-sales')}>Tất cả Flash Sale ›</button>
              </div>
              <div className="table-wrap">
                <table data-no-row-detail="true">
                  <thead><tr><th>Mã khung giờ</th><th>Tên khung giờ</th><th className="right">Số SKU</th><th>Trạng thái</th></tr></thead>
                  <tbody>
                    {flashSlots.map((sl) => (
                      <tr key={sl.id} className="clickable" onClick={() => nav(`/flash-sales/${encodeURIComponent(sl.slotCode)}`)}>
                        <td className="mono"><strong>{sl.slotCode}</strong></td>
                        <td>{sl.slotName}</td>
                        <td className="right tnum">{(sl.items || []).length}</td>
                        <td><Badge text={sl.status || 'Active'} css="success" /></td>
                      </tr>
                    ))}
                    {flashSlots.length === 0 && <tr><td colSpan={4} className="muted center">Chưa gắn khung giờ Flash Sale nào.</td></tr>}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        </>
      )}

      {tab === 'budget' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Sổ cái Ngân sách &amp; Theo dõi Burn-Rate ({campLedgers.length} bút toán)</h2>
              <button type="button" className="btn ghost sm" onClick={() => api.exportBudgetLedgersXlsx().catch((e) => flash(false, e.message))}>
                <Icon name="excel" size={14} /> Xuất Sổ cái (.xlsx)
              </button>
            </div>
            <div className="dl">
              <div className="dl-item"><span className="k">Trần ngân sách (BudgetCap)</span><span className="v tnum">{camp.budgetCap > 0 ? fmtMoney(camp.budgetCap) : 'Không giới hạn'}</span></div>
              <div className="dl-item"><span className="k">Đã chi Giải thưởng</span><span className="v tnum">{fmtMoney(camp.valueAwarded)}</span></div>
              <div className="dl-item"><span className="k">Đã chi Voucher đổi</span><span className="v tnum">{fmtMoney(camp.voucherRedeemedValue)}</span></div>
              <div className="dl-item"><span className="k">Còn lại khả dụng</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{camp.budgetCap > 0 ? fmtMoney(Math.max(0, camp.budgetCap - camp.budgetUsed)) : '∞'}</span></div>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead><tr><th>Thời gian</th><th>Loại bút toán</th><th>Mã chứng từ / Ref</th><th className="right">Số tiền (đ)</th><th>Ghi chú</th></tr></thead>
                <tbody>
                  {campLedgers.slice(0, 20).map((lg, i) => (
                    <tr key={lg.id || i}>
                      <td className="tnum muted">{fmtDateTime(lg.createdAt || lg.postedAt)}</td>
                      <td><Badge text={lg.entryType || lg.type || 'Burn'} css="primary" /></td>
                      <td className="mono">{lg.referenceNo || lg.orderRef || lg.code || '—'}</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(lg.amount ?? lg.deltaAmount)}</td>
                      <td className="muted">{lg.note || lg.description || '—'}</td>
                    </tr>
                  ))}
                  {campLedgers.length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 16 }}>Chưa phát sinh bút toán sổ cái cho chiến dịch này.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Quy tắc Chống gian lận (Anti-Fraud) &amp; Nhật ký chặn ({fraudRules.length} quy tắc · {blockedLogs.length} lượt chặn)</h2>
              <button type="button" className="btn ghost xs" onClick={() => nav('/anti-fraud')}>Mở trung tâm Anti-Fraud ›</button>
            </div>
            <div className="table-wrap" style={{ marginBottom: 14 }}>
              <table data-no-row-detail="true">
                <thead><tr><th>Quy tắc</th><th>Loại kiểm soát</th><th className="right">Ngưỡng tối đa</th><th className="right">Cửa sổ (giờ)</th><th>Hành động</th><th>Trạng thái</th></tr></thead>
                <tbody>
                  {fraudRules.map((r) => (
                    <tr key={r.id}>
                      <td><strong>{r.name}</strong></td>
                      <td>{FRAUD_TYPES.find((ft) => ft.value === r.ruleType)?.label || r.ruleType}</td>
                      <td className="right tnum">{r.maxCount}</td>
                      <td className="right tnum">{r.windowHours}h</td>
                      <td><Badge text={r.action || 'Block'} css="warning" /></td>
                      <td><Badge text={r.isActive ? 'Đang bật' : 'Tắt'} css={r.isActive ? 'success' : 'secondary'} /></td>
                    </tr>
                  ))}
                  {fraudRules.length === 0 && <tr><td colSpan={6} className="muted center">Chưa cấu hình quy tắc Anti-Fraud.</td></tr>}
                </tbody>
              </table>
            </div>

            <div style={{ background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10, padding: 12, marginBottom: 14 }}>
              <div style={{ fontWeight: 700, marginBottom: 8 }}>Thêm nhanh Quy tắc Anti-Fraud cho {camp.code}</div>
              <div className="form-grid">
                <Field label="Tên quy tắc *"><input placeholder="VD: Giới hạn 2 lượt/SĐT/24h" value={fraudForm.name} onChange={(e) => setFraudForm({ ...fraudForm, name: e.target.value })} /></Field>
                <Field label="Loại kiểm soát">
                  <select value={fraudForm.ruleType} onChange={(e) => setFraudForm({ ...fraudForm, ruleType: Number(e.target.value) })}>
                    {FRAUD_TYPES.map((ft) => <option key={ft.value} value={ft.value}>{ft.label}</option>)}
                  </select>
                </Field>
                <Field label="Ngưỡng tối đa"><input type="number" min="1" value={fraudForm.maxCount} onChange={(e) => setFraudForm({ ...fraudForm, maxCount: e.target.value })} /></Field>
                <Field label="Khung giờ (giờ)"><input type="number" min="1" value={fraudForm.windowHours} onChange={(e) => setFraudForm({ ...fraudForm, windowHours: e.target.value })} /></Field>
              </div>
              <div style={{ marginTop: 10 }}>
                <button type="button" className="btn sm" onClick={addFraudRule}><Icon name="shield" size={14} /> Thêm quy tắc Anti-Fraud</button>
              </div>
            </div>

            {blockedLogs.length > 0 && (
              <>
                <div className="section-h">Nhật ký chặn gian lận gần đây</div>
                <div className="table-wrap">
                  <table data-no-row-detail="true">
                    <thead><tr><th>Thời gian</th><th>SĐT / Thiết bị</th><th>IP</th><th>Lý do chặn</th></tr></thead>
                    <tbody>
                      {blockedLogs.slice(0, 10).map((b, idx) => (
                        <tr key={b.id || idx}>
                          <td className="tnum muted">{fmtDateTime(b.createdAt || b.blockedAt)}</td>
                          <td className="mono">{b.phone || b.deviceFingerprint || '—'}</td>
                          <td className="mono">{b.ipAddress || '—'}</td>
                          <td><Badge text={b.reason || 'Vượt ngưỡng'} css="danger" /></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </div>
        </>
      )}

      {tab === 'legal' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Hồ sơ Công bố Sở Công Thương NĐ 81/2018 &amp; NĐ 128/2024 ({campFilings.length})</h2>
              <div className="row" style={{ gap: 8 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer', fontSize: 12.5 }}>
                  <input type="checkbox" checked={showAllLegal} onChange={(e) => setShowAllLegal(e.target.checked)} />
                  <span>Hiện toàn bộ tenant</span>
                </label>
                <button type="button" className="btn ghost xs" onClick={() => nav('/legal-claims')}>Mở trang NĐ 81 ›</button>
              </div>
            </div>
            <div className="table-wrap" style={{ marginBottom: 14 }}>
              <table data-no-row-detail="true">
                <thead><tr><th>Số văn bản</th><th>Chiến dịch</th><th>Cơ quan</th><th>Hình thức</th><th className="right">Tổng giải</th><th className="right">Trần % giảm</th><th className="right">Nộp NSNN 50%</th><th>Trạng thái</th></tr></thead>
                <tbody>
                  {campFilings.map((f) => (
                    <tr key={f.id}>
                      <td className="mono"><strong>{f.filingNo}</strong></td>
                      <td className="mono">{f.campaignCode}</td>
                      <td>{f.authorityName}</td>
                      <td>{f.promoForm}</td>
                      <td className="right tnum">{fmtMoney(f.totalPrizeValue)}</td>
                      <td className="right tnum"><Badge text={`${f.maxDiscountPctApplied}%`} css={f.maxDiscountPctApplied > 50 && f.isConcentratedProgram ? 'warning' : 'primary'} /></td>
                      <td className="right tnum" style={{ color: f.stateDutyPayable50Pct > 0 ? 'var(--err)' : 'inherit', fontWeight: 700 }}>{fmtMoney(f.stateDutyPayable50Pct)}</td>
                      <td><Badge text={f.filingStatus} css={f.filingStatus === 'ApprovedGov' ? 'success' : 'info'} /></td>
                    </tr>
                  ))}
                  {campFilings.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 14 }}>Chưa có hồ sơ NĐ 81 gắn với mã {camp.code}.</td></tr>}
                </tbody>
              </table>
            </div>

            <div style={{ background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10, padding: 12 }}>
              <div style={{ fontWeight: 700, marginBottom: 8 }}>Đăng ký nhanh Hồ sơ Sở Công Thương cho {camp.code}</div>
              <div className="form-grid">
                <Field label="Số văn bản *"><input placeholder="VD: 81/SCT-2026-108" value={filingForm.filingNo} onChange={(e) => setFilingForm({ ...filingForm, filingNo: e.target.value })} /></Field>
                <Field label="Cơ quan tiếp nhận"><input value={filingForm.authorityName} onChange={(e) => setFilingForm({ ...filingForm, authorityName: e.target.value })} /></Field>
                <Field label="Tổng giá trị giải (đ)"><input type="number" value={filingForm.totalPrizeValue} onChange={(e) => setFilingForm({ ...filingForm, totalPrizeValue: e.target.value })} /></Field>
                <Field label="Trần % giảm giá"><input type="number" max="100" value={filingForm.maxDiscountPctApplied} onChange={(e) => setFilingForm({ ...filingForm, maxDiscountPctApplied: e.target.value })} /></Field>
                <Field label="Giải tồn 45 ngày (đ)"><input type="number" value={filingForm.unclaimedPrizeValue} onChange={(e) => setFilingForm({ ...filingForm, unclaimedPrizeValue: e.target.value })} /></Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                  <input type="checkbox" checked={filingForm.isConcentratedProgram} onChange={(e) => setFilingForm({ ...filingForm, isConcentratedProgram: e.target.checked })} />
                  <span>Khuyến mãi tập trung NĐ 128/2024 (cho phép vượt 50%)</span>
                </label>
                <button type="button" className="btn sm" onClick={addFiling}><Icon name="plus" size={14} /> Lưu Hồ sơ NĐ 81</button>
              </div>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Trả thưởng &amp; Khấu trừ Thuế TNCN 10% (Phần vượt 10 triệu đ) ({campClaims.length})</h2>
            </div>
            <div className="table-wrap" style={{ marginBottom: 14 }}>
              <table data-no-row-detail="true">
                <thead><tr><th>Khách trúng</th><th>CCCD / MST</th><th>Giải thưởng</th><th className="right">Giá trị giải</th><th className="right">Thuế TNCN 10%</th><th className="right">Thực nhận</th><th>Trạng thái</th><th className="right">Xử lý</th></tr></thead>
                <tbody>
                  {campClaims.map((cl) => (
                    <tr key={cl.id}>
                      <td><strong>{cl.customerName}</strong><div className="muted mono">{cl.phone} · {cl.campaignCode}</div></td>
                      <td className="mono">{cl.idCardNo || '—'}<div className="muted">MST: {cl.taxCode || '—'}</div></td>
                      <td>{cl.prizeName}</td>
                      <td className="right tnum">{fmtMoney(cl.prizeValue)}</td>
                      <td className="right tnum" style={{ color: cl.pitTaxAmount > 0 ? 'var(--err)' : 'inherit', fontWeight: 700 }}>{fmtMoney(cl.pitTaxAmount)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(cl.netPrizeValue)}</td>
                      <td><Badge text={cl.deliveryStatus} css={cl.deliveryStatus === 'Delivered' ? 'success' : 'warning'} /></td>
                      <td className="right">
                        {cl.deliveryStatus !== 'Delivered' ? (
                          <button
                            type="button"
                            className="btn success xs"
                            onClick={() => act(() => api.withholdTax(cl.id, { markDelivered: true, trackingCode: 'VTP-' + cl.id }), `Đã khấu trừ thuế TNCN 10% & giao giải cho ${cl.customerName}.`)}
                          >
                            Khấu trừ 10% &amp; Giao
                          </button>
                        ) : (
                          <span className="muted">{fmtDate(cl.deliveredAt)}</span>
                        )}
                      </td>
                    </tr>
                  ))}
                  {campClaims.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 14 }}>Chưa có hồ sơ trả thưởng PIT 10% cho chiến dịch {camp.code}.</td></tr>}
                </tbody>
              </table>
            </div>

            <div style={{ background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10, padding: 12 }}>
              <div style={{ fontWeight: 700, marginBottom: 8 }}>Lập Hồ sơ Trả thưởng &amp; Tính Thuế TNCN 10% cho {camp.code}</div>
              <div className="form-grid">
                <Field label="Khách hàng trúng giải *"><input placeholder="Nguyễn Văn A" value={claimForm.customerName} onChange={(e) => setClaimForm({ ...claimForm, customerName: e.target.value })} /></Field>
                <Field label="SĐT"><input placeholder="0909123456" value={claimForm.phone} onChange={(e) => setClaimForm({ ...claimForm, phone: e.target.value })} /></Field>
                <Field label="CCCD"><input value={claimForm.idCardNo} onChange={(e) => setClaimForm({ ...claimForm, idCardNo: e.target.value })} /></Field>
                <Field label="Mã số thuế"><input value={claimForm.taxCode} onChange={(e) => setClaimForm({ ...claimForm, taxCode: e.target.value })} /></Field>
                <Field label="Tên giải thưởng"><input value={claimForm.prizeName} onChange={(e) => setClaimForm({ ...claimForm, prizeName: e.target.value })} /></Field>
                <Field label="Giá trị giải (đ)"><input type="number" value={claimForm.prizeValue} onChange={(e) => setClaimForm({ ...claimForm, prizeValue: e.target.value })} /></Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
                <span className="muted">
                  Thuế TNCN dự kiến (10% phần vượt 10Tr): <strong style={{ color: 'var(--err)' }}>{fmtMoney(Math.max(0, (Number(claimForm.prizeValue || 0) - 10000000) * 0.1))}</strong>
                </span>
                <button type="button" className="btn sm" onClick={addClaim}><Icon name="plus" size={14} /> Tạo &amp; Tính thuế TNCN</button>
              </div>
            </div>
          </div>
        </>
      )}
    </>
  )
}

export function FlashSaleDetailPage() {
  const { slotCode } = useParams()
  const nav = useNavigate()
  const [fsData, setFsData] = useState({ slots: [], reservations: [] })
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)
  const [showAddSku, setShowAddSku] = useState(false)
  const [skuForm, setSkuForm] = useState({ skuCode: '', skuName: '', originalPrice: 1200000, flashPrice: 890000, allocatedQuota: 30 })
  const [reserveTarget, setReserveTarget] = useState(null)
  const [reserveForm, setReserveForm] = useState({ qty: 1, customerPhone: '0909123456' })

  const load = useCallback(async () => {
    setLoading(true)
    try {
      const r = await api.flashSales()
      setFsData(r.data || { slots: [], reservations: [] })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { load() }, [load])

  const decoded = decodeURIComponent(slotCode || '').trim()
  const slot = useMemo(
    () => (fsData.slots || []).find((s) => String(s.slotCode || '').toLowerCase() === decoded.toLowerCase()),
    [fsData.slots, decoded]
  )

  const items = slot?.items || []
  const skuSet = useMemo(() => new Set(items.map((i) => String(i.skuCode || '').toUpperCase())), [items])
  const slotReservations = useMemo(
    () => (fsData.reservations || []).filter((r) => skuSet.size === 0 || skuSet.has(String(r.skuCode || '').toUpperCase())),
    [fsData.reservations, skuSet]
  )

  const totals = useMemo(() => ({
    quota: items.reduce((a, x) => a + Number(x.allocatedQuota || 0), 0),
    sold: items.reduce((a, x) => a + Number(x.soldQty || 0), 0),
    reserved: items.reduce((a, x) => a + Number(x.reservedQty || 0), 0),
    remaining: items.reduce((a, x) => a + Number(x.remainingQty || 0), 0)
  }), [items])

  useVinaPageExport(
    slot
      ? {
          title: `Flash Sale ${slot.slotCode} — ${slot.slotName}`,
          onExportExcel: () => api.exportTableXlsx({
            title: `Phân bổ SKU Flash Sale ${slot.slotCode}`,
            sheetName: 'FlashSaleSlot',
            fileName: `MiniPromo-FlashSale-${slot.slotCode}.xlsx`,
            columns: [
              { header: 'SKU', key: 'skuCode', width: 16 },
              { header: 'Sản phẩm', key: 'skuName', width: 30 },
              { header: 'Giá gốc (đ)', key: 'originalPrice', width: 16 },
              { header: 'Giá Flash (đ)', key: 'flashPrice', width: 16 },
              { header: 'Quota', key: 'allocatedQuota', width: 12 },
              { header: 'Đã bán', key: 'soldQty', width: 12 },
              { header: 'Đang Lock', key: 'reservedQty', width: 12 },
              { header: 'Còn lại', key: 'remainingQty', width: 12 }
            ],
            rows: items
          }),
          onExportPdf: () => api.exportFlashSalesPdf()
        }
      : null,
    [slot, items]
  )

  const act = async (fn, okText) => {
    try {
      await fn()
      setMsg({ ok: true, text: okText })
      await load()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  if (loading && !slot) return <div className="card muted">Đang tải khung giờ Flash Sale {decoded}…</div>
  if (!slot) {
    return (
      <div className="card">
        <Flash msg={{ ok: false, text: `Không tìm thấy khung giờ Flash Sale "${decoded}".` }} />
        <button type="button" className="btn sm" onClick={() => nav('/flash-sales')}>← Quay lại Flash Sale &amp; Combo</button>
      </div>
    )
  }

  return (
    <>
      <FullPageHeader
        backTo="/flash-sales?tab=flash"
        backLabel="Flash Sale, Combo & Serial"
        title={`Khung giờ ${slot.slotCode} — ${slot.slotName}`}
        subtitle={`Thời gian: ${fmtDateTime(slot.startAt)} → ${fmtDateTime(slot.endAt)} · Giới hạn: ${slot.maxOrderQtyPerUser || 2} sản phẩm/khách`}
        badges={<Badge text={slot.status || 'Active'} css="success" />}
        actions={
          <button type="button" className="btn sm" onClick={() => setShowAddSku((v) => !v)}>
            <Icon name="plus" size={14} /> {showAddSku ? 'Đóng form SKU' : 'Thêm SKU vào khung giờ'}
          </button>
        }
      />

      <Flash msg={msg} />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Số SKU trong khung giờ</span><div className="kpi-icon"><Icon name="spark" size={16} /></div></div>
          <div className="kpi-val tnum">{items.length}</div>
          <div className="kpi-sub"><span>Tổng Quota: {totals.quota} suất</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Đã bán (Committed)</span><div className="kpi-icon"><Icon name="award" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{totals.sold}</div>
          <div className="kpi-sub"><span>Tỷ lệ tiêu thụ: {totals.quota > 0 ? Math.round((totals.sold / totals.quota) * 100) : 0}%</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Đang giữ chỗ TTL (15p)</span><div className="kpi-icon"><Icon name="shield" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: 'var(--warn)' }}>{totals.reserved}</div>
          <div className="kpi-sub"><span>Chống oversell đồng thời</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tồn khả dụng còn lại</span><div className="kpi-icon"><Icon name="cart" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: totals.remaining <= 5 ? 'var(--err)' : 'var(--brand)' }}>{totals.remaining}</div>
          <div className="kpi-sub"><span>{slotReservations.length} phiếu reservation liên quan</span></div>
        </div>
      </div>

      {showAddSku && (
        <div className="card" style={{ background: 'var(--surface-subtle)' }}>
          <div className="card-header"><h2 className="card-title">Bổ sung SKU vào khung giờ {slot.slotCode}</h2></div>
          <div className="form-grid">
            <Field label="Mã SKU *"><input placeholder="VD: SKU-AIRPODS-PRO" value={skuForm.skuCode} onChange={(e) => setSkuForm({ ...skuForm, skuCode: e.target.value.toUpperCase() })} /></Field>
            <Field label="Tên sản phẩm *"><input placeholder="VD: Tai nghe chống ồn Pro" value={skuForm.skuName} onChange={(e) => setSkuForm({ ...skuForm, skuName: e.target.value })} /></Field>
            <Field label="Giá gốc (đ)"><input type="number" value={skuForm.originalPrice} onChange={(e) => setSkuForm({ ...skuForm, originalPrice: e.target.value })} /></Field>
            <Field label="Giá Flash Sale (đ)"><input type="number" value={skuForm.flashPrice} onChange={(e) => setSkuForm({ ...skuForm, flashPrice: e.target.value })} /></Field>
            <Field label="Quota phân bổ"><input type="number" min="1" value={skuForm.allocatedQuota} onChange={(e) => setSkuForm({ ...skuForm, allocatedQuota: e.target.value })} /></Field>
            <Field label="Ảnh SKU (URL hoặc tệp)">
              <input placeholder="https://... hoặc data:image/..." value={skuForm.imageUrl || ''} onChange={(e) => setSkuForm({ ...skuForm, imageUrl: e.target.value })} />
              <input type="file" accept="image/*" style={{ marginTop: 4 }} onChange={async (e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) setSkuForm({ ...skuForm, imageUrl: await readDetailMediaFileDataUrl(f) }) }} />
            </Field>
            <Field label="Video KM (URL hoặc MP4/WebM)">
              <input placeholder="URL video..." value={skuForm.videoUrl || ''} onChange={(e) => setSkuForm({ ...skuForm, videoUrl: e.target.value })} />
              <input type="file" accept="video/mp4,video/webm,video/*" style={{ marginTop: 4 }} onChange={async (e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) setSkuForm({ ...skuForm, videoUrl: await readDetailMediaFileDataUrl(f) }) }} />
            </Field>
            <Field label="Thể lệ PDF (URL hoặc tệp PDF)">
              <input placeholder="URL PDF..." value={skuForm.pdfUrl || ''} onChange={(e) => setSkuForm({ ...skuForm, pdfUrl: e.target.value })} />
              <input type="file" accept="application/pdf,.pdf" style={{ marginTop: 4 }} onChange={async (e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) setSkuForm({ ...skuForm, pdfUrl: await readDetailMediaFileDataUrl(f) }) }} />
            </Field>
          </div>
          <div className="row" style={{ marginTop: 10, gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
            <img src={splitMediaUrls(skuForm.imageUrl || '')[0] || buildFlashSkuSvgDataUrl(skuForm.skuCode || 'SKU', skuForm.skuName || 'Flash Sale')} alt={skuForm.skuName || 'SKU'} style={{ width: 96, height: 60, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)' }} />
            <video controls preload="metadata" src={skuForm.videoUrl || undefined} poster={splitMediaUrls(skuForm.imageUrl || '')[0] || buildFlashSkuSvgDataUrl(skuForm.skuCode || 'SKU', skuForm.skuName || 'Flash Sale')} style={{ width: 180, maxHeight: 72, borderRadius: 8, background: '#0f172a' }} />
            {skuForm.pdfUrl && <a href={skuForm.pdfUrl} target="_blank" rel="noreferrer" className="btn ghost xs">Xem PDF thể lệ ↗</a>}
          </div>
          <div className="row" style={{ marginTop: 10, gap: 8 }}>
            <button
              type="button"
              className="btn sm"
              disabled={!skuForm.skuCode.trim() || !skuForm.skuName.trim()}
              onClick={async () => {
                await act(() => api.addFlashSaleItem(slot.id, {
                  ...skuForm,
                  originalPrice: Number(skuForm.originalPrice),
                  flashPrice: Number(skuForm.flashPrice),
                  allocatedQuota: Number(skuForm.allocatedQuota)
                }), `Đã thêm SKU ${skuForm.skuCode} vào khung giờ ${slot.slotCode}.`)
                setSkuForm({ skuCode: '', skuName: '', originalPrice: 1200000, flashPrice: 890000, allocatedQuota: 30 })
                setShowAddSku(false)
              }}
            >
              Lưu SKU Flash Sale
            </button>
            <button type="button" className="btn ghost sm" onClick={() => setShowAddSku(false)}>Hủy</button>
          </div>
        </div>
      )}

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách SKU &amp; Phân bổ Quota ({items.length})</h2>
        </div>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr><th>SKU</th><th>Sản phẩm</th><th className="right">Giá gốc</th><th className="right">Giá Flash</th><th className="right">Giảm %</th><th className="right">Quota</th><th className="right">Đã bán</th><th className="right">Lock TTL</th><th className="right">Còn lại</th><th className="right">Thao tác</th></tr>
            </thead>
            <tbody>
              {items.map((it) => {
                const discPct = it.originalPrice > 0 ? Math.round(((it.originalPrice - it.flashPrice) / it.originalPrice) * 100) : 0
                return (
                  <tr key={it.id}>
                    <td className="mono"><strong>{it.skuCode}</strong></td>
                    <td>
                      <div className="row" style={{ gap: 8, alignItems: 'center' }}>
                        <img
                          src={splitMediaUrls(it.imageUrl || '')[0] || buildFlashSkuSvgDataUrl(it.skuCode, it.skuName)}
                          alt={it.skuName}
                          style={{ width: 42, height: 28, objectFit: 'cover', borderRadius: 6, border: '1px solid var(--border)', flexShrink: 0 }}
                          onError={e => {
                            const fb = buildFlashSkuSvgDataUrl(it.skuCode, it.skuName)
                            if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                          }}
                        />
                        <span>{it.skuName}</span>
                      </div>
                    </td>
                    <td className="right tnum muted">{fmtMoney(it.originalPrice)}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(it.flashPrice)}</td>
                    <td className="right tnum"><Badge text={`-${discPct}%`} css={discPct > 50 ? 'warning' : 'success'} /></td>
                    <td className="right tnum">{it.allocatedQuota}</td>
                    <td className="right tnum">{it.soldQty}</td>
                    <td className="right tnum">{it.reservedQty}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: it.remainingQty <= 5 ? 'var(--err)' : 'var(--ok)' }}>{it.remainingQty}</td>
                    <td className="right">
                      <button
                        type="button"
                        className="btn sm"
                        disabled={it.remainingQty <= 0}
                        onClick={() => setReserveTarget(it)}
                      >
                        Giữ chỗ TTL
                      </button>
                    </td>
                  </tr>
                )
              })}
              {items.length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 16 }}>Khung giờ chưa có SKU nào.</td></tr>}
            </tbody>
          </table>
        </div>

        {reserveTarget && (
          <div style={{ marginTop: 14, padding: 12, borderRadius: 10, background: 'var(--brand-soft)', border: '1px solid var(--brand-border)' }}>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
              <strong>Khóa giữ chỗ Checkout 15 phút TTL — {reserveTarget.skuCode} ({reserveTarget.skuName})</strong>
              <button type="button" className="btn gray xs" onClick={() => setReserveTarget(null)}>Đóng</button>
            </div>
            <div className="form-grid">
              <Field label="Số lượng giữ chỗ"><input type="number" min="1" max={Math.min(5, reserveTarget.remainingQty || 1)} value={reserveForm.qty} onChange={(e) => setReserveForm({ ...reserveForm, qty: Number(e.target.value) })} /></Field>
              <Field label="SĐT Khách hàng"><input value={reserveForm.customerPhone} onChange={(e) => setReserveForm({ ...reserveForm, customerPhone: e.target.value })} /></Field>
            </div>
            <div style={{ marginTop: 10 }}>
              <button
                type="button"
                className="btn sm"
                onClick={async () => {
                  await act(() => api.reserveFlashSale({ flashSaleItemId: reserveTarget.id, skuCode: reserveTarget.skuCode, qty: Number(reserveForm.qty), customerPhone: reserveForm.customerPhone }), `Đã khóa giữ chỗ ${reserveTarget.skuCode} trong 15 phút!`)
                  setReserveTarget(null)
                }}
              >
                Xác nhận Lock tồn kho (15m TTL)
              </button>
            </div>
          </div>
        )}
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Hàng đợi Stock Reservations của khung giờ ({slotReservations.length})</h2>
        </div>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead><tr><th>Mã giữ chỗ</th><th>SKU × SL</th><th>SĐT</th><th>Đơn hàng</th><th className="right">Trợ giá</th><th>Trạng thái</th><th>Hết hạn TTL</th><th className="right">Xử lý</th></tr></thead>
            <tbody>
              {slotReservations.map((r) => (
                <tr key={r.id}>
                  <td className="mono"><strong>{r.reservationId}</strong></td>
                  <td className="mono">{r.skuCode} × {r.qty}</td>
                  <td className="mono">{r.customerPhone}</td>
                  <td className="mono">{r.orderRef || '—'}</td>
                  <td className="right tnum">{fmtMoney(r.discountApplied)}</td>
                  <td><Badge text={r.status} css={r.status === 'Committed' ? 'success' : r.status === 'Locked' ? 'warning' : 'secondary'} /></td>
                  <td className="tnum muted">{fmtDateTime(r.expiresAt)}</td>
                  <td className="right">
                    {r.status === 'Locked' && (
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 6 }}>
                        <button type="button" className="btn success xs" onClick={() => act(() => api.commitReservation({ reservationId: r.reservationId }), `Đã Commit ${r.reservationId}.`)}>Commit</button>
                        <button type="button" className="btn danger xs" onClick={() => act(() => api.voidReservation({ reservationId: r.reservationId }), `Đã Void/Hoàn kho ${r.reservationId}.`)}>Void</button>
                      </div>
                    )}
                  </td>
                </tr>
              ))}
              {slotReservations.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 14 }}>Chưa có phiếu giữ chỗ nào trong khung giờ này.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}

export function SerialBatchDetailPage() {
  const { code } = useParams()
  const nav = useNavigate()
  const [data, setData] = useState({ paged: { items: [] }, recentCodes: [] })
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)
  const [issuePhone, setIssuePhone] = useState('0908111222')
  const [lastIssued, setLastIssued] = useState(null)

  const load = useCallback(async () => {
    setLoading(true)
    try {
      const r = await api.serialBatches({ page: 1, pageSize: 100 })
      setData(r.data || { paged: { items: [] }, recentCodes: [] })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { load() }, [load])

  const decoded = decodeURIComponent(code || '').trim()
  const batch = useMemo(
    () => (data.paged?.items || []).find((b) => String(b.batchCode || '').toLowerCase() === decoded.toLowerCase()),
    [data.paged, decoded]
  )

  const batchCodes = useMemo(() => {
    if (!batch) return []
    const matched = (data.recentCodes || []).filter((c) => c.batchId === batch.id)
    return matched.length > 0 ? matched : (data.recentCodes || []).filter((c) => String(c.serialNumber || '').startsWith(batch.prefix || ''))
  }, [data.recentCodes, batch])

  useVinaPageExport(
    batch
      ? {
          title: `Lô Serial QR ${batch.batchCode} — ${batch.batchName}`,
          onExportExcel: () => api.exportTableXlsx({
            title: `Chi tiết Lô Tem Serial QR ${batch.batchCode}`,
            sheetName: 'SerialCodes',
            fileName: `MiniPromo-Serial-${batch.batchCode}.xlsx`,
            columns: [
              { header: 'Mã Serial', key: 'serialNumber', width: 24 },
              { header: 'Trạng thái', key: 'status', width: 16 },
              { header: 'SĐT nhận tem', key: 'issuedToPhone', width: 18 },
              { header: 'Thời điểm phát', key: 'issuedAt', width: 22 }
            ],
            rows: batchCodes
          }),
          onExportPdf: () => api.exportTablePdf({
            title: `CHI TIẾT LÔ TEM SERIAL QR ${batch.batchCode}`,
            subtitle: `${batch.batchName} · Tiền tố ${batch.prefix} · Kênh ${batch.channel}`,
            fileName: `MiniPromo-Serial-${batch.batchCode}.pdf`,
            columns: [
              { header: 'Mã Serial', key: 'serialNumber', width: 24 },
              { header: 'Trạng thái', key: 'status', width: 16 },
              { header: 'SĐT nhận tem', key: 'issuedToPhone', width: 18 },
              { header: 'Thời điểm phát', key: 'issuedAt', width: 22 }
            ],
            rows: batchCodes
          })
        }
      : null,
    [batch, batchCodes]
  )

  const handleIssue = async () => {
    if (!batch) return
    try {
      const r = await api.issueSerial(batch.id, { phone: issuePhone.trim() || '0908111222' })
      setLastIssued(r.data)
      setMsg({ ok: true, text: `Đã phát hành tem Serial ${r.data?.serialNumber || ''} tới SĐT ${issuePhone}.` })
      await load()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  if (loading && !batch) return <div className="card muted">Đang tải chi tiết lô tem Serial {decoded}…</div>
  if (!batch) {
    return (
      <div className="card">
        <Flash msg={{ ok: false, text: `Không tìm thấy lô tem Serial "${decoded}".` }} />
        <button type="button" className="btn sm" onClick={() => nav('/flash-sales?tab=serials')}>← Quay lại danh sách Lô Serial</button>
      </div>
    )
  }

  const remaining = Math.max(0, Number(batch.totalCount || 0) - Number(batch.issuedCount || 0))
  const scanRate = batch.issuedCount > 0 ? Math.round((batch.scannedCount / batch.issuedCount) * 100) : 0

  return (
    <>
      <FullPageHeader
        backTo="/flash-sales?tab=serials"
        backLabel="Danh sách Lô Tem Serial QR"
        title={`Lô Serial ${batch.batchCode} — ${batch.batchName}`}
        subtitle={`Tiền tố: ${batch.prefix} · Kênh phát hành: ${batch.channel} · Ngày tạo: ${fmtDateTime(batch.createdAt)}`}
        badges={<Badge text={batch.status || 'Active'} css="success" />}
      />

      <Flash msg={msg} />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng tem đã sinh</span><div className="kpi-icon"><Icon name="ticket" size={16} /></div></div>
          <div className="kpi-val tnum">{batch.totalCount}</div>
          <div className="kpi-sub"><span>Tiền tố {batch.prefix}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Đã phát hành (Issued)</span><div className="kpi-icon"><Icon name="spark" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{batch.issuedCount}</div>
          <div className="kpi-sub"><span>Còn khả dụng: {remaining} tem</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Đã quét QR (Scanned)</span><div className="kpi-icon"><Icon name="shield" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{batch.scannedCount}</div>
          <div className="kpi-sub"><span>Tỷ lệ quét / phát: {scanRate}%</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tồn kho tem chưa phát</span><div className="kpi-icon"><Icon name="list" size={16} /></div></div>
          <div className="kpi-val tnum" style={{ color: remaining <= 5 ? 'var(--err)' : 'inherit' }}>{remaining}</div>
          <div className="kpi-sub"><span>Trạng thái: {batch.status || 'Active'}</span></div>
        </div>
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: 'minmax(280px, 1fr) minmax(0, 2fr)', gap: 14, alignItems: 'start' }}>
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header"><h2 className="card-title">Phát hành nhanh 1 Tem Serial QR</h2></div>
          <Field label="SĐT khách hàng nhận tem">
            <input value={issuePhone} onChange={(e) => setIssuePhone(e.target.value)} placeholder="0908111222" />
          </Field>
          <div style={{ marginTop: 10 }}>
            <button type="button" className="btn sm" style={{ width: '100%', justifyContent: 'center' }} disabled={remaining <= 0} onClick={handleIssue}>
              <Icon name="spark" size={14} /> Phát 1 tem Serial từ lô {batch.batchCode}
            </button>
          </div>

          <div style={{ marginTop: 14, textAlign: 'center', padding: 12, background: 'var(--surface-subtle)', border: '1px solid var(--border)', borderRadius: 10 }}>
            <div style={{ display: 'inline-block' }}>
              <QrImg text={lastIssued?.serialNumber || batchCodes[0]?.serialNumber || batch.batchCode} size={132} />
            </div>
            <div className="mono" style={{ fontWeight: 700, marginTop: 8, fontSize: 13 }}>
              {lastIssued?.serialNumber || batchCodes[0]?.serialNumber || batch.batchCode}
            </div>
            <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>
              {lastIssued ? `Vừa phát cho ${lastIssued.issuedToPhone}` : 'Nhấp vào mã QR để phóng to sẵn sàng quét'}
            </div>
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">Danh sách Mã Serial trong lô ({batchCodes.length} mã gần nhất)</h2>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Mã Serial QR</th><th>Trạng thái</th><th>SĐT nhận tem</th><th>Thời điểm phát</th><th className="right">QR</th></tr></thead>
              <tbody>
                {batchCodes.map((sc) => (
                  <tr key={sc.id}>
                    <td className="mono"><strong>{sc.serialNumber}</strong></td>
                    <td>
                      <Badge
                        text={sc.status}
                        css={sc.status === 'Scanned' ? 'success' : sc.status === 'Issued' ? 'primary' : 'secondary'}
                      />
                    </td>
                    <td className="mono">{sc.issuedToPhone || '—'}</td>
                    <td className="tnum muted">{fmtDateTime(sc.issuedAt)}</td>
                    <td className="right">
                      <div style={{ display: 'inline-block' }}>
                        <QrImg text={sc.serialNumber} size={36} />
                      </div>
                    </td>
                  </tr>
                ))}
                {batchCodes.length === 0 && (
                  <tr><td colSpan={5} className="muted center" style={{ padding: 18 }}>Chưa có dữ liệu mã Serial trong bộ nhớ gần nhất của lô này.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </>
  )
}
