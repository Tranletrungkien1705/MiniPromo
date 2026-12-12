import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, fmtMoney, fmtDateTime, FRAUD_TYPES } from '../api'
import { Icon, Badge, Flash, Field } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'

const DISPOSITION_STORAGE_KEY = 'minipromo_fraud_dispositions_v1'

export function loadFraudDispositions() {
  try {
    const raw = localStorage.getItem(DISPOSITION_STORAGE_KEY)
    return raw ? JSON.parse(raw) : {}
  } catch {
    return {}
  }
}

export function saveFraudDisposition(alertKey, record) {
  const all = loadFraudDispositions()
  if (!record) {
    delete all[alertKey]
  } else {
    all[alertKey] = record
  }
  try {
    localStorage.setItem(DISPOSITION_STORAGE_KEY, JSON.stringify(all))
  } catch { /* ignore quota errors */ }
  return all
}

export function dispositionBadgeMeta(status) {
  switch (status) {
    case 'Blocked':
      return { text: 'Đã chặn vĩnh viễn', css: 'danger' }
    case 'Whitelisted':
      return { text: 'Đã Whitelist', css: 'success' }
    case 'Dismissed':
      return { text: 'Đã bỏ qua (False Positive)', css: 'secondary' }
    default:
      return null
  }
}

const toList = (d) => (Array.isArray(d) ? d : (d?.items || []))

function computeRiskBreakdown(alert, linkedRule, clusterAlerts, relatedEntries, relatedVouchers) {
  if (!alert) {
    return { total: 0, tier: 'Thấp', tierCss: 'success', factors: [] }
  }

  const phone = (alert.phone || '').trim()
  const device = (alert.deviceFingerprint || '').trim().toUpperCase()
  const ip = (alert.ipAddress || '').trim()
  const saved = Number(alert.estimatedSavedValue || 0)

  const samePhoneAlerts = phone ? clusterAlerts.filter((x) => x.phone === phone).length : 0
  const sameDeviceAlerts = device ? clusterAlerts.filter((x) => (x.deviceFingerprint || '').toUpperCase() === device).length : 0
  const sameIpAlerts = ip ? clusterAlerts.filter((x) => x.ipAddress === ip).length : 0

  // Factor 1: Phone velocity & repeated triggers (max 25)
  const phoneTouchCount = samePhoneAlerts + relatedEntries.filter((e) => phone && e.phone === phone).length + relatedVouchers.filter((v) => phone && v.redeemedPhone === phone).length
  const phoneScore = Math.min(25, (samePhoneAlerts > 0 ? 12 : 4) + Math.min(13, phoneTouchCount * 3))

  // Factor 2: Device fingerprint / emulator / farm heuristics (max 25)
  const suspiciousDevicePattern = /(EMU|BOT|FARM|CLONE|VM|SIM|ROOT|AUTO)/i.test(device)
  const deviceScore = Math.min(25, (suspiciousDevicePattern ? 19 : device ? 8 : 4) + Math.min(6, sameDeviceAlerts * 3))

  // Factor 3: IP / shared cluster collision (max 15)
  const uniquePhonesOnIp = ip
    ? new Set([
        ...clusterAlerts.filter((x) => x.ipAddress === ip && x.phone).map((x) => x.phone),
        ...relatedEntries.filter((e) => e.phone).map((e) => e.phone)
      ]).size
    : 0
  const ipScore = Math.min(15, (sameIpAlerts >= 2 ? 10 : ip ? 5 : 2) + Math.min(5, uniquePhonesOnIp * 2))

  // Factor 4: Financial exposure (max 20)
  const valueScore = saved >= 5000000 ? 20 : saved >= 1000000 ? 15 : saved >= 300000 ? 10 : saved > 0 ? 6 : 3

  // Factor 5: Triggered rule severity & policy tightness (max 15)
  const isBlockedAction = String(alert.actionTaken || '').toLowerCase() === 'blocked' || linkedRule?.action === 0
  const tightWindow = linkedRule && linkedRule.windowHours <= 4
  const ruleScore = Math.min(15, (isBlockedAction ? 11 : 6) + (tightWindow ? 4 : 2))

  const total = Math.min(100, phoneScore + deviceScore + ipScore + valueScore + ruleScore)
  const tier = total >= 80 ? 'Nghiêm trọng (Critical)' : total >= 60 ? 'Rủi ro Cao (High)' : total >= 35 ? 'Trung bình (Medium)' : 'Thấp (Low)'
  const tierCss = total >= 80 ? 'danger' : total >= 60 ? 'warning' : total >= 35 ? 'info' : 'success'

  const factors = [
    {
      key: 'phone',
      label: 'Tần suất & Lặp lại theo SĐT',
      score: phoneScore,
      max: 25,
      evidence: phone ? `SĐT ${phone}: ${samePhoneAlerts} cảnh báo, ${phoneTouchCount} tổng dấu vết giao dịch` : 'Không có thông tin SĐT'
    },
    {
      key: 'device',
      label: 'Dấu hiệu Thiết bị / Giả lập (Device Fingerprint)',
      score: deviceScore,
      max: 25,
      evidence: device
        ? `${device}${suspiciousDevicePattern ? ' · Khớp mẫu thiết bị giả lập / farm' : ' · Thiết bị thông thường'} (${sameDeviceAlerts} lượt cụm)`
        : 'Thiếu Device Fingerprint'
    },
    {
      key: 'ip',
      label: 'Cụm IP & Trùng mạng truy cập',
      score: ipScore,
      max: 15,
      evidence: ip ? `IP ${ip} · ${sameIpAlerts} lượt bị chặn, ${uniquePhonesOnIp} SĐT trong cụm` : 'Chưa ghi nhận IP'
    },
    {
      key: 'value',
      label: 'Mức độ Rủi ro Ngân sách thất thoát',
      score: valueScore,
      max: 20,
      evidence: `Ngân sách ước tính bảo vệ: ${fmtMoney(saved)}`
    },
    {
      key: 'rule',
      label: 'Độ nghiêm trọng Quy tắc & Phản ứng hệ thống',
      score: ruleScore,
      max: 15,
      evidence: `${alert.ruleCode || 'RULE'} · Hành động: ${alert.actionTaken || 'Blocked'}${linkedRule ? ` (Ngưỡng ${linkedRule.maxThreshold} lượt/${linkedRule.windowHours}h)` : ''}`
    }
  ]

  return { total, tier, tierCss, factors }
}

export default function FraudAlertDetailPage() {
  const { id } = useParams()
  const nav = useNavigate()

  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)
  const [busyAction, setBusyAction] = useState('')

  const [blockedList, setBlockedList] = useState([])
  const [rulesList, setRulesList] = useState([])
  const [entriesList, setEntriesList] = useState([])
  const [vouchersList, setVouchersList] = useState([])
  const [campaignsList, setCampaignsList] = useState([])

  const [dispositions, setDispositions] = useState(() => loadFraudDispositions())
  const [reviewNote, setReviewNote] = useState('')
  const [ruleForm, setRuleForm] = useState(null)
  const [subTab, setSubTab] = useState('entries') // entries | vouchers

  const decodedId = useMemo(() => decodeURIComponent(id || '').trim(), [id])

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    setTimeout(() => setMsg((cur) => (cur?.text === text ? null : cur)), 5500)
  }, [])

  const loadAll = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const [blRes, rlRes, enRes, voRes, caRes] = await Promise.allSettled([
        api.blockedEntries(),
        api.antiFraudRules(),
        api.entries(),
        api.vouchers(),
        api.campaigns()
      ])
      const unwrap = (r) => (r.status === 'fulfilled' ? toList(r.value?.data) : [])
      setBlockedList(unwrap(blRes))
      setRulesList(unwrap(rlRes))
      setEntriesList(unwrap(enRes))
      setVouchersList(unwrap(voRes))
      setCampaignsList(unwrap(caRes))
    } catch (e) {
      setLoadErr(e.message || 'Không thể tải dữ liệu hồ sơ Anti-Fraud.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  // Resolve whether route targets a BlockedEntry alert or an AntiFraudRule
  const resolved = useMemo(() => {
    const raw = decodedId
    if (!raw) return { mode: 'none', alert: null, rule: null }

    // Explicit rule-* prefix or exact ruleCode match
    if (raw.toLowerCase().startsWith('rule-')) {
      const numPart = raw.slice(5)
      const r = rulesList.find((x) => String(x.id) === numPart)
      if (r) return { mode: 'rule', alert: null, rule: r }
    }

    const byAlertId = blockedList.find(
      (b) => String(b.id) === raw || String(b.entryCode || '').toLowerCase() === raw.toLowerCase()
    )
    if (byAlertId) {
      const matchedRule = rulesList.find(
        (r) => String(r.ruleCode || '').toLowerCase() === String(byAlertId.ruleCode || '').toLowerCase()
      ) || null
      return { mode: 'alert', alert: byAlertId, rule: matchedRule }
    }

    const byRule = rulesList.find(
      (r) => String(r.ruleCode || '').toLowerCase() === raw.toLowerCase() || String(r.id) === raw
    )
    if (byRule) {
      return { mode: 'rule', alert: null, rule: byRule }
    }

    return { mode: 'none', alert: null, rule: null }
  }, [decodedId, blockedList, rulesList])

  const activeAlert = resolved.alert
  const activeRule = resolved.rule
  const isRuleMode = resolved.mode === 'rule'

  // Sync editable rule form when resolved rule changes
  useEffect(() => {
    if (activeRule) {
      setRuleForm({
        ruleCode: activeRule.ruleCode || '',
        ruleName: activeRule.ruleName || '',
        ruleType: activeRule.ruleType ?? 0,
        maxThreshold: activeRule.maxThreshold ?? 5,
        windowHours: activeRule.windowHours ?? 24,
        action: activeRule.action ?? 0,
        isActive: activeRule.isActive ?? true,
        description: activeRule.description || ''
      })
    } else {
      setRuleForm(null)
    }
  }, [activeRule])

  // Cluster alerts (for Alert mode: same phone / device / IP / rule / campaign; for Rule mode: alerts triggered by this rule)
  const clusterAlerts = useMemo(() => {
    if (activeAlert) {
      return blockedList.filter((b) => {
        if (b.id === activeAlert.id) return true
        if (activeAlert.phone && b.phone === activeAlert.phone) return true
        if (activeAlert.deviceFingerprint && b.deviceFingerprint === activeAlert.deviceFingerprint) return true
        if (activeAlert.ipAddress && b.ipAddress === activeAlert.ipAddress) return true
        if (activeAlert.ruleCode && b.ruleCode === activeAlert.ruleCode) return true
        if (activeAlert.campaignCode && b.campaignCode === activeAlert.campaignCode) return true
        return false
      })
    }
    if (activeRule) {
      return blockedList.filter(
        (b) => String(b.ruleCode || '').toLowerCase() === String(activeRule.ruleCode || '').toLowerCase()
      )
    }
    return []
  }, [activeAlert, activeRule, blockedList])

  const clusterSets = useMemo(() => {
    const phones = new Set()
    const devices = new Set()
    const ips = new Set()
    const camps = new Set()
    const source = activeAlert ? [activeAlert, ...clusterAlerts] : clusterAlerts
    source.forEach((b) => {
      if (b.phone) phones.add(b.phone)
      if (b.deviceFingerprint) devices.add(b.deviceFingerprint)
      if (b.ipAddress) ips.add(b.ipAddress)
      if (b.campaignCode) camps.add(b.campaignCode)
    })
    return { phones, devices, ips, camps }
  }, [activeAlert, clusterAlerts])

  const relatedEntries = useMemo(() => {
    if (!activeAlert && !activeRule) return []
    const matched = entriesList.filter((e) => {
      if (e.phone && clusterSets.phones.has(e.phone)) return true
      if (e.deviceFingerprint && clusterSets.devices.has(e.deviceFingerprint)) return true
      if (e.campaignCode && clusterSets.camps.has(e.campaignCode)) return true
      return false
    })
    return matched.slice(0, 40)
  }, [activeAlert, activeRule, entriesList, clusterSets])

  const relatedVouchers = useMemo(() => {
    if (!activeAlert && !activeRule) return []
    const matched = vouchersList.filter((v) => {
      if (v.redeemedPhone && clusterSets.phones.has(v.redeemedPhone)) return true
      if (activeAlert?.entryCode && v.code && String(v.code).toLowerCase() === String(activeAlert.entryCode).toLowerCase()) return true
      if (v.campaignCode && clusterSets.camps.has(v.campaignCode) && v.status === 1) return true
      return false
    })
    return matched.slice(0, 40)
  }, [activeAlert, activeRule, vouchersList, clusterSets])

  const linkedCampaign = useMemo(() => {
    const code = activeAlert?.campaignCode
    if (!code) return null
    return campaignsList.find((c) => String(c.code || '').toLowerCase() === String(code).toLowerCase()) || null
  }, [activeAlert, campaignsList])

  const risk = useMemo(() => {
    if (activeAlert) {
      return computeRiskBreakdown(activeAlert, activeRule, clusterAlerts, relatedEntries, relatedVouchers)
    }
    if (activeRule) {
      const syntheticAlert = clusterAlerts[0] || {
        phone: '',
        deviceFingerprint: '',
        ipAddress: '',
        ruleCode: activeRule.ruleCode,
        actionTaken: activeRule.action === 0 ? 'Blocked' : 'Warned',
        estimatedSavedValue: clusterAlerts.reduce((s, x) => s + Number(x.estimatedSavedValue || 0), 0)
      }
      return computeRiskBreakdown(syntheticAlert, activeRule, clusterAlerts, relatedEntries, relatedVouchers)
    }
    return { total: 0, tier: 'Thấp', tierCss: 'success', factors: [] }
  }, [activeAlert, activeRule, clusterAlerts, relatedEntries, relatedVouchers])

  const alertKey = activeAlert ? `alert-${activeAlert.id}` : activeRule ? `rule-${activeRule.id}` : ''
  const currentDisp = alertKey ? dispositions[alertKey] || null : null
  const dispBadge = dispositionBadgeMeta(currentDisp?.status)

  const totalSavedBudget = useMemo(() => {
    if (activeAlert) return Number(activeAlert.estimatedSavedValue || 0)
    return clusterAlerts.reduce((sum, x) => sum + Number(x.estimatedSavedValue || 0), 0)
  }, [activeAlert, clusterAlerts])

  useVinaPageExport(
    activeAlert || activeRule
      ? {
          title: activeAlert
            ? `Hồ sơ Cảnh báo Gian lận #${activeAlert.id} — ${activeAlert.entryCode || activeAlert.phone}`
            : `Hồ sơ Quy tắc Anti-Fraud ${activeRule.ruleCode}`,
          onExportExcel: () => api.exportTableXlsx({
            title: activeAlert
              ? `Hồ sơ điều tra gian lận #${activeAlert.id} (${activeAlert.campaignCode || 'ALL'})`
              : `Cảnh báo vi phạm theo Quy tắc ${activeRule.ruleCode}`,
            sheetName: 'FraudInvestigation',
            fileName: `MiniPromo-Fraud-${activeAlert ? activeAlert.id : activeRule.ruleCode}.xlsx`,
            columns: [
              { header: 'Mã cảnh báo', key: 'id', width: 12 },
              { header: 'Thời điểm', key: 'createdAt', width: 20 },
              { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
              { header: 'Mã tem / Voucher', key: 'entryCode', width: 18 },
              { header: 'SĐT', key: 'phone', width: 16 },
              { header: 'Thiết bị', key: 'deviceFingerprint', width: 20 },
              { header: 'IP', key: 'ipAddress', width: 16 },
              { header: 'Quy tắc', key: 'ruleCode', width: 16 },
              { header: 'Hành động', key: 'actionTaken', width: 14 },
              { header: 'Bảo vệ (đ)', key: 'estimatedSavedValue', width: 16 }
            ],
            rows: clusterAlerts
          }),
          onExportPdf: () => api.exportTablePdf({
            title: activeAlert
              ? `HỒ SƠ ĐIỀU TRA GIAN LẬN #${activeAlert.id} — ${activeAlert.entryCode || activeAlert.phone}`
              : `HỒ SƠ QUY TẮC ANTI-FRAUD ${activeRule.ruleCode}`,
            subtitle: `Điểm rủi ro: ${risk.total}/100 (${risk.tier}) · Cụm ${clusterAlerts.length} cảnh báo`,
            fileName: `MiniPromo-Fraud-${activeAlert ? activeAlert.id : activeRule.ruleCode}.pdf`,
            columns: [
              { header: 'Chiến dịch', key: 'campaignCode', width: 14 },
              { header: 'Mã tem', key: 'entryCode', width: 16 },
              { header: 'SĐT', key: 'phone', width: 14 },
              { header: 'Thiết bị', key: 'deviceFingerprint', width: 16 },
              { header: 'Hành động', key: 'actionTaken', width: 12 },
              { header: 'Bảo vệ (đ)', key: 'estimatedSavedValue', width: 14 }
            ],
            rows: clusterAlerts
          })
        }
      : null,
    [activeAlert, activeRule, clusterAlerts, risk]
  )

  const handleDisposition = useCallback(async (nextStatus, syncRuleMode = null) => {
    if (!alertKey) return
    setBusyAction(nextStatus)
    try {
      const noteText = reviewNote.trim() || (
        nextStatus === 'Blocked'
          ? 'Xác nhận gian lận: khóa chặt SĐT/Thiết bị và duy trì chế độ chặn ngay (Block).'
          : nextStatus === 'Whitelisted'
            ? 'Xác minh khách hàng / thiết bị hợp lệ, đưa vào danh sách tin cậy (Whitelist).'
            : 'Cảnh báo dương tính giả (False Positive), đóng hồ sơ theo dõi.'
      )

      let backendNote = ''
      if (syncRuleMode === 'enforceBlock' && activeRule) {
        await api.updateAntiFraudRule(activeRule.id, {
          ruleCode: activeRule.ruleCode,
          ruleName: activeRule.ruleName,
          ruleType: Number(activeRule.ruleType),
          maxThreshold: Math.max(1, Number(activeRule.maxThreshold)),
          windowHours: Math.max(1, Number(activeRule.windowHours)),
          action: 0,
          isActive: true,
          description: activeRule.description || ''
        })
        backendNote = ` Đã đồng bộ quy tắc ${activeRule.ruleCode} sang chế độ Chặn ngay (Block).`
        await loadAll()
      } else if (syncRuleMode === 'enforceBlock' && !activeRule && activeAlert) {
        const res = await api.createAntiFraudRule({
          ruleCode: `AF-BLK-${activeAlert.id}`,
          ruleName: `Chặn cụm ${activeAlert.deviceFingerprint || activeAlert.phone || activeAlert.entryCode}`,
          ruleType: activeAlert.deviceFingerprint ? 1 : 0,
          maxThreshold: 1,
          windowHours: 24,
          action: 0,
          isActive: true,
          description: `Tự động siết ngưỡng từ hồ sơ cảnh báo #${activeAlert.id}: ${noteText}`
        })
        backendNote = ` ${res.data?.msg || 'Đã tạo quy tắc chặn mới.'}`
        await loadAll()
      } else if (syncRuleMode === 'relaxWarn' && activeRule) {
        await api.updateAntiFraudRule(activeRule.id, {
          ruleCode: activeRule.ruleCode,
          ruleName: activeRule.ruleName,
          ruleType: Number(activeRule.ruleType),
          maxThreshold: Number(activeRule.maxThreshold),
          windowHours: Number(activeRule.windowHours),
          action: 1,
          isActive: true,
          description: activeRule.description || ''
        })
        backendNote = ` Đã chuyển quy tắc ${activeRule.ruleCode} sang chế độ Cảnh báo (Warn).`
        await loadAll()
      }

      const prevHistory = currentDisp?.history || []
      const updated = saveFraudDisposition(alertKey, {
        status: nextStatus,
        note: noteText,
        updatedAt: new Date().toISOString(),
        history: [
          { status: nextStatus, note: noteText, at: new Date().toISOString() },
          ...prevHistory
        ].slice(0, 10)
      })
      setDispositions(updated)
      setReviewNote('')
      flash(true, `Đã cập nhật trạng thái hồ sơ sang "${dispositionBadgeMeta(nextStatus)?.text || nextStatus}".${backendNote}`)
    } catch (e) {
      flash(false, e.message || 'Không thể cập nhật hành động Anti-Fraud.')
    } finally {
      setBusyAction('')
    }
  }, [alertKey, reviewNote, activeRule, activeAlert, currentDisp, loadAll, flash])

  const handleResetDisposition = useCallback(() => {
    if (!alertKey) return
    const updated = saveFraudDisposition(alertKey, null)
    setDispositions(updated)
    flash(true, 'Đã đặt lại trạng thái điều tra về Chờ xử lý.')
  }, [alertKey, flash])

  const handleSaveRule = useCallback(async () => {
    if (!activeRule || !ruleForm) return
    if (!ruleForm.ruleName.trim()) {
      flash(false, 'Tên quy tắc chống gian lận không được để trống.')
      return
    }
    setBusyAction('saveRule')
    try {
      const r = await api.updateAntiFraudRule(activeRule.id, {
        ruleCode: ruleForm.ruleCode,
        ruleName: ruleForm.ruleName.trim(),
        ruleType: Number(ruleForm.ruleType),
        maxThreshold: Math.max(1, Number(ruleForm.maxThreshold)),
        windowHours: Math.max(1, Number(ruleForm.windowHours)),
        action: Number(ruleForm.action),
        isActive: Boolean(ruleForm.isActive),
        description: ruleForm.description
      })
      flash(true, r.data?.msg || `Đã lưu quy tắc ${activeRule.ruleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusyAction('')
    }
  }, [activeRule, ruleForm, loadAll, flash])

  const handleToggleRuleActive = useCallback(async () => {
    if (!activeRule) return
    setBusyAction('toggleRule')
    try {
      const nextActive = !activeRule.isActive
      await api.updateAntiFraudRule(activeRule.id, {
        ruleCode: activeRule.ruleCode,
        ruleName: activeRule.ruleName,
        ruleType: Number(activeRule.ruleType),
        maxThreshold: Number(activeRule.maxThreshold),
        windowHours: Number(activeRule.windowHours),
        action: Number(activeRule.action),
        isActive: nextActive,
        description: activeRule.description || ''
      })
      flash(true, nextActive ? `Đã kích hoạt quy tắc ${activeRule.ruleCode}.` : `Đã tạm tắt quy tắc ${activeRule.ruleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusyAction('')
    }
  }, [activeRule, loadAll, flash])

  const handleDeleteRule = useCallback(async () => {
    if (!activeRule) return
    if (!confirm(`Xóa vĩnh viễn quy tắc chống gian lận ${activeRule.ruleCode}?`)) return
    setBusyAction('deleteRule')
    try {
      await api.deleteAntiFraudRule(activeRule.id)
      nav('/anti-fraud?tab=rules', { replace: true })
    } catch (e) {
      flash(false, e.message)
      setBusyAction('')
    }
  }, [activeRule, nav, flash])

  if (loading && !activeAlert && !activeRule) {
    return (
      <div className="card muted" data-no-row-detail="true">
        Đang tải hồ sơ điều tra Anti-Fraud #{decodedId}…
      </div>
    )
  }

  if (loadErr || (!activeAlert && !activeRule)) {
    return (
      <div className="card" data-no-row-detail="true">
        <Flash msg={{ ok: false, text: loadErr || `Không tìm thấy hồ sơ cảnh báo hoặc quy tắc Anti-Fraud "${decodedId}".` }} />
        <button type="button" className="btn sm" onClick={() => nav('/anti-fraud')}>
          ← Quay lại Trung tâm Anti-Fraud
        </button>
      </div>
    )
  }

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
              onClick={() => nav(isRuleMode ? '/anti-fraud?tab=rules' : '/anti-fraud?tab=blocked')}
            >
              ← Quay lại Anti-Fraud &amp; Nhật ký chặn
            </button>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
              <h1 className="card-title" style={{ margin: 0, fontSize: 20 }}>
                {activeAlert
                  ? `Hồ sơ Cảnh báo Gian lận #${activeAlert.id} — ${activeAlert.entryCode || activeAlert.phone || activeAlert.ruleCode}`
                  : `Hồ sơ Quy tắc Anti-Fraud ${activeRule.ruleCode} — ${activeRule.ruleName}`}
              </h1>
              {activeAlert ? (
                <Badge
                  text={activeAlert.actionTaken || 'Blocked'}
                  css={activeAlert.actionTaken === 'Blocked' ? 'danger' : 'warning'}
                />
              ) : (
                <Badge
                  text={activeRule.isActive ? 'Đang bật' : 'Đã tắt'}
                  css={activeRule.isActive ? 'success' : 'secondary'}
                />
              )}
              <Badge text={`Risk ${risk.total}/100 · ${risk.tier}`} css={risk.tierCss} />
              {dispBadge && <Badge text={dispBadge.text} css={dispBadge.css} />}
            </div>
            <div className="muted" style={{ marginTop: 4, fontSize: 12.5 }}>
              {activeAlert
                ? `Chiến dịch: ${activeAlert.campaignCode || '—'} · Quy tắc: ${activeAlert.ruleCode || '—'} (${activeAlert.ruleName}) · Phát hiện lúc: ${fmtDateTime(activeAlert.createdAt)}`
                : `Loại kiểm soát: ${activeRule.ruleTypeText} · Ngưỡng: ${activeRule.maxThreshold} lượt / ${activeRule.windowHours} giờ · Xử lý: ${activeRule.actionText}`}
            </div>
          </div>

          <div className="row" style={{ gap: 8, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
            {activeAlert ? (
              <>
                <button
                  type="button"
                  className="btn danger sm"
                  disabled={!!busyAction}
                  onClick={() => handleDisposition('Blocked', 'enforceBlock')}
                >
                  <Icon name="shield" size={14} /> {busyAction === 'Blocked' ? 'Đang khóa...' : 'Chặn & Siết ngưỡng'}
                </button>
                <button
                  type="button"
                  className="btn success sm"
                  disabled={!!busyAction}
                  onClick={() => handleDisposition('Whitelisted')}
                >
                  Whitelist
                </button>
                <button
                  type="button"
                  className="btn gray sm"
                  disabled={!!busyAction}
                  onClick={() => handleDisposition('Dismissed')}
                >
                  Bỏ qua (Dismiss)
                </button>
              </>
            ) : (
              <>
                <button
                  type="button"
                  className={`btn ${activeRule.isActive ? 'warning' : 'success'} sm`}
                  disabled={!!busyAction}
                  onClick={handleToggleRuleActive}
                >
                  {activeRule.isActive ? 'Tạm tắt quy tắc' : 'Kích hoạt lại'}
                </button>
                <button
                  type="button"
                  className="btn danger sm"
                  disabled={!!busyAction}
                  onClick={handleDeleteRule}
                >
                  <Icon name="trash" size={14} /> Xóa quy tắc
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
            <span className="kpi-label">Điểm Rủi ro Gian lận (Risk Score)</span>
            <div className="kpi-icon"><Icon name="shield" size={16} /></div>
          </div>
          <div className="kpi-val tnum" style={{ color: risk.total >= 80 ? 'var(--err)' : risk.total >= 60 ? 'var(--warn)' : 'var(--ok)' }}>
            {risk.total} / 100
          </div>
          <div className="prog-track" style={{ marginTop: 4 }}>
            <div
              className="prog-fill"
              style={{
                width: `${risk.total}%`,
                background: risk.total >= 80 ? 'var(--err)' : risk.total >= 60 ? 'var(--warn)' : 'var(--ok)'
              }}
            />
          </div>
          <div className="kpi-sub"><span>Mức độ: <strong>{risk.tier}</strong></span></div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Ngân sách Bảo vệ ước tính</span>
            <div className="kpi-icon"><Icon name="bar" size={16} /></div>
          </div>
          <div className="kpi-val tnum" style={{ color: 'var(--ok)', fontSize: 19 }}>
            {fmtMoney(totalSavedBudget)}
          </div>
          <div className="kpi-sub">
            <span>{activeAlert ? `Chiến dịch ${activeAlert.campaignCode || '—'}` : `${clusterAlerts.length} lượt bị chặn theo quy tắc`}</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Cụm Thiết bị / IP / SĐT liên quan</span>
            <div className="kpi-icon"><Icon name="org" size={16} /></div>
          </div>
          <div className="kpi-val tnum">{clusterAlerts.length} cảnh báo</div>
          <div className="kpi-sub">
            <span>{clusterSets.phones.size} SĐT · {clusterSets.devices.size} thiết bị · {clusterSets.ips.size} IP</span>
          </div>
        </div>

        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Giao dịch Nghi vấn liên đới</span>
            <div className="kpi-icon"><Icon name="ticket" size={16} /></div>
          </div>
          <div className="kpi-val tnum">{relatedEntries.length + relatedVouchers.length}</div>
          <div className="kpi-sub">
            <span>{relatedEntries.length} lượt quay · {relatedVouchers.length} voucher</span>
          </div>
        </div>
      </div>

      {/* Main 2-column Dossier & Triage Console */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(360px, 100%), 1fr))', gap: 14, marginBottom: 16, alignItems: 'start' }}>
        {/* Left: Anomaly Investigation Dossier + Risk Score Breakdown */}
        <div style={{ display: 'grid', gap: 14, minWidth: 0 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">1. Hồ sơ Điều tra Bất thường (Investigation Dossier)</h2>
              {linkedCampaign && (
                <button
                  type="button"
                  className="btn ghost xs"
                  onClick={() => nav(`/campaigns/${encodeURIComponent(linkedCampaign.code)}`)}
                >
                  Mở Chiến dịch {linkedCampaign.code} ›
                </button>
              )}
            </div>

            {activeAlert ? (
              <>
                <div className="dl">
                  <div className="dl-item"><span className="k">Mã cảnh báo</span><span className="v mono">#{activeAlert.id}</span></div>
                  <div className="dl-item"><span className="k">Thời điểm phát hiện</span><span className="v tnum">{fmtDateTime(activeAlert.createdAt)}</span></div>
                  <div className="dl-item"><span className="k">Chiến dịch</span><span className="v mono">{activeAlert.campaignCode || '—'}</span></div>
                  <div className="dl-item"><span className="k">Mã tem / Voucher</span><span className="v mono">{activeAlert.entryCode || '—'}</span></div>
                  <div className="dl-item"><span className="k">Số điện thoại</span><span className="v mono">{activeAlert.phone || '—'}</span></div>
                  <div className="dl-item"><span className="k">Device Fingerprint</span><span className="v mono">{activeAlert.deviceFingerprint || '—'}</span></div>
                  <div className="dl-item"><span className="k">Địa chỉ IP</span><span className="v mono">{activeAlert.ipAddress || '—'}</span></div>
                  <div className="dl-item"><span className="k">Quy tắc kích hoạt</span><span className="v mono">{activeAlert.ruleCode || '—'}</span></div>
                </div>
                <div style={{ padding: '10px 12px', borderRadius: 8, background: 'var(--err-bg)', border: '1px solid var(--err-border)', color: '#991b1b', fontSize: 13 }}>
                  <strong>Lý do hệ thống chặn / cảnh báo:</strong> {activeAlert.reason || 'Vượt ngưỡng kiểm soát chống gian lận.'}
                </div>
              </>
            ) : (
              <div className="dl" style={{ marginBottom: 0 }}>
                <div className="dl-item"><span className="k">Mã quy tắc</span><span className="v mono">{activeRule.ruleCode}</span></div>
                <div className="dl-item"><span className="k">Loại kiểm soát</span><span className="v">{activeRule.ruleTypeText}</span></div>
                <div className="dl-item"><span className="k">Ngưỡng tối đa</span><span className="v tnum">{activeRule.maxThreshold} lượt</span></div>
                <div className="dl-item"><span className="k">Cửa sổ thời gian</span><span className="v tnum">{activeRule.windowHours} giờ</span></div>
                <div className="dl-item"><span className="k">Chế độ xử lý</span><span className="v">{activeRule.actionText}</span></div>
                <div className="dl-item"><span className="k">Cập nhật gần nhất</span><span className="v tnum">{fmtDateTime(activeRule.updatedAt)}</span></div>
              </div>
            )}
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">2. Phân tích Thành phần Điểm Rủi ro (Risk Score Breakdown)</h2>
              <Badge text={`${risk.total} / 100 điểm`} css={risk.tierCss} />
            </div>
            <div style={{ display: 'grid', gap: 11 }}>
              {risk.factors.map((ft) => {
                const pct = ft.max > 0 ? Math.round((ft.score / ft.max) * 100) : 0
                const barColor = pct >= 75 ? 'var(--err)' : pct >= 50 ? 'var(--warn)' : 'var(--ok)'
                return (
                  <div key={ft.key} style={{ padding: '9px 11px', borderRadius: 8, background: 'var(--surface-subtle)', border: '1px solid var(--border)' }}>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                      <strong style={{ fontSize: 12.5 }}>{ft.label}</strong>
                      <span className="mono tnum" style={{ fontWeight: 700, color: barColor, fontSize: 12 }}>
                        {ft.score} / {ft.max}
                      </span>
                    </div>
                    <div className="prog-track" style={{ marginBottom: 5 }}>
                      <div className="prog-fill" style={{ width: `${pct}%`, background: barColor }} />
                    </div>
                    <div className="muted" style={{ fontSize: 11.5 }}>{ft.evidence}</div>
                  </div>
                )
              })}
            </div>
          </div>
        </div>

        {/* Right: Triage Actions + Linked Anti-Fraud Rule Editor */}
        <div style={{ display: 'grid', gap: 14, minWidth: 0 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">3. Quyết định Xử lý (Block / Whitelist / Dismiss)</h2>
              {currentDisp && (
                <button type="button" className="btn ghost xs" onClick={handleResetDisposition}>
                  Đặt lại
                </button>
              )}
            </div>

            {currentDisp && (
              <div style={{ marginBottom: 12, padding: '10px 12px', borderRadius: 8, background: 'var(--surface-subtle)', border: '1px solid var(--border)' }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                  <Badge text={dispBadge?.text || currentDisp.status} css={dispBadge?.css || 'info'} />
                  <span className="muted tnum" style={{ fontSize: 11 }}>{fmtDateTime(currentDisp.updatedAt)}</span>
                </div>
                <div style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>{currentDisp.note}</div>
              </div>
            )}

            <Field label="Ghi chú thẩm định của chuyên viên kiểm soát gian lận">
              <textarea
                rows={3}
                placeholder="Nhập lý do chặn vĩnh viễn, bằng chứng xác minh Whitelist hoặc lý do bỏ qua cảnh báo..."
                value={reviewNote}
                onChange={(e) => setReviewNote(e.target.value)}
              />
            </Field>

            <div className="row" style={{ gap: 8, marginTop: 12, flexWrap: 'wrap' }}>
              <button
                type="button"
                className="btn danger sm"
                disabled={!!busyAction}
                onClick={() => handleDisposition('Blocked', 'enforceBlock')}
              >
                <Icon name="shield" size={14} /> Chặn &amp; Siết Quy tắc (Block)
              </button>
              <button
                type="button"
                className="btn success sm"
                disabled={!!busyAction}
                onClick={() => handleDisposition('Whitelisted')}
              >
                Đưa vào Whitelist
              </button>
              {activeRule && activeRule.action === 0 && (
                <button
                  type="button"
                  className="btn warning sm"
                  disabled={!!busyAction}
                  onClick={() => handleDisposition('Whitelisted', 'relaxWarn')}
                >
                  Whitelist &amp; Nới sang Warn
                </button>
              )}
              <button
                type="button"
                className="btn gray sm"
                disabled={!!busyAction}
                onClick={() => handleDisposition('Dismissed')}
              >
                Bỏ qua (Dismiss)
              </button>
            </div>

            {currentDisp?.history?.length > 0 && (
              <div style={{ marginTop: 14, paddingTop: 10, borderTop: '1px solid var(--border)' }}>
                <div style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--text-muted)', textTransform: 'uppercase', marginBottom: 6 }}>
                  Nhật ký quyết định xử lý ({currentDisp.history.length})
                </div>
                <div style={{ display: 'grid', gap: 6 }}>
                  {currentDisp.history.slice(0, 4).map((h, i) => {
                    const meta = dispositionBadgeMeta(h.status)
                    return (
                      <div key={i} className="row" style={{ justifyContent: 'space-between', fontSize: 12, alignItems: 'flex-start' }}>
                        <div style={{ flex: 1, minWidth: 0 }}>
                          <Badge text={meta?.text || h.status} css={meta?.css || 'secondary'} />{' '}
                          <span style={{ color: 'var(--text-secondary)' }}>{h.note}</span>
                        </div>
                        <span className="muted tnum" style={{ fontSize: 11, flexShrink: 0 }}>{fmtDateTime(h.at)}</span>
                      </div>
                    )
                  })}
                </div>
              </div>
            )}
          </div>

          {/* Inline Anti-Fraud Rule Configuration */}
          {ruleForm && activeRule && (
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">4. Cấu hình Quy tắc Anti-Fraud liên kết ({activeRule.ruleCode})</h2>
                <Badge text={activeRule.isActive ? 'Đang bật' : 'Đã tắt'} css={activeRule.isActive ? 'success' : 'secondary'} />
              </div>
              <div className="form-grid">
                <Field label="Mã quy tắc">
                  <input disabled value={ruleForm.ruleCode} />
                </Field>
                <Field label="Tên quy tắc *">
                  <input value={ruleForm.ruleName} onChange={(e) => setRuleForm({ ...ruleForm, ruleName: e.target.value })} />
                </Field>
                <Field label="Loại kiểm soát">
                  <select value={ruleForm.ruleType} onChange={(e) => setRuleForm({ ...ruleForm, ruleType: Number(e.target.value) })}>
                    {FRAUD_TYPES.map((ft) => <option key={ft.value} value={ft.value}>{ft.label}</option>)}
                  </select>
                </Field>
                <Field label="Ngưỡng tối đa (lượt)">
                  <input type="number" min="1" value={ruleForm.maxThreshold} onChange={(e) => setRuleForm({ ...ruleForm, maxThreshold: e.target.value })} />
                </Field>
                <Field label="Cửa sổ (giờ)">
                  <input type="number" min="1" value={ruleForm.windowHours} onChange={(e) => setRuleForm({ ...ruleForm, windowHours: e.target.value })} />
                </Field>
                <Field label="Hành động khi vi phạm">
                  <select value={ruleForm.action} onChange={(e) => setRuleForm({ ...ruleForm, action: Number(e.target.value) })}>
                    <option value={0}>Chặn ngay (Block)</option>
                    <option value={1}>Ghi cảnh báo (Warn)</option>
                  </select>
                </Field>
              </div>
              <div style={{ marginTop: 10 }}>
                <Field label="Mô tả chi tiết">
                  <textarea rows={2} value={ruleForm.description} onChange={(e) => setRuleForm({ ...ruleForm, description: e.target.value })} />
                </Field>
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 12 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={ruleForm.isActive}
                    onChange={(e) => setRuleForm({ ...ruleForm, isActive: e.target.checked })}
                  />
                  <span>Kích hoạt quy tắc này</span>
                </label>
                <button type="button" className="btn sm" disabled={busyAction === 'saveRule'} onClick={handleSaveRule}>
                  {busyAction === 'saveRule' ? 'Đang lưu...' : 'Lưu cập nhật Quy tắc'}
                </button>
              </div>
            </div>
          )}
        </div>
      </div>

      {/* Device / IP / Customer Cluster Card */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title">5. Cụm Thiết bị / IP / Khách hàng Liên quan (Device · IP · Customer Cluster · {clusterAlerts.length})</h2>
          <div className="row" style={{ gap: 6 }}>
            <span className="pill">SĐT: {clusterSets.phones.size}</span>
            <span className="pill">Thiết bị: {clusterSets.devices.size}</span>
            <span className="pill">IP: {clusterSets.ips.size}</span>
            <span className="pill">Chiến dịch: {clusterSets.camps.size}</span>
          </div>
        </div>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>ID</th>
                <th>Thời điểm</th>
                <th>Chiến dịch</th>
                <th>Mã tem / Voucher</th>
                <th>SĐT</th>
                <th>Thiết bị</th>
                <th>IP</th>
                <th>Quy tắc</th>
                <th>Hành động</th>
                <th className="right">Bảo vệ</th>
                <th className="right">Điều tra</th>
              </tr>
            </thead>
            <tbody>
              {clusterAlerts.map((b) => {
                const isCurrent = activeAlert && b.id === activeAlert.id
                const rowDisp = dispositionBadgeMeta(dispositions[`alert-${b.id}`]?.status)
                return (
                  <tr
                    key={b.id}
                    className="clickable"
                    data-no-row-detail="true"
                    style={isCurrent ? { background: 'var(--brand-soft)' } : undefined}
                    onClick={() => nav(`/fraud-alerts/${b.id}`)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>#{b.id}{isCurrent ? ' ★' : ''}</td>
                    <td className="tnum muted">{fmtDateTime(b.createdAt)}</td>
                    <td className="mono" style={{ fontWeight: 600 }}>{b.campaignCode || '—'}</td>
                    <td className="mono">{b.entryCode || '—'}</td>
                    <td className="mono">{b.phone || '—'}</td>
                    <td className="mono">{b.deviceFingerprint || '—'}</td>
                    <td className="mono muted">{b.ipAddress || '—'}</td>
                    <td className="mono">{b.ruleCode || b.ruleName}</td>
                    <td>
                      <div className="row" style={{ gap: 4 }}>
                        <Badge text={b.actionTaken} css={b.actionTaken === 'Blocked' ? 'danger' : 'warning'} />
                        {rowDisp && <Badge text={rowDisp.text} css={rowDisp.css} />}
                      </div>
                    </td>
                    <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(b.estimatedSavedValue)}</td>
                    <td className="right" onClick={(e) => e.stopPropagation()}>
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/fraud-alerts/${b.id}`)}>
                        {isCurrent ? 'Đang xem' : 'Mở hồ sơ ›'}
                      </button>
                    </td>
                  </tr>
                )
              })}
              {clusterAlerts.length === 0 && (
                <tr><td colSpan={11} className="muted center" style={{ padding: 18 }}>Chưa có cảnh báo vi phạm nào trong cụm này.</td></tr>
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Suspicious Redemptions / Orders / Play Entries */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title">6. Lượt chơi, Đổi Voucher &amp; Đơn hàng Nghi vấn liên đới</h2>
          <div className="tabs" style={{ marginBottom: 0 }}>
            <button type="button" className={`tab-btn ${subTab === 'entries' ? 'active' : ''}`} onClick={() => setSubTab('entries')}>
              Lượt quay &amp; Tem QR ({relatedEntries.length})
            </button>
            <button type="button" className={`tab-btn ${subTab === 'vouchers' ? 'active' : ''}`} onClick={() => setSubTab('vouchers')}>
              Đổi Voucher &amp; Đơn hàng ({relatedVouchers.length})
            </button>
          </div>
        </div>

        {subTab === 'entries' ? (
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead>
                <tr>
                  <th>Thời gian</th>
                  <th>Chiến dịch</th>
                  <th>Mã tem</th>
                  <th>Khách hàng</th>
                  <th>SĐT</th>
                  <th>Thiết bị</th>
                  <th>Kết quả</th>
                  <th>Giải thưởng</th>
                  <th>Trạng thái trao</th>
                </tr>
              </thead>
              <tbody>
                {relatedEntries.map((en) => (
                  <tr key={en.id} data-no-row-detail="true">
                    <td className="tnum muted">{fmtDateTime(en.createdAt)}</td>
                    <td className="mono" style={{ fontWeight: 600 }}>{en.campaignCode || '—'}</td>
                    <td className="mono">{en.code}</td>
                    <td>{en.customerName || '—'}</td>
                    <td className="mono">{en.phone || '—'}</td>
                    <td className="mono muted">{en.deviceFingerprint || '—'}</td>
                    <td><Badge text={en.win ? 'Trúng' : 'Không trúng'} css={en.win ? 'success' : 'secondary'} /></td>
                    <td>{en.prizeName || '—'}</td>
                    <td><Badge text={en.claimText || '—'} css={en.claim === 2 ? 'success' : en.claim === 1 ? 'warning' : 'secondary'} /></td>
                  </tr>
                ))}
                {relatedEntries.length === 0 && (
                  <tr><td colSpan={9} className="muted center" style={{ padding: 18 }}>Không có lượt quay / tem QR trùng khớp trong cụm.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        ) : (
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead>
                <tr>
                  <th>Mã Voucher</th>
                  <th>Chiến dịch</th>
                  <th>Khách đổi</th>
                  <th>SĐT</th>
                  <th>Mã đơn hàng</th>
                  <th className="right">Giá trị đơn</th>
                  <th className="right">Giảm thực tế</th>
                  <th>Trạng thái</th>
                  <th>Thời điểm đổi</th>
                </tr>
              </thead>
              <tbody>
                {relatedVouchers.map((v) => (
                  <tr key={v.id} data-no-row-detail="true">
                    <td className="mono" style={{ fontWeight: 700 }}>{v.code}</td>
                    <td className="mono">{v.campaignCode || '—'}</td>
                    <td>{v.redeemedBy || '—'}</td>
                    <td className="mono">{v.redeemedPhone || '—'}</td>
                    <td className="mono">{v.redeemedOrderRef || '—'}</td>
                    <td className="right tnum">{v.redeemedOrderAmount ? fmtMoney(v.redeemedOrderAmount) : '—'}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>
                      {fmtMoney(v.actualDiscountApplied ?? v.discountValue)}
                    </td>
                    <td><Badge text={v.statusText || '—'} css={v.statusCss || 'secondary'} /></td>
                    <td className="tnum muted">{fmtDateTime(v.redeemedAt || v.createdAt)}</td>
                  </tr>
                ))}
                {relatedVouchers.length === 0 && (
                  <tr><td colSpan={9} className="muted center" style={{ padding: 18 }}>Không có giao dịch đổi Voucher nghi vấn liên đới.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}
