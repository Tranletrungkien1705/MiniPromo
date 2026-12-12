import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, fmtMoney, fmtDate } from '../api'
import { Icon, Badge, Flash, Field } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'

const toList = (d) => (Array.isArray(d) ? d : (d?.items || []))

function compatMeta(compat) {
  if (compat === 'Allowed') return { label: 'Allowed (Cho phép)', short: 'Cho phép', css: 'success' }
  if (compat === 'Blocked') return { label: 'Blocked (Chặn cộng dồn)', short: 'Chặn', css: 'danger' }
  if (compat === 'ExclusiveBestWins') return { label: 'ExclusiveBestWins (Lợi nhất)', short: 'Lợi nhất', css: 'warning' }
  return { label: compat || 'Mặc định', short: 'Mặc định', css: 'secondary' }
}

export default function StackingRuleDetailPage() {
  const { id } = useParams()
  const nav = useNavigate()

  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState('')

  const [rulesList, setRulesList] = useState([])
  const [matrixList, setMatrixList] = useState([])
  const [campaignsList, setCampaignsList] = useState([])
  const [vouchersList, setVouchersList] = useState([])

  // Edit forms
  const [ruleForm, setRuleForm] = useState(null)
  const [matrixForm, setMatrixForm] = useState(null)

  // Quick-add new matrix pair form
  const [showAddMatrix, setShowAddMatrix] = useState(false)
  const [newMatrix, setNewMatrix] = useState({
    matrixCode: '',
    primaryGroup: 'CART_RULE',
    secondaryGroup: 'VOUCHER',
    compatibility: 'Blocked',
    reason: '',
    isActive: true
  })

  // Conflict simulator state
  const [simForm, setSimForm] = useState({
    orderAmount: 2000000,
    totalQty: 2,
    customerTier: 'ALL',
    policyMode: 'BestForCustomer',
    isConcentratedPromo: false,
    voucherCodesText: ''
  })
  const [simResult, setSimResult] = useState(null)
  const [simBusy, setSimBusy] = useState(false)
  const [simAutoRanFor, setSimAutoRanFor] = useState('')

  const decodedId = useMemo(() => decodeURIComponent(id || '').trim(), [id])

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    setTimeout(() => setMsg((cur) => (cur?.text === text ? null : cur)), 5500)
  }, [])

  const loadAll = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const [rRes, mRes, cRes, vRes] = await Promise.allSettled([
        api.rules({ page: 1, pageSize: 50 }),
        api.stackingMatrix(),
        api.campaigns(),
        api.vouchers()
      ])
      const unwrap = (r) => (r.status === 'fulfilled' ? toList(r.value?.data) : [])
      setRulesList(unwrap(rRes))
      setMatrixList(unwrap(mRes))
      setCampaignsList(unwrap(cRes))
      setVouchersList(unwrap(vRes))
    } catch (e) {
      setLoadErr(e.message || 'Không thể tải dữ liệu Quy tắc & Ma trận Stacking.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  // Resolve target record: PromotionRule or StackingMatrix pair
  const resolved = useMemo(() => {
    const raw = decodedId
    if (!raw) return { mode: 'none', rule: null, matrixItem: null }

    if (raw.toLowerCase().startsWith('matrix-')) {
      const mid = raw.slice(7)
      const m = matrixList.find((x) => String(x.id) === mid)
      if (m) return { mode: 'matrix', rule: null, matrixItem: m }
    }

    const byMatrixCode = matrixList.find((x) => String(x.matrixCode || '').toLowerCase() === raw.toLowerCase())
    if (byMatrixCode) {
      return { mode: 'matrix', rule: null, matrixItem: byMatrixCode }
    }

    const byRule = rulesList.find(
      (r) => String(r.id) === raw || String(r.ruleCode || '').toLowerCase() === raw.toLowerCase()
    )
    if (byRule) {
      return { mode: 'rule', rule: byRule, matrixItem: null }
    }

    const byMatrixId = matrixList.find((x) => String(x.id) === raw)
    if (byMatrixId) {
      return { mode: 'matrix', rule: null, matrixItem: byMatrixId }
    }

    return { mode: 'none', rule: null, matrixItem: null }
  }, [decodedId, rulesList, matrixList])

  const activeRule = resolved.rule
  const activeMatrix = resolved.matrixItem
  const isMatrixMode = resolved.mode === 'matrix'

  // Sync edit forms when resolved target changes
  useEffect(() => {
    if (activeRule) {
      setRuleForm({
        id: activeRule.id,
        campaignId: activeRule.campaignId ?? 0,
        ruleCode: activeRule.ruleCode || '',
        ruleName: activeRule.ruleName || '',
        triggerType: activeRule.triggerType || 'CartTotal',
        minOrderAmount: activeRule.minOrderAmount ?? 0,
        minQty: activeRule.minQty ?? 1,
        targetTier: activeRule.targetTier || '',
        discountType: activeRule.discountType ?? 1,
        discountValue: activeRule.discountValue ?? 0,
        discountPercent: activeRule.discountPercent ?? 0,
        maxDiscountAmount: activeRule.maxDiscountAmount ?? 0,
        stackingGroup: activeRule.stackingGroup || 'CART_RULE',
        stackingPolicy: activeRule.stackingPolicy || 'Stackable',
        priority: activeRule.priority ?? 100,
        isConcentratedPromo: Boolean(activeRule.isConcentratedPromo),
        isActive: activeRule.isActive !== false
      })
      setNewMatrix((cur) => ({ ...cur, primaryGroup: activeRule.stackingGroup || 'CART_RULE' }))
    } else {
      setRuleForm(null)
    }
  }, [activeRule])

  useEffect(() => {
    if (activeMatrix) {
      setMatrixForm({
        id: activeMatrix.id,
        matrixCode: activeMatrix.matrixCode || '',
        primaryGroup: activeMatrix.primaryGroup || 'VOUCHER',
        secondaryGroup: activeMatrix.secondaryGroup || 'CART_RULE',
        compatibility: activeMatrix.compatibility || 'Blocked',
        reason: activeMatrix.reason || '',
        isActive: activeMatrix.isActive !== false
      })
    } else {
      setMatrixForm(null)
    }
  }, [activeMatrix])

  // Priority-sorted rules (highest priority runs first — mirrors Wave23Controller.EvaluateCart)
  const priorityRules = useMemo(
    () => [...rulesList].sort((a, b) => Number(b.priority || 0) - Number(a.priority || 0)),
    [rulesList]
  )

  const currentRank = useMemo(() => {
    if (!activeRule) return 0
    const idx = priorityRules.findIndex((r) => r.id === activeRule.id)
    return idx >= 0 ? idx + 1 : 0
  }, [activeRule, priorityRules])

  // Focus groups for highlighting matrix & campaigns
  const focusGroups = useMemo(() => {
    const s = new Set()
    if (activeRule?.stackingGroup) s.add(String(activeRule.stackingGroup).toUpperCase())
    if (activeMatrix?.primaryGroup) s.add(String(activeMatrix.primaryGroup).toUpperCase())
    if (activeMatrix?.secondaryGroup) s.add(String(activeMatrix.secondaryGroup).toUpperCase())
    return s
  }, [activeRule, activeMatrix])

  // All unique stacking groups across rules, matrix, and standard groups
  const allGroups = useMemo(() => {
    const set = new Set(['VOUCHER', 'CART_RULE', 'FLASH_SALE', 'BUNDLE'])
    rulesList.forEach((r) => { if (r.stackingGroup) set.add(String(r.stackingGroup).toUpperCase()) })
    matrixList.forEach((m) => {
      if (m.primaryGroup) set.add(String(m.primaryGroup).toUpperCase())
      if (m.secondaryGroup) set.add(String(m.secondaryGroup).toUpperCase())
    })
    return Array.from(set).sort()
  }, [rulesList, matrixList])

  // Matrix rows related to current focus group(s)
  const relatedMatrix = useMemo(() => {
    if (focusGroups.size === 0) return matrixList
    return matrixList.filter((m) =>
      focusGroups.has(String(m.primaryGroup || '').toUpperCase()) ||
      focusGroups.has(String(m.secondaryGroup || '').toUpperCase())
    )
  }, [matrixList, focusGroups])

  const matrixStats = useMemo(() => {
    const src = relatedMatrix
    return {
      total: src.length,
      allowed: src.filter((m) => m.isActive !== false && m.compatibility === 'Allowed').length,
      blocked: src.filter((m) => m.isActive !== false && m.compatibility === 'Blocked').length,
      bestWins: src.filter((m) => m.isActive !== false && m.compatibility === 'ExclusiveBestWins').length
    }
  }, [relatedMatrix])

  // Lookup compatibility between two groups
  const findPair = useCallback((gA, gB) => {
    const a = String(gA || '').toUpperCase()
    const b = String(gB || '').toUpperCase()
    return matrixList.find((m) => {
      const p = String(m.primaryGroup || '').toUpperCase()
      const s = String(m.secondaryGroup || '').toUpperCase()
      return (p === a && s === b) || (p === b && s === a)
    }) || null
  }, [matrixList])

  // Eligible campaigns
  const eligibleCampaigns = useMemo(() => {
    return campaignsList.map((c) => {
      const isDirectLink = activeRule && c.id === activeRule.campaignId
      const sameGroup = c.stackingGroup && focusGroups.has(String(c.stackingGroup).toUpperCase())
      const isLive = c.status === 1
      return { ...c, isDirectLink, sameGroup, isLive }
    }).sort((a, b) => Number(b.isDirectLink) - Number(a.isDirectLink) || Number(b.sameGroup) - Number(a.sameGroup) || Number(b.isLive) - Number(a.isLive))
  }, [campaignsList, activeRule, focusGroups])

  // Unused vouchers for quick conflict simulation testing
  const unusedVouchers = useMemo(
    () => vouchersList.filter((v) => v.status === 0).slice(0, 10),
    [vouchersList]
  )

  // Run real backend /api/v1/cart/evaluate conflict simulator
  const runConflictSim = useCallback(async (overrideForm = null) => {
    const form = overrideForm || simForm
    setSimBusy(true)
    try {
      const voucherCodes = String(form.voucherCodesText || '')
        .split(/[\s,;]+/)
        .map((x) => x.trim().toUpperCase())
        .filter(Boolean)
      const res = await api.evaluateCart({
        orderAmount: Number(form.orderAmount || 0),
        totalQty: Math.max(1, Number(form.totalQty || 1)),
        voucherCodes,
        customerTier: form.customerTier || 'ALL',
        policyMode: form.policyMode || 'BestForCustomer',
        isConcentratedPromo: Boolean(form.isConcentratedPromo)
      })
      setSimResult(res.data)
    } catch (e) {
      flash(false, e.message || 'Lỗi chạy bộ giả lập xung đột.')
    } finally {
      setSimBusy(false)
    }
  }, [simForm, flash])

  // Pre-seed & auto-run conflict simulator once per target id
  useEffect(() => {
    if ((!activeRule && !activeMatrix) || simAutoRanFor === decodedId) return
    const sampleCodes = unusedVouchers.slice(0, 2).map((v) => v.code).join(', ')
    const seeded = {
      orderAmount: Math.max(2000000, Number(activeRule?.minOrderAmount || 0)),
      totalQty: Math.max(1, Number(activeRule?.minQty || 1)),
      customerTier: activeRule?.targetTier || 'ALL',
      policyMode: 'BestForCustomer',
      isConcentratedPromo: Boolean(activeRule?.isConcentratedPromo),
      voucherCodesText: sampleCodes
    }
    setSimForm(seeded)
    setSimAutoRanFor(decodedId)
    runConflictSim(seeded)
  }, [activeRule, activeMatrix, decodedId, simAutoRanFor, unusedVouchers, runConflictSim])

  useVinaPageExport(
    activeRule || activeMatrix
      ? {
          title: activeRule
            ? `Quy tắc Xếp chồng ${activeRule.ruleCode} — ${activeRule.ruleName}`
            : `Ma trận Xếp chồng ${activeMatrix.matrixCode}`,
          onExportExcel: () => api.exportTableXlsx({
            title: activeRule
              ? `Ma trận Xếp chồng & Thứ tự Ưu tiên — ${activeRule.ruleCode}`
              : `Chi tiết Ma trận Xếp chồng ${activeMatrix.matrixCode}`,
            sheetName: 'StackingRuleDetail',
            fileName: `MiniPromo-Stacking-${activeRule ? activeRule.ruleCode : activeMatrix.matrixCode}.xlsx`,
            columns: [
              { header: 'Mã Ma trận', key: 'matrixCode', width: 18 },
              { header: 'Nhóm A', key: 'primaryGroup', width: 18 },
              { header: 'Nhóm B', key: 'secondaryGroup', width: 18 },
              { header: 'Tương thích', key: 'compatibility', width: 20 },
              { header: 'Giải thích', key: 'reason', width: 42 }
            ],
            rows: matrixList
          }),
          onExportPdf: () => api.exportRulesPdf()
        }
      : null,
    [activeRule, activeMatrix, matrixList]
  )

  const handleSaveRule = useCallback(async () => {
    if (!ruleForm) return
    if (!ruleForm.ruleCode.trim() || !ruleForm.ruleName.trim()) {
      flash(false, 'Cần nhập đầy đủ Mã Rule và Tên quy tắc.')
      return
    }
    setBusy('saveRule')
    try {
      await api.upsertRule({
        ...ruleForm,
        campaignId: Number(ruleForm.campaignId || 0),
        minOrderAmount: Number(ruleForm.minOrderAmount || 0),
        minQty: Math.max(1, Number(ruleForm.minQty || 1)),
        discountType: Number(ruleForm.discountType ?? 1),
        discountValue: Number(ruleForm.discountValue || 0),
        discountPercent: Number(ruleForm.discountPercent || 0),
        maxDiscountAmount: Number(ruleForm.maxDiscountAmount || 0),
        priority: Number(ruleForm.priority || 100),
        isConcentratedPromo: Boolean(ruleForm.isConcentratedPromo),
        isActive: Boolean(ruleForm.isActive)
      })
      flash(true, `Đã lưu cấu hình quy tắc ${ruleForm.ruleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [ruleForm, loadAll, flash])

  const handleToggleRuleActive = useCallback(async () => {
    if (!activeRule) return
    setBusy('toggleRule')
    try {
      const nextActive = activeRule.isActive === false
      await api.upsertRule({ ...activeRule, isActive: nextActive })
      flash(true, nextActive ? `Đã kích hoạt quy tắc ${activeRule.ruleCode}.` : `Đã tạm tắt quy tắc ${activeRule.ruleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [activeRule, loadAll, flash])

  const handleDeleteRule = useCallback(async () => {
    if (!activeRule) return
    if (!confirm(`Xóa vĩnh viễn quy tắc khuyến mãi ${activeRule.ruleCode}?`)) return
    setBusy('deleteRule')
    try {
      await api.deleteRule(activeRule.id)
      nav('/rules?tab=rules', { replace: true })
    } catch (e) {
      flash(false, e.message)
      setBusy('')
    }
  }, [activeRule, nav, flash])

  const handleNudgePriority = useCallback(async (targetRule, delta) => {
    setBusy(`prio-${targetRule.id}`)
    try {
      const nextPrio = Math.max(1, Number(targetRule.priority || 100) + delta)
      await api.upsertRule({ ...targetRule, priority: nextPrio })
      flash(true, `Đã cập nhật độ ưu tiên ${targetRule.ruleCode} → ${nextPrio}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [loadAll, flash])

  const handleSaveMatrix = useCallback(async () => {
    if (!matrixForm) return
    if (!matrixForm.matrixCode.trim()) {
      flash(false, 'Cần nhập Mã Ma trận.')
      return
    }
    setBusy('saveMatrix')
    try {
      await api.upsertStackingMatrix({
        ...matrixForm,
        primaryGroup: matrixForm.primaryGroup.trim().toUpperCase(),
        secondaryGroup: matrixForm.secondaryGroup.trim().toUpperCase(),
        isActive: Boolean(matrixForm.isActive)
      })
      flash(true, `Đã lưu cặp ma trận xếp chồng ${matrixForm.matrixCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [matrixForm, loadAll, flash])

  const handleToggleMatrixActive = useCallback(async (m) => {
    setBusy(`toggleMtx-${m.id}`)
    try {
      const nextActive = m.isActive === false
      await api.upsertStackingMatrix({ ...m, isActive: nextActive })
      flash(true, nextActive ? `Đã bật cặp ma trận ${m.matrixCode}.` : `Đã tắt cặp ma trận ${m.matrixCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [loadAll, flash])

  const handleDeleteMatrix = useCallback(async (m, redirectAfter = false) => {
    if (!confirm(`Xóa cặp quy tắc ma trận ${m.matrixCode}?`)) return
    setBusy(`delMtx-${m.id}`)
    try {
      await api.deleteStackingMatrix(m.id)
      if (redirectAfter) {
        nav('/rules?tab=matrix', { replace: true })
        return
      }
      flash(true, `Đã xóa cặp ma trận ${m.matrixCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [nav, loadAll, flash])

  const handleAddMatrixPair = useCallback(async () => {
    if (!newMatrix.matrixCode.trim()) {
      flash(false, 'Cần nhập Mã Ma trận mới (VD: STK-CART-FLASH).')
      return
    }
    setBusy('addMatrix')
    try {
      await api.upsertStackingMatrix({
        ...newMatrix,
        matrixCode: newMatrix.matrixCode.trim().toUpperCase(),
        primaryGroup: newMatrix.primaryGroup.trim().toUpperCase(),
        secondaryGroup: newMatrix.secondaryGroup.trim().toUpperCase(),
        isActive: Boolean(newMatrix.isActive)
      })
      setShowAddMatrix(false)
      setNewMatrix({
        matrixCode: '',
        primaryGroup: activeRule?.stackingGroup || 'CART_RULE',
        secondaryGroup: 'VOUCHER',
        compatibility: 'Blocked',
        reason: '',
        isActive: true
      })
      flash(true, 'Đã thêm cặp quy tắc vào Ma trận Xếp chồng.')
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy('')
    }
  }, [newMatrix, activeRule, loadAll, flash])

  const toggleVoucherChip = useCallback((code) => {
    setSimForm((cur) => {
      const list = String(cur.voucherCodesText || '')
        .split(/[\s,;]+/)
        .map((x) => x.trim().toUpperCase())
        .filter(Boolean)
      const exists = list.includes(code.toUpperCase())
      const next = exists ? list.filter((x) => x !== code.toUpperCase()) : [...list, code.toUpperCase()]
      return { ...cur, voucherCodesText: next.join(', ') }
    })
  }, [])

  if (loading && !activeRule && !activeMatrix) {
    return (
      <div className="card muted" data-no-row-detail="true">
        Đang tải không gian Quy tắc &amp; Ma trận Stacking #{decodedId}…
      </div>
    )
  }

  if (loadErr || (!activeRule && !activeMatrix)) {
    return (
      <div className="card" data-no-row-detail="true">
        <Flash msg={{ ok: false, text: loadErr || `Không tìm thấy quy tắc hoặc cặp ma trận stacking "${decodedId}".` }} />
        <button type="button" className="btn sm" onClick={() => nav('/rules')}>
          ← Quay lại Quy tắc &amp; Ma trận Stacking
        </button>
      </div>
    )
  }

  const selectedSimCodes = new Set(
    String(simForm.voucherCodesText || '').split(/[\s,;]+/).map((x) => x.trim().toUpperCase()).filter(Boolean)
  )

  return (
    <div data-no-row-detail="true">
      {/* Full-page header */}
      <div className="card" style={{ marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap' }}>
          <div style={{ minWidth: 0, flex: '1 1 360px' }}>
            <button
              type="button"
              className="btn ghost xs"
              style={{ marginBottom: 8 }}
              onClick={() => nav(isMatrixMode ? '/rules?tab=matrix' : '/rules?tab=rules')}
            >
              ← Quay lại Quy tắc &amp; Ma trận Stacking
            </button>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
              <h1 className="card-title" style={{ margin: 0, fontSize: 20 }}>
                {activeRule
                  ? `${activeRule.ruleCode} — ${activeRule.ruleName}`
                  : `${activeMatrix.matrixCode} — ${activeMatrix.primaryGroup} ↔ ${activeMatrix.secondaryGroup}`}
              </h1>
              {activeRule ? (
                <>
                  <Badge text={activeRule.isActive !== false ? 'Đang bật' : 'Tạm tắt'} css={activeRule.isActive !== false ? 'success' : 'secondary'} />
                  <Badge text={activeRule.stackingPolicy} css={activeRule.stackingPolicy === 'Stackable' ? 'primary' : 'warning'} />
                  <Badge text={`Priority #${currentRank} (${activeRule.priority})`} css="info" />
                  {activeRule.isConcentratedPromo && <Badge text="KM Tập trung NĐ 128 (>50%)" css="warning" />}
                </>
              ) : (
                <>
                  <Badge text={activeMatrix.isActive !== false ? 'Đang bật' : 'Tạm tắt'} css={activeMatrix.isActive !== false ? 'success' : 'secondary'} />
                  <Badge text={compatMeta(activeMatrix.compatibility).label} css={compatMeta(activeMatrix.compatibility).css} />
                </>
              )}
            </div>
            <div className="muted" style={{ marginTop: 4, fontSize: 12.5 }}>
              {activeRule
                ? `Nhóm Stacking: ${activeRule.stackingGroup} · Trigger: ${activeRule.triggerType} · Ngưỡng tối thiểu: ${fmtMoney(activeRule.minOrderAmount)} (SL ≥ ${activeRule.minQty})${activeRule.targetTier ? ` · Hạng: ${activeRule.targetTier}` : ''}`
                : activeMatrix.reason || 'Quy tắc tương thích / loại trừ cặp nhóm khuyến mãi trong động cơ EvaluateCart.'}
            </div>
          </div>

          <div className="row" style={{ gap: 8, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
            {activeRule ? (
              <>
                <button
                  type="button"
                  className={`btn ${activeRule.isActive !== false ? 'warning' : 'success'} sm`}
                  disabled={!!busy}
                  onClick={handleToggleRuleActive}
                >
                  {activeRule.isActive !== false ? 'Tạm tắt Rule' : 'Kích hoạt Rule'}
                </button>
                <button type="button" className="btn sm" disabled={!!busy} onClick={handleSaveRule}>
                  {busy === 'saveRule' ? 'Đang lưu...' : 'Lưu thay đổi'}
                </button>
                <button type="button" className="btn danger sm" disabled={!!busy} onClick={handleDeleteRule}>
                  <Icon name="trash" size={14} /> Xóa Rule
                </button>
              </>
            ) : (
              <>
                <button
                  type="button"
                  className={`btn ${activeMatrix.isActive !== false ? 'warning' : 'success'} sm`}
                  disabled={!!busy}
                  onClick={() => handleToggleMatrixActive(activeMatrix)}
                >
                  {activeMatrix.isActive !== false ? 'Tạm tắt Cặp Ma trận' : 'Kích hoạt Cặp'}
                </button>
                <button type="button" className="btn sm" disabled={!!busy} onClick={handleSaveMatrix}>
                  {busy === 'saveMatrix' ? 'Đang lưu...' : 'Lưu Ma trận'}
                </button>
                <button type="button" className="btn danger sm" disabled={!!busy} onClick={() => handleDeleteMatrix(activeMatrix, true)}>
                  <Icon name="trash" size={14} /> Xóa
                </button>
              </>
            )}
          </div>
        </div>
      </div>

      <Flash msg={msg} />

      {/* 4-Card KPI Summary */}
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">{activeRule ? 'Thứ tự Ưu tiên thực thi' : 'Cặp Nhóm Xung đột'}</span>
            <div className="kpi-icon"><Icon name="list" size={16} /></div>
          </div>
          <div className="kpi-val tnum">
            {activeRule ? `#${currentRank} / ${priorityRules.length}` : `${activeMatrix.primaryGroup} ↔ ${activeMatrix.secondaryGroup}`}
          </div>
          <div className="kpi-sub">
            <span>{activeRule ? `Điểm Priority: ${activeRule.priority} · ${activeRule.stackingPolicy}` : compatMeta(activeMatrix.compatibility).label}</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">{activeRule ? 'Mức Ưu đãi & Trần Giảm' : 'Quy tắc bị ảnh hưởng'}</span>
            <div className="kpi-icon"><Icon name="award" size={16} /></div>
          </div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)', fontSize: 19 }}>
            {activeRule
              ? (activeRule.discountType === 1 ? `${activeRule.discountPercent}%` : fmtMoney(activeRule.discountValue))
              : `${priorityRules.filter((r) => focusGroups.has(String(r.stackingGroup || '').toUpperCase())).length} quy tắc`}
          </div>
          <div className="kpi-sub">
            <span>
              {activeRule
                ? `Trần tối đa: ${activeRule.maxDiscountAmount > 0 ? fmtMoney(activeRule.maxDiscountAmount) : 'Theo trần NĐ 81'}`
                : 'Thuộc 2 nhóm trong cặp ma trận'}
            </span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Ma trận Loại trừ Liên quan</span>
            <div className="kpi-icon"><Icon name="shield" size={16} /></div>
          </div>
          <div className="kpi-val tnum">{matrixStats.total} cặp</div>
          <div className="kpi-sub">
            <span>{matrixStats.allowed} cho phép · {matrixStats.blocked} chặn · {matrixStats.bestWins} lợi nhất</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Chiến dịch Đủ điều kiện</span>
            <div className="kpi-icon"><Icon name="flag" size={16} /></div>
          </div>
          <div className="kpi-val tnum">{eligibleCampaigns.filter((c) => c.isLive || c.isDirectLink).length}</div>
          <div className="kpi-sub">
            <span>Tổng {eligibleCampaigns.length} chiến dịch trong tenant</span>
          </div>
        </div>
      </div>

      {/* Section 1: Configuration Form + Priority Order Ladder */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(360px, 100%), 1fr))', gap: 14, marginBottom: 16, alignItems: 'start' }}>
        {/* Left: Full Edit Form */}
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              {activeRule ? `1. Cấu hình Chi tiết Promotion Rule (${activeRule.ruleCode})` : `1. Cấu hình Cặp Ma trận Xếp chồng (${activeMatrix.matrixCode})`}
            </h2>
          </div>

          {activeRule && ruleForm ? (
            <>
              <div className="form-grid">
                <Field label="Mã Rule (Upsert Key)">
                  <input disabled value={ruleForm.ruleCode} />
                </Field>
                <Field label="Tên quy tắc *">
                  <input value={ruleForm.ruleName} onChange={(e) => setRuleForm({ ...ruleForm, ruleName: e.target.value })} />
                </Field>
                <Field label="Chiến dịch liên kết gốc">
                  <select value={ruleForm.campaignId} onChange={(e) => setRuleForm({ ...ruleForm, campaignId: Number(e.target.value) })}>
                    <option value={0}>— Toàn hệ thống / Mặc định —</option>
                    {campaignsList.map((c) => (
                      <option key={c.id} value={c.id}>{c.code} — {c.name}</option>
                    ))}
                  </select>
                </Field>
                <Field label="Điều kiện kích hoạt (Trigger)">
                  <select value={ruleForm.triggerType} onChange={(e) => setRuleForm({ ...ruleForm, triggerType: e.target.value })}>
                    <option value="CartTotal">CartTotal (Tổng đơn hàng)</option>
                    <option value="ProductQty">ProductQty (Số lượng SP)</option>
                    <option value="CustomerTier">CustomerTier (Hạng khách hàng)</option>
                    <option value="Channel">Channel (Kênh bán hàng)</option>
                  </select>
                </Field>
                <Field label="Đơn hàng tối thiểu (đ)">
                  <input type="number" min="0" value={ruleForm.minOrderAmount} onChange={(e) => setRuleForm({ ...ruleForm, minOrderAmount: e.target.value })} />
                </Field>
                <Field label="Số lượng SP tối thiểu">
                  <input type="number" min="1" value={ruleForm.minQty} onChange={(e) => setRuleForm({ ...ruleForm, minQty: e.target.value })} />
                </Field>
                <Field label="Hạng khách hàng (để trống = ALL)">
                  <input placeholder="VIP / B2B / để trống" value={ruleForm.targetTier} onChange={(e) => setRuleForm({ ...ruleForm, targetTier: e.target.value })} />
                </Field>
                <Field label="Loại chiết khấu">
                  <select value={ruleForm.discountType} onChange={(e) => setRuleForm({ ...ruleForm, discountType: Number(e.target.value) })}>
                    <option value={1}>Theo phần trăm (%)</option>
                    <option value={0}>Giảm tiền cố định (đ)</option>
                  </select>
                </Field>
                {Number(ruleForm.discountType) === 1 ? (
                  <Field label="Mức giảm (%)">
                    <input type="number" min="0" max="100" value={ruleForm.discountPercent} onChange={(e) => setRuleForm({ ...ruleForm, discountPercent: e.target.value })} />
                  </Field>
                ) : (
                  <Field label="Số tiền giảm cố định (đ)">
                    <input type="number" min="0" value={ruleForm.discountValue} onChange={(e) => setRuleForm({ ...ruleForm, discountValue: e.target.value })} />
                  </Field>
                )}
                <Field label="Trần giảm tối đa (đ · 0 = không trần)">
                  <input type="number" min="0" value={ruleForm.maxDiscountAmount} onChange={(e) => setRuleForm({ ...ruleForm, maxDiscountAmount: e.target.value })} />
                </Field>
                <Field label="Nhóm Stacking (Group)">
                  <input value={ruleForm.stackingGroup} onChange={(e) => setRuleForm({ ...ruleForm, stackingGroup: e.target.value.toUpperCase() })} />
                </Field>
                <Field label="Chính sách Xếp chồng (Policy)">
                  <select value={ruleForm.stackingPolicy} onChange={(e) => setRuleForm({ ...ruleForm, stackingPolicy: e.target.value })}>
                    <option value="Stackable">Stackable (Cho phép cộng dồn)</option>
                    <option value="Exclusive">Exclusive (Độc quyền — không cộng dồn)</option>
                  </select>
                </Field>
                <Field label="Độ ưu tiên (Priority — cao chạy trước)">
                  <input type="number" min="1" value={ruleForm.priority} onChange={(e) => setRuleForm({ ...ruleForm, priority: e.target.value })} />
                </Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 12, gap: 10 }}>
                <div className="row" style={{ gap: 14 }}>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                    <input type="checkbox" checked={ruleForm.isActive} onChange={(e) => setRuleForm({ ...ruleForm, isActive: e.target.checked })} />
                    <span>Đang kích hoạt</span>
                  </label>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                    <input type="checkbox" checked={ruleForm.isConcentratedPromo} onChange={(e) => setRuleForm({ ...ruleForm, isConcentratedPromo: e.target.checked })} />
                    <span>KM Tập trung NĐ 128/2024 (&gt;50%)</span>
                  </label>
                </div>
                <button type="button" className="btn sm" disabled={busy === 'saveRule'} onClick={handleSaveRule}>
                  {busy === 'saveRule' ? 'Đang lưu...' : 'Lưu Promotion Rule'}
                </button>
              </div>
            </>
          ) : matrixForm ? (
            <>
              <div className="form-grid">
                <Field label="Mã Ma trận">
                  <input disabled value={matrixForm.matrixCode} />
                </Field>
                <Field label="Nhóm A (Primary Group)">
                  <input value={matrixForm.primaryGroup} onChange={(e) => setMatrixForm({ ...matrixForm, primaryGroup: e.target.value.toUpperCase() })} />
                </Field>
                <Field label="Nhóm B (Secondary Group)">
                  <input value={matrixForm.secondaryGroup} onChange={(e) => setMatrixForm({ ...matrixForm, secondaryGroup: e.target.value.toUpperCase() })} />
                </Field>
                <Field label="Quy tắc Tương thích">
                  <select value={matrixForm.compatibility} onChange={(e) => setMatrixForm({ ...matrixForm, compatibility: e.target.value })}>
                    <option value="Allowed">Allowed (Cho phép cộng dồn)</option>
                    <option value="Blocked">Blocked (Chặn cộng dồn)</option>
                    <option value="ExclusiveBestWins">ExclusiveBestWins (Lợi nhất cho KH)</option>
                  </select>
                </Field>
              </div>
              <div style={{ marginTop: 10 }}>
                <Field label="Giải thích & Lý do áp dụng">
                  <textarea rows={3} value={matrixForm.reason} onChange={(e) => setMatrixForm({ ...matrixForm, reason: e.target.value })} />
                </Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 12 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                  <input type="checkbox" checked={matrixForm.isActive} onChange={(e) => setMatrixForm({ ...matrixForm, isActive: e.target.checked })} />
                  <span>Kích hoạt quy tắc cặp nhóm này</span>
                </label>
                <button type="button" className="btn sm" disabled={busy === 'saveMatrix'} onClick={handleSaveMatrix}>
                  {busy === 'saveMatrix' ? 'Đang lưu...' : 'Lưu Cặp Ma trận'}
                </button>
              </div>
            </>
          ) : null}
        </div>

        {/* Right: Priority Order Ladder */}
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">2. Thứ tự Ưu tiên Thực thi (Priority Order · {priorityRules.length})</h2>
            <span className="muted">Cao hơn đánh giá trước</span>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead>
                <tr>
                  <th>Hạng</th>
                  <th>Mã Rule</th>
                  <th>Nhóm · Policy</th>
                  <th className="right">Ưu tiên</th>
                  <th className="right">Điều chỉnh</th>
                </tr>
              </thead>
              <tbody>
                {priorityRules.map((r, idx) => {
                  const isCurrent = activeRule && r.id === activeRule.id
                  const inGroup = focusGroups.has(String(r.stackingGroup || '').toUpperCase())
                  return (
                    <tr
                      key={r.id}
                      className="clickable"
                      data-no-row-detail="true"
                      style={isCurrent ? { background: 'var(--brand-soft)' } : undefined}
                      onClick={() => nav(`/stacking-rules/${r.id}`)}
                    >
                      <td className="mono" style={{ fontWeight: 800 }}>#{idx + 1}</td>
                      <td>
                        <div className="mono" style={{ fontWeight: 700 }}>
                          {r.ruleCode}{isCurrent ? ' ★' : ''}
                        </div>
                        <div className="muted cell-ellipsis" style={{ maxWidth: 180 }}>{r.ruleName}</div>
                      </td>
                      <td>
                        <div className="row" style={{ gap: 4 }}>
                          <Badge text={r.stackingGroup} css={inGroup ? 'primary' : 'secondary'} />
                          <Badge text={r.stackingPolicy} css={r.stackingPolicy === 'Stackable' ? 'success' : 'warning'} />
                        </div>
                      </td>
                      <td className="right tnum" style={{ fontWeight: 800 }}>{r.priority}</td>
                      <td className="right" onClick={(e) => e.stopPropagation()}>
                        <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                          <button
                            type="button"
                            className="btn ghost xs"
                            title="Tăng ưu tiên +10"
                            disabled={busy === `prio-${r.id}`}
                            onClick={() => handleNudgePriority(r, 10)}
                          >
                            +10
                          </button>
                          <button
                            type="button"
                            className="btn ghost xs"
                            title="Giảm ưu tiên -10"
                            disabled={busy === `prio-${r.id}`}
                            onClick={() => handleNudgePriority(r, -10)}
                          >
                            −10
                          </button>
                        </div>
                      </td>
                    </tr>
                  )
                })}
                {priorityRules.length === 0 && (
                  <tr><td colSpan={5} className="muted center" style={{ padding: 16 }}>Chưa có quy tắc khuyến mãi nào.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      {/* Section 2: Full Stacking & Exclusion Matrix (2D Grid + Rules Table) */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title">3. Ma trận Loại trừ &amp; Tương thích Xếp chồng (Full Stacking Exclusion Matrix)</h2>
          <button type="button" className="btn sm" onClick={() => setShowAddMatrix((v) => !v)}>
            <Icon name="plus" size={14} /> {showAddMatrix ? 'Đóng form thêm cặp' : 'Thêm cặp Loại trừ / Cộng dồn'}
          </button>
        </div>

        {showAddMatrix && (
          <div style={{ marginBottom: 14, padding: 12, borderRadius: 10, background: 'var(--surface-subtle)', border: '1px solid var(--border)' }}>
            <div style={{ fontWeight: 700, marginBottom: 8 }}>Khai báo cặp Tương thích / Loại trừ mới</div>
            <div className="form-grid">
              <Field label="Mã Ma trận *">
                <input placeholder="VD: STK-CART-FLASH" value={newMatrix.matrixCode} onChange={(e) => setNewMatrix({ ...newMatrix, matrixCode: e.target.value.toUpperCase() })} />
              </Field>
              <Field label="Nhóm A">
                <input value={newMatrix.primaryGroup} onChange={(e) => setNewMatrix({ ...newMatrix, primaryGroup: e.target.value.toUpperCase() })} />
              </Field>
              <Field label="Nhóm B">
                <input value={newMatrix.secondaryGroup} onChange={(e) => setNewMatrix({ ...newMatrix, secondaryGroup: e.target.value.toUpperCase() })} />
              </Field>
              <Field label="Chế độ Tương thích">
                <select value={newMatrix.compatibility} onChange={(e) => setNewMatrix({ ...newMatrix, compatibility: e.target.value })}>
                  <option value="Allowed">Allowed (Cho phép cộng dồn)</option>
                  <option value="Blocked">Blocked (Chặn cộng dồn)</option>
                  <option value="ExclusiveBestWins">ExclusiveBestWins (Lợi nhất cho KH)</option>
                </select>
              </Field>
            </div>
            <div style={{ marginTop: 8 }}>
              <Field label="Giải thích quy tắc">
                <input placeholder="VD: Không cộng dồn mã giảm giá sàn với Flash Sale trợ giá sâu" value={newMatrix.reason} onChange={(e) => setNewMatrix({ ...newMatrix, reason: e.target.value })} />
              </Field>
            </div>
            <div className="row" style={{ marginTop: 10, gap: 8 }}>
              <button type="button" className="btn sm" disabled={busy === 'addMatrix'} onClick={handleAddMatrixPair}>
                Lưu cặp Ma trận
              </button>
              <button type="button" className="btn ghost sm" onClick={() => setShowAddMatrix(false)}>Hủy</button>
            </div>
          </div>
        )}

        {/* 2D Group-vs-Group Exclusion Matrix Grid */}
        <div className="table-wrap" style={{ marginBottom: 14 }}>
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Nhóm A \ Nhóm B</th>
                {allGroups.map((g) => (
                  <th key={g} className="center" style={focusGroups.has(g) ? { background: 'var(--brand-soft)', color: 'var(--brand)' } : undefined}>
                    {g}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {allGroups.map((gRow) => (
                <tr key={gRow} data-no-row-detail="true">
                  <td className="mono" style={{ fontWeight: 700, background: focusGroups.has(gRow) ? 'var(--brand-soft)' : '#f8fafc' }}>
                    {gRow}
                  </td>
                  {allGroups.map((gCol) => {
                    if (gRow === gCol) {
                      return <td key={gCol} className="center muted">—</td>
                    }
                    const pair = findPair(gRow, gCol)
                    const meta = pair ? compatMeta(pair.compatibility) : null
                    const highlightCell = focusGroups.has(gRow) || focusGroups.has(gCol)
                    return (
                      <td
                        key={gCol}
                        className="center"
                        style={highlightCell ? { background: 'rgba(0, 112, 60, 0.03)' } : undefined}
                      >
                        {pair ? (
                          <button
                            type="button"
                            className="btn ghost xs"
                            style={{ padding: '2px 6px', border: 'none', background: 'transparent' }}
                            title={`${pair.matrixCode}: ${pair.reason || pair.compatibility}`}
                            onClick={() => nav(`/stacking-rules/matrix-${pair.id}`)}
                          >
                            <Badge text={meta.short} css={pair.isActive === false ? 'secondary' : meta.css} />
                          </button>
                        ) : (
                          <span className="muted" style={{ fontSize: 11 }}>Mặc định</span>
                        )}
                      </td>
                    )
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        {/* Detailed Matrix Pair Table */}
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Mã Ma trận</th>
                <th>Nhóm A</th>
                <th>Nhóm B</th>
                <th>Tương thích</th>
                <th>Trạng thái</th>
                <th>Giải thích quy tắc</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {matrixList.map((m) => {
                const isRelated = focusGroups.has(String(m.primaryGroup || '').toUpperCase()) || focusGroups.has(String(m.secondaryGroup || '').toUpperCase())
                const isCurrentMtx = activeMatrix && m.id === activeMatrix.id
                const meta = compatMeta(m.compatibility)
                return (
                  <tr
                    key={m.id}
                    className="clickable"
                    data-no-row-detail="true"
                    style={isCurrentMtx ? { background: 'var(--brand-soft)' } : undefined}
                    onClick={() => nav(`/stacking-rules/matrix-${m.id}`)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>
                      {m.matrixCode}{isCurrentMtx ? ' ★' : ''} {isRelated && !isCurrentMtx && <Badge text="Liên quan" css="primary" />}
                    </td>
                    <td><Badge text={m.primaryGroup} css="primary" /></td>
                    <td><Badge text={m.secondaryGroup} css="info" /></td>
                    <td><Badge text={meta.label} css={meta.css} /></td>
                    <td><Badge text={m.isActive !== false ? 'Đang bật' : 'Tắt'} css={m.isActive !== false ? 'success' : 'secondary'} /></td>
                    <td>{m.reason || '—'}</td>
                    <td className="right" onClick={(e) => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/stacking-rules/matrix-${m.id}`)}>Chi tiết ›</button>
                        <button type="button" className="btn ghost xs" onClick={() => handleToggleMatrixActive(m)}>
                          {m.isActive !== false ? 'Tắt' : 'Bật'}
                        </button>
                        <button type="button" className="btn gray xs" onClick={() => handleDeleteMatrix(m, isCurrentMtx)}>
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </td>
                  </tr>
                )
              })}
              {matrixList.length === 0 && (
                <tr><td colSpan={7} className="muted center" style={{ padding: 16 }}>Chưa có cặp quy tắc nào trong Ma trận Xếp chồng.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Section 3: Eligible Campaigns */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title">4. Chiến dịch Đủ điều kiện áp dụng (Eligible Campaigns · {eligibleCampaigns.length})</h2>
          <button type="button" className="btn ghost xs" onClick={() => nav('/campaigns')}>Quản lý Chiến dịch ›</button>
        </div>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Mã Chiến dịch</th>
                <th>Tên chiến dịch</th>
                <th>Kênh</th>
                <th>Hiệu lực</th>
                <th>Liên kết</th>
                <th>Trạng thái</th>
                <th className="right">Ngân sách đã chi / Trần</th>
                <th className="right">Mở</th>
              </tr>
            </thead>
            <tbody>
              {eligibleCampaigns.slice(0, 12).map((c) => (
                <tr
                  key={c.id}
                  className="clickable"
                  data-no-row-detail="true"
                  style={c.isDirectLink ? { background: 'var(--brand-soft)' } : undefined}
                  onClick={() => nav(`/campaigns/${encodeURIComponent(c.code)}`)}
                >
                  <td className="mono" style={{ fontWeight: 700 }}>{c.code}</td>
                  <td><strong>{c.name}</strong></td>
                  <td><span className="pill">{c.channel || 'Omnichannel'}</span></td>
                  <td className="tnum muted">{fmtDate(c.fromDate)} → {fmtDate(c.toDate)}</td>
                  <td>
                    {c.isDirectLink
                      ? <Badge text="Chiến dịch gốc" css="primary" />
                      : c.sameGroup
                        ? <Badge text="Cùng nhóm Stack" css="info" />
                        : <span className="muted">Đủ điều kiện chung</span>}
                  </td>
                  <td><Badge text={c.statusText} css={c.statusCss} /></td>
                  <td className="right tnum">
                    <strong>{fmtMoney(c.budgetUsed)}</strong> / {c.budgetCap > 0 ? fmtMoney(c.budgetCap) : '∞'}
                  </td>
                  <td className="right" onClick={(e) => e.stopPropagation()}>
                    <button type="button" className="btn ghost xs" onClick={() => nav(`/campaigns/${encodeURIComponent(c.code)}`)}>
                      Chi tiết ›
                    </button>
                  </td>
                </tr>
              ))}
              {eligibleCampaigns.length === 0 && (
                <tr><td colSpan={8} className="muted center" style={{ padding: 16 }}>Chưa có chiến dịch nào trong tenant.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Section 4: Live Stacking Conflict Simulator */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title">5. Bộ Giả lập Xung đột Xếp chồng trực tiếp (Conflict Simulator · NĐ 81/2018)</h2>
          <button type="button" className="btn sm" disabled={simBusy} onClick={() => runConflictSim()}>
            <Icon name="cart" size={14} /> {simBusy ? 'Đang tính toán...' : 'Chạy Giả lập Xung đột'}
          </button>
        </div>

        <div className="form-grid" style={{ marginBottom: 12 }}>
          <Field label="Giá trị đơn hàng (đ)">
            <input type="number" min="0" step="100000" value={simForm.orderAmount} onChange={(e) => setSimForm({ ...simForm, orderAmount: e.target.value })} />
          </Field>
          <Field label="Tổng số lượng SP">
            <input type="number" min="1" value={simForm.totalQty} onChange={(e) => setSimForm({ ...simForm, totalQty: e.target.value })} />
          </Field>
          <Field label="Hạng khách hàng">
            <select value={simForm.customerTier} onChange={(e) => setSimForm({ ...simForm, customerTier: e.target.value })}>
              <option value="ALL">ALL (Tất cả hạng)</option>
              <option value="VIP">VIP</option>
              <option value="B2B">B2B</option>
              <option value="STANDARD">STANDARD</option>
            </select>
          </Field>
          <Field label="Chính sách Giải quyết Xung đột">
            <select value={simForm.policyMode} onChange={(e) => setSimForm({ ...simForm, policyMode: e.target.value })}>
              <option value="BestForCustomer">BestForCustomer (Giảm lớn nhất cho KH)</option>
              <option value="HighestPriority">HighestPriority (Ưu tiên Priority cao nhất)</option>
            </select>
          </Field>
        </div>

        <div style={{ marginBottom: 10 }}>
          <Field label="Mã Voucher thử xếp chồng (phân tách bằng dấu phẩy)">
            <input
              placeholder="VD: TET-VCH-001, TT12-VCH-002, VQR15-0003"
              value={simForm.voucherCodesText}
              onChange={(e) => setSimForm({ ...simForm, voucherCodesText: e.target.value })}
            />
          </Field>
          {unusedVouchers.length > 0 && (
            <div className="row" style={{ marginTop: 8, gap: 6 }}>
              <span className="muted" style={{ fontSize: 11.5 }}>Chọn nhanh Voucher khả dụng:</span>
              {unusedVouchers.map((v) => {
                const picked = selectedSimCodes.has(String(v.code || '').toUpperCase())
                return (
                  <button
                    key={v.id}
                    type="button"
                    className={`btn ${picked ? 'sm' : 'ghost'} xs`}
                    onClick={() => toggleVoucherChip(v.code)}
                  >
                    {picked ? '✓ ' : '+ '}{v.code}
                  </button>
                )
              })}
            </div>
          )}
        </div>

        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 14 }}>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
            <input
              type="checkbox"
              checked={simForm.isConcentratedPromo}
              onChange={(e) => setSimForm({ ...simForm, isConcentratedPromo: e.target.checked })}
            />
            <span>Khuyến mãi Tập trung theo NĐ 128/2024 (cho phép trần giảm tới 100% thay vì 50%)</span>
          </label>
        </div>

        {simResult && (
          <>
            <div className="dl">
              <div className="dl-item"><span className="k">Giá trị đơn gốc</span><span className="v tnum">{fmtMoney(simResult.orderAmount)}</span></div>
              <div className="dl-item"><span className="k">Tổng giảm áp dụng</span><span className="v tnum" style={{ color: 'var(--ok)' }}>-{fmtMoney(simResult.totalDiscount)} ({simResult.effectiveDiscountPct}%)</span></div>
              <div className="dl-item"><span className="k">Khách thanh toán</span><span className="v tnum" style={{ color: 'var(--brand)', fontWeight: 800 }}>{fmtMoney(simResult.finalAmount)}</span></div>
              <div className="dl-item">
                <span className="k">Trần NĐ 81 &amp; Xung đột</span>
                <span className="v">
                  <Badge text={`Trần ${simResult.decree81MaxCapPct}%`} css={simResult.capApplied ? 'warning' : 'info'} />{' '}
                  <Badge text={simResult.conflictDetected ? 'Có xung đột Stacking' : 'Không xung đột'} css={simResult.conflictDetected ? 'danger' : 'success'} />
                </span>
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(340px, 100%), 1fr))', gap: 14 }}>
              <div>
                <div className="section-h" style={{ marginTop: 4 }}>
                  <span>Ưu đãi được Áp dụng ({(simResult.applied || []).length})</span>
                  <Badge text="Applied" css="success" />
                </div>
                <div className="table-wrap">
                  <table data-no-row-detail="true">
                    <thead><tr><th>Mã</th><th>Tên ưu đãi</th><th>Nhóm</th><th>Nguồn</th><th className="right">Giảm thực tế</th></tr></thead>
                    <tbody>
                      {(simResult.applied || []).map((a, i) => (
                        <tr key={`${a.code}-${i}`} data-no-row-detail="true">
                          <td className="mono" style={{ fontWeight: 700 }}>{a.code}</td>
                          <td>{a.name}</td>
                          <td><Badge text={a.group} css="primary" /></td>
                          <td><span className="pill">{a.source}</span></td>
                          <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>-{fmtMoney(a.discountApplied)}</td>
                        </tr>
                      ))}
                      {(simResult.applied || []).length === 0 && (
                        <tr><td colSpan={5} className="muted center" style={{ padding: 14 }}>Không có ưu đãi nào được áp dụng cho kịch bản này.</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>

              <div>
                <div className="section-h" style={{ marginTop: 4 }}>
                  <span>Bị Từ chối / Xung đột ({(simResult.rejections || []).length})</span>
                  <Badge text="Blocked / Rejected" css="danger" />
                </div>
                <div className="table-wrap">
                  <table data-no-row-detail="true">
                    <thead><tr><th>Mã</th><th>Nhóm</th><th>Lý do xung đột / không đạt</th></tr></thead>
                    <tbody>
                      {(simResult.rejections || []).map((rej, i) => (
                        <tr key={`${rej.code}-${i}`} data-no-row-detail="true">
                          <td className="mono" style={{ fontWeight: 700 }}>{rej.code}</td>
                          <td><Badge text={rej.group || '—'} css="secondary" /></td>
                          <td style={{ color: 'var(--err)' }}>{rej.reason}</td>
                        </tr>
                      ))}
                      {(simResult.rejections || []).length === 0 && (
                        <tr><td colSpan={3} className="muted center" style={{ padding: 14 }}>Không có quy tắc hay voucher nào bị xung đột.</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  )
}
