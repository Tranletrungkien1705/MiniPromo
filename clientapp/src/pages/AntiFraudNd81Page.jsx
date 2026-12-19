import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { api, fmtDate, fmtDateTime, fmtMoney } from '../api'
import { Badge, Field, Modal, Pager } from '../components/Ui'
import {
  useVinaPageExport,
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable
} from '../vinacore-ui'

const ALERT_STATUS_META = {
  Open: { label: 'Cảnh báo mở', css: 'danger' },
  Investigating: { label: 'Đang rà soát', css: 'warning' },
  Blocked: { label: 'Đã chặn thiết bị', css: 'dark' },
  Dismissed: { label: 'Bỏ qua', css: 'secondary' }
}

const RULE_TYPE_META = {
  DeviceFingerprint: { label: 'Trùng Device Fingerprint', css: 'danger' },
  VelocityCap: { label: 'Vượt Velocity Cap (>5 mã/giờ)', css: 'warning' },
  DuplicateIdPhone: { label: 'Trùng CCCD/SĐT ảo', css: 'primary' }
}

const FILING_STATUS_META = {
  Draft: { label: 'Nháp', css: 'secondary' },
  Submitted: { label: 'Đã nộp Sở CT', css: 'info' },
  Approved: { label: 'Đã xác nhận', css: 'success' },
  NeedSupplement: { label: 'Cần bổ sung', css: 'warning' }
}

const AUDIT_FIELD_LABELS = {
  status: 'Trạng thái cảnh báo',
  blockReason: 'Lý do chặn thiết bị / SĐT',
  blockedBy: 'Người thực hiện chặn',
  blockedAtUtc: 'Thời điểm chặn',
  deviceFingerprint: 'Device Fingerprint',
  phoneBlocked: 'SĐT bị chặn',
  riskScore: 'Điểm rủi ro',
  dossierCode: 'Mã hồ sơ Sở CT',
  campaignCode: 'Mã chiến dịch',
  discountPercent: 'Mức giảm giá (%)',
  maxAllowedPercent: 'Trần tối đa NĐ 81/128 (%)',
  isConcentratedPromo: 'Đợt KM tập trung (trần 100%)',
  complianceStatus: 'Trạng thái tuân thủ',
  filingStatus: 'Trạng thái nộp hồ sơ'
}

export default function AntiFraudNd81Page() {
  const outlet = useOutletContext() || {}
  const flash = outlet.flash || (() => {})

  const [mode, setMode] = useState('alerts') // 'alerts' | 'dossiers'
  const [summary, setSummary] = useState(null)
  const [alertsRes, setAlertsRes] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [dossiersRes, setDossiersRes] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [loading, setLoading] = useState(true)
  const [busyId, setBusyId] = useState(null)

  // Filters
  const [q, setQ] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [ruleFilter, setRuleFilter] = useState('all')
  const [minRisk, setMinRisk] = useState(0)
  const [concentratedOnly, setConcentratedOnly] = useState(false)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Bulk selection
  const [selectedAlertIds, setSelectedAlertIds] = useState([])
  const [batchBusy, setBatchBusy] = useState(false)

  // Modals & Audit Diff Drawer
  const [blockTarget, setBlockTarget] = useState(null)
  const [blockForm, setBlockForm] = useState({ reason: '', blockPhoneAlso: true })

  const [dossierModalOpen, setDossierModalOpen] = useState(false)
  const [dossierError, setDossierError] = useState('')
  const [dossierForm, setDossierForm] = useState({
    campaignCode: 'TET2026-SALE',
    programName: '',
    filingType: 'ThongBao',
    authorityName: 'Sở Công Thương TP.HCM',
    provinceScope: '1 Tỉnh/TP',
    isConcentratedPromo: false,
    discountPercent: 45,
    totalPromoValue: 250000000,
    startDate: new Date().toISOString().slice(0, 10),
    endDate: new Date(Date.now() + 20 * 86400000).toISOString().slice(0, 10),
    notes: ''
  })

  const [auditState, setAuditState] = useState({ open: false, title: '', subtitle: '', entries: [] })

  const loadData = useCallback(async () => {
    setLoading(true)
    try {
      const alertQuery = {
        page: mode === 'alerts' ? page : 1,
        pageSize,
        q: mode === 'alerts' ? q : '',
        status: mode === 'alerts' && statusFilter !== 'all' ? statusFilter : '',
        ruleType: mode === 'alerts' && ruleFilter !== 'all' ? ruleFilter : '',
        minRisk: mode === 'alerts' && minRisk > 0 ? minRisk : ''
      }
      const dossierQuery = {
        page: mode === 'dossiers' ? page : 1,
        pageSize,
        q: mode === 'dossiers' ? q : '',
        filingStatus: mode === 'dossiers' && statusFilter !== 'all' ? statusFilter : '',
        concentratedOnly: mode === 'dossiers' && concentratedOnly ? 'true' : ''
      }

      const [sumR, aR, dR] = await Promise.all([
        api.afNd81Summary(),
        api.afNd81Alerts(alertQuery),
        api.afNd81Dossiers(dossierQuery)
      ])
      setSummary(sumR.data)
      setAlertsRes(aR.data)
      setDossiersRes(dR.data)
    } catch (err) {
      flash(false, err.message)
    } finally {
      setLoading(false)
    }
  }, [mode, page, pageSize, q, statusFilter, ruleFilter, minRisk, concentratedOnly, flash])

  useEffect(() => {
    loadData()
  }, [loadData])

  const openAuditDrawer = (title, subtitle, entries) => {
    setAuditState({
      open: true,
      title,
      subtitle,
      entries: Array.isArray(entries) ? entries : []
    })
  }

  const handleBlockDevice = async (e) => {
    e.preventDefault()
    if (!blockTarget) return
    setBusyId(`blk-${blockTarget.id}`)
    try {
      const r = await api.afNd81BlockDevice(blockTarget.id, blockForm)
      flash(true, r.data?.message || 'Đã chặn thiết bị thành công.')
      setBlockTarget(null)
      await loadData()
      if (r.data?.item?.auditTrail?.length) {
        openAuditDrawer(
          `Audit Diff · ${r.data.item.alertCode}`,
          `Fingerprint ${r.data.blockedFingerprint} · SĐT ${r.data.blockedPhone}`,
          r.data.item.auditTrail
        )
      }
    } catch (err) {
      flash(false, err.message)
    } finally {
      setBusyId(null)
    }
  }

  const handleBatchBlock = async () => {
    if (selectedAlertIds.length === 0) return
    setBatchBusy(true)
    try {
      const r = await api.afNd81BatchBlock({
        ids: selectedAlertIds,
        reason: 'Chặn hàng loạt từ bộ lọc Anti-Fraud Voucher Guard (trùng thiết bị / vượt velocity cap)'
      })
      flash(true, r.data?.message || `Đã chặn ${r.data?.blockedCount || 0} thiết bị gian lận.`)
      setSelectedAlertIds([])
      await loadData()
      if (r.data?.auditEntries?.length) {
        openAuditDrawer(
          `Audit Diff · Chặn hàng loạt (${r.data.blockedCount} thiết bị)`,
          'Khóa đồng loạt Device Fingerprint & SĐT lạm dụng voucher',
          r.data.auditEntries
        )
      }
    } catch (err) {
      flash(false, err.message)
    } finally {
      setBatchBusy(false)
    }
  }

  const handleCreateDossier = async (e) => {
    e.preventDefault()
    setDossierError('')
    setBusyId('create-dossier')
    try {
      const payload = {
        ...dossierForm,
        discountPercent: Number(dossierForm.discountPercent),
        totalPromoValue: Number(dossierForm.totalPromoValue)
      }
      const r = await api.afNd81CreateDossier(payload)
      flash(true, r.data?.message || 'Đã tạo hồ sơ Sở Công Thương NĐ 81/128.')
      setDossierModalOpen(false)
      setMode('dossiers')
      await loadData()
      if (r.data?.item?.auditTrail?.length) {
        openAuditDrawer(
          `Audit Diff · ${r.data.item.dossierCode}`,
          `${r.data.item.programName} · ${r.data.item.decreeRef}`,
          r.data.item.auditTrail
        )
      }
    } catch (err) {
      setDossierError(err.message)
      flash(false, err.message)
    } finally {
      setBusyId(null)
    }
  }

  const toggleAlertCheck = (id) => {
    setSelectedAlertIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]))
  }

  const allAlertsChecked = (alertsRes.items || []).length > 0 && (alertsRes.items || []).every((a) => selectedAlertIds.includes(a.id))

  const toggleAllAlerts = () => {
    if (allAlertsChecked) setSelectedAlertIds([])
    else setSelectedAlertIds((alertsRes.items || []).map((a) => a.id))
  }

  // Register Excel & PDF export handlers in topbar
  useVinaPageExport(
    mode === 'alerts'
      ? {
          title: 'Cảnh báo Gian lận Voucher (Anti-Fraud Guard)',
          onExportExcel: () =>
            api.exportTableXlsx({
              title: 'Cảnh báo Gian lận Voucher (Anti-Fraud Guard)',
              sheetName: 'AntiFraudAlerts',
              fileName: 'minipromo-antifraud-alerts.xlsx',
              columns: [
                { header: 'Mã cảnh báo', key: 'alertCode', width: 16 },
                { header: 'Loại vi phạm', key: 'ruleLabel', width: 28 },
                { header: 'Chiến dịch', key: 'campaignCode', width: 15 },
                { header: 'Mã Voucher', key: 'voucherCode', width: 16 },
                { header: 'SĐT', key: 'phone', width: 14 },
                { header: 'Device Fingerprint', key: 'deviceFingerprint', width: 20 },
                { header: 'Tốc độ (mã/h)', key: 'hitCountPerHour', width: 14 },
                { header: 'Điểm rủi ro', key: 'riskScore', width: 12 },
                { header: 'Thiệt hại ước tính', key: 'estimatedLoss', width: 18 },
                { header: 'Trạng thái', key: 'status', width: 14 }
              ],
              rows: alertsRes.items || []
            }),
          onExportPdf: () =>
            api.exportTablePdf({
              title: 'CẢNH BÁO GIAN LẬN VOUCHER (ANTI-FRAUD GUARD)',
              subtitle: `Trang ${alertsRes.page} · Tổng ${alertsRes.total} cảnh báo`,
              fileName: 'minipromo-antifraud-alerts.pdf',
              columns: [
                { header: 'Mã CB', key: 'alertCode', width: 14 },
                { header: 'Loại vi phạm', key: 'ruleLabel', width: 24 },
                { header: 'Voucher', key: 'voucherCode', width: 14 },
                { header: 'SĐT', key: 'phone', width: 13 },
                { header: 'Rủi ro', key: 'riskScore', width: 10 },
                { header: 'Trạng thái', key: 'status', width: 13 }
              ],
              rows: alertsRes.items || []
            })
        }
      : {
          title: 'Hồ sơ Sở Công Thương NĐ 81/2018 & NĐ 128/2024',
          onExportExcel: () =>
            api.exportTableXlsx({
              title: 'Hồ sơ Sở Công Thương theo NĐ 81/2018 & NĐ 128/2024/NĐ-CP',
              sheetName: 'HoSoND81_128',
              fileName: 'minipromo-hoso-nd81-128.xlsx',
              columns: [
                { header: 'Mã hồ sơ', key: 'dossierCode', width: 18 },
                { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
                { header: 'Tên chương trình', key: 'programName', width: 32 },
                { header: 'Cơ quan tiếp nhận', key: 'authorityName', width: 28 },
                { header: 'Giảm giá (%)', key: 'discountPercent', width: 14 },
                { header: 'Trần NĐ 81/128 (%)', key: 'maxAllowedPercent', width: 16 },
                { header: 'Tổng giá trị KM', key: 'totalPromoValue', width: 18 },
                { header: 'Trạng thái', key: 'filingStatus', width: 15 }
              ],
              rows: dossiersRes.items || []
            }),
          onExportPdf: () =>
            api.exportTablePdf({
              title: 'HỒ SƠ SỞ CÔNG THƯƠNG NĐ 81/2018 & NĐ 128/2024',
              subtitle: `Trang ${dossiersRes.page} · Tổng ${dossiersRes.total} hồ sơ`,
              fileName: 'minipromo-hoso-nd81-128.pdf',
              columns: [
                { header: 'Mã HS', key: 'dossierCode', width: 16 },
                { header: 'Chương trình', key: 'programName', width: 28 },
                { header: 'Cơ quan', key: 'authorityName', width: 22 },
                { header: 'Giảm %', key: 'discountPercent', width: 10 },
                { header: 'Trần %', key: 'maxAllowedPercent', width: 10 },
                { header: 'Trạng thái', key: 'filingStatus', width: 13 }
              ],
              rows: dossiersRes.items || []
            })
        },
    [mode, alertsRes, dossiersRes]
  )

  const kpiItems = useMemo(() => [
    {
      key: 'open_alerts',
      label: 'Cảnh báo gian lận đang mở',
      value: summary?.openAlerts ?? 0,
      tone: 'danger',
      delta: `${summary?.highRiskAlerts ?? 0} rủi ro >= 85`,
      deltaType: 'up',
      subtext: `Rủi ro ước tính: ${fmtMoney(summary?.atRiskLoss ?? 0)}`,
      onClick: () => { setMode('alerts'); setStatusFilter('Active'); setRuleFilter('all'); setMinRisk(0); setPage(1) }
    },
    {
      key: 'blocked',
      label: 'Thiết bị / SĐT đã chặn',
      value: summary?.blockedAlerts ?? 0,
      tone: 'success',
      delta: fmtMoney(summary?.preventedLoss ?? 0),
      deltaType: 'up',
      subtext: 'Thiệt hại đã ngăn chặn',
      onClick: () => { setMode('alerts'); setStatusFilter('Blocked'); setRuleFilter('all'); setMinRisk(0); setPage(1) }
    },
    {
      key: 'dossiers',
      label: 'Hồ sơ Sở Công Thương NĐ 81/128',
      value: summary?.totalDossiers ?? 0,
      tone: 'brand',
      delta: `${summary?.approvedDossiers ?? 0} đã duyệt`,
      deltaType: 'up',
      subtext: `${summary?.concentratedDossiers ?? 0} đợt tập trung (trần 100%)`,
      onClick: () => { setMode('dossiers'); setStatusFilter('all'); setConcentratedOnly(false); setPage(1) }
    },
    {
      key: 'promo_value',
      label: 'Tổng giá trị KM công bố',
      value: fmtMoney(summary?.totalPromoValue ?? 0),
      tone: 'warning',
      delta: '100% tuân thủ',
      deltaType: 'up',
      subtext: 'Kiểm soát trần 50% / 100% NĐ 128/2024'
    }
  ], [summary])

  const currentFilters = useMemo(
    () => ({ mode, statusFilter, ruleFilter, minRisk, concentratedOnly, q }),
    [mode, statusFilter, ruleFilter, minRisk, concentratedOnly, q]
  )

  const builtInViews = useMemo(() => [
    { id: 'v_high_risk', name: 'Rủi ro cao (>=85)', filters: { mode: 'alerts', statusFilter: 'Active', ruleFilter: 'all', minRisk: 85, concentratedOnly: false, q: '' }, count: summary?.highRiskAlerts },
    { id: 'v_fp', name: 'Trùng Device Fingerprint', filters: { mode: 'alerts', statusFilter: 'all', ruleFilter: 'DeviceFingerprint', minRisk: 0, concentratedOnly: false, q: '' } },
    { id: 'v_vel', name: 'Vượt Velocity Cap', filters: { mode: 'alerts', statusFilter: 'all', ruleFilter: 'VelocityCap', minRisk: 0, concentratedOnly: false, q: '' } },
    { id: 'v_cccd', name: 'Trùng CCCD/SĐT ảo', filters: { mode: 'alerts', statusFilter: 'all', ruleFilter: 'DuplicateIdPhone', minRisk: 0, concentratedOnly: false, q: '' } },
    { id: 'v_nd128_conc', name: 'Đợt KM Tập trung (<=100%)', filters: { mode: 'dossiers', statusFilter: 'all', ruleFilter: 'all', minRisk: 0, concentratedOnly: true, q: '' }, count: summary?.concentratedDossiers }
  ], [summary])

  const applySavedView = (filters) => {
    setMode(filters?.mode || 'alerts')
    setStatusFilter(filters?.statusFilter || 'all')
    setRuleFilter(filters?.ruleFilter || 'all')
    setMinRisk(Number(filters?.minRisk || 0))
    setConcentratedOnly(Boolean(filters?.concentratedOnly))
    setQ(filters?.q || '')
    setPage(1)
    setSelectedAlertIds([])
  }

  const resetAllFilters = () => {
    setStatusFilter('all')
    setRuleFilter('all')
    setMinRisk(0)
    setConcentratedOnly(false)
    setQ('')
    setPage(1)
  }

  const toolbarFilters = mode === 'alerts'
    ? [
        { key: 'all', label: 'Tất cả cảnh báo', active: statusFilter === 'all' && ruleFilter === 'all' && minRisk === 0, onClick: () => { setStatusFilter('all'); setRuleFilter('all'); setMinRisk(0); setPage(1) } },
        { key: 'Active', label: 'Đang mở', count: summary?.openAlerts, active: statusFilter === 'Active', onClick: () => { setStatusFilter('Active'); setRuleFilter('all'); setPage(1) } },
        { key: 'DeviceFingerprint', label: 'Device Fingerprint', active: ruleFilter === 'DeviceFingerprint', onClick: () => { setRuleFilter('DeviceFingerprint'); setStatusFilter('all'); setPage(1) } },
        { key: 'VelocityCap', label: 'Velocity >5/h', active: ruleFilter === 'VelocityCap', onClick: () => { setRuleFilter('VelocityCap'); setStatusFilter('all'); setPage(1) } },
        { key: 'DuplicateIdPhone', label: 'CCCD/SĐT ảo', active: ruleFilter === 'DuplicateIdPhone', onClick: () => { setRuleFilter('DuplicateIdPhone'); setStatusFilter('all'); setPage(1) } },
        { key: 'Blocked', label: 'Đã chặn', count: summary?.blockedAlerts, active: statusFilter === 'Blocked', onClick: () => { setStatusFilter('Blocked'); setRuleFilter('all'); setPage(1) } }
      ]
    : [
        { key: 'all', label: 'Tất cả hồ sơ', active: statusFilter === 'all' && !concentratedOnly, onClick: () => { setStatusFilter('all'); setConcentratedOnly(false); setPage(1) } },
        { key: 'Approved', label: 'Đã xác nhận', count: summary?.approvedDossiers, active: statusFilter === 'Approved', onClick: () => { setStatusFilter('Approved'); setConcentratedOnly(false); setPage(1) } },
        { key: 'Submitted', label: 'Đã nộp Sở CT', count: summary?.submittedDossiers, active: statusFilter === 'Submitted', onClick: () => { setStatusFilter('Submitted'); setConcentratedOnly(false); setPage(1) } },
        { key: 'concentrated', label: 'Đợt Tập trung (<=100%)', count: summary?.concentratedDossiers, active: concentratedOnly, onClick: () => { setConcentratedOnly(true); setStatusFilter('all'); setPage(1) } }
      ]

  const liveMaxCap = dossierForm.isConcentratedPromo ? 100 : 50
  const liveCapViolated = Number(dossierForm.discountPercent) > liveMaxCap

  return (
    <div style={{ display: 'grid', gap: 14 }}>
      <VinaKpiStrip items={kpiItems} loading={loading && !summary} />

      <VinaSavedViewsBar
        appCode="MiniPromo"
        screenKey="antifraud_nd81"
        currentFilters={currentFilters}
        defaultViews={builtInViews}
        onApplyView={applySavedView}
        onResetFilters={resetAllFilters}
      />

      <VinaListToolbar
        searchValue={q}
        onSearchChange={(val) => { setQ(val); setPage(1) }}
        searchPlaceholder={mode === 'alerts' ? 'Tìm mã cảnh báo, voucher, SĐT, device fingerprint...' : 'Tìm mã hồ sơ, chiến dịch, Sở Công Thương...'}
        filters={toolbarFilters}
        viewMode={mode}
        viewModes={[
          { key: 'alerts', label: `Anti-Fraud Voucher (${summary?.totalAlerts ?? 0})` },
          { key: 'dossiers', label: `Hồ sơ Sở CT NĐ 81/128 (${summary?.totalDossiers ?? 0})` }
        ]}
        onViewModeChange={(nextMode) => {
          setMode(nextMode)
          setStatusFilter('all')
          setRuleFilter('all')
          setMinRisk(0)
          setConcentratedOnly(false)
          setPage(1)
          setSelectedAlertIds([])
        }}
        primaryAction={{
          label: 'Tạo Hồ sơ NĐ 81/128',
          onClick: () => { setDossierError(''); setDossierModalOpen(true) }
        }}
      />

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        {loading ? (
          <div style={{ padding: 16 }}>
            <VinaSkeletonTable rows={6} columns={7} />
          </div>
        ) : mode === 'alerts' ? (
          (alertsRes.items || []).length === 0 ? (
            <VinaEmptyState
              title="Không có cảnh báo gian lận phù hợp"
              description="Thử đặt lại bộ lọc để xem toàn bộ cảnh báo Anti-Fraud Voucher."
              action={{ label: 'Đặt lại bộ lọc', onClick: resetAllFilters }}
            />
          ) : (
            <>
              <div className="table-wrap">
                <table data-no-row-detail="true">
                  <thead>
                    <tr>
                      <th style={{ width: 38 }}>
                        <input
                          type="checkbox"
                          checked={allAlertsChecked}
                          onChange={toggleAllAlerts}
                          aria-label="Chọn tất cả cảnh báo"
                        />
                      </th>
                      <th>Mã CB &amp; Luật vi phạm</th>
                      <th>Chiến dịch / Voucher</th>
                      <th>Thiết bị &amp; IP</th>
                      <th>SĐT &amp; CCCD</th>
                      <th className="right">Tần suất / Rủi ro</th>
                      <th className="right">Thiệt hại dự kiến</th>
                      <th>Trạng thái</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {alertsRes.items.map((a) => {
                      const stMeta = ALERT_STATUS_META[a.status] || { label: a.status, css: 'secondary' }
                      const ruleMeta = RULE_TYPE_META[a.ruleType] || { label: a.ruleLabel, css: 'secondary' }
                      return (
                        <tr key={a.id}>
                          <td>
                            <input
                              type="checkbox"
                              checked={selectedAlertIds.includes(a.id)}
                              onChange={() => toggleAlertCheck(a.id)}
                              aria-label={`Chọn ${a.alertCode}`}
                            />
                          </td>
                          <td>
                            <div className="mono" style={{ fontWeight: 700 }}>{a.alertCode}</div>
                            <div style={{ marginTop: 3 }}>
                              <Badge text={ruleMeta.label} css={ruleMeta.css} />
                            </div>
                          </td>
                          <td>
                            <div className="mono" style={{ fontWeight: 600 }}>{a.campaignCode}</div>
                            <div className="muted mono" style={{ fontSize: 12 }}>{a.voucherCode}</div>
                          </td>
                          <td>
                            <div className="mono" style={{ fontSize: 12, fontWeight: 600 }}>{a.deviceFingerprint}</div>
                            <div className="muted mono" style={{ fontSize: 11 }}>IP: {a.ipAddress}</div>
                          </td>
                          <td>
                            <div className="mono">{a.phone}</div>
                            <div className="muted mono" style={{ fontSize: 11 }}>CCCD: {a.nationalIdMasked}</div>
                          </td>
                          <td className="right tnum">
                            <div><strong>{a.hitCountPerHour}</strong> mã/giờ</div>
                            <div style={{ fontSize: 12, fontWeight: 700, color: a.riskScore >= 90 ? '#b91c1c' : '#b45309' }}>
                              Risk {a.riskScore}/100
                            </div>
                          </td>
                          <td className="right tnum" style={{ fontWeight: 600 }}>
                            {fmtMoney(a.estimatedLoss)}
                          </td>
                          <td>
                            <Badge text={stMeta.label} css={stMeta.css} />
                            {a.blockedBy && (
                              <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>
                                Bởi: {a.blockedBy}
                              </div>
                            )}
                          </td>
                          <td className="right" style={{ whiteSpace: 'nowrap' }}>
                            <div style={{ display: 'inline-flex', gap: 6 }}>
                              {a.status !== 'Blocked' && (
                                <button
                                  type="button"
                                  className="btn danger xs"
                                  disabled={busyId === `blk-${a.id}`}
                                  onClick={() => {
                                    setBlockTarget(a)
                                    setBlockForm({
                                      reason: `Chặn thiết bị ${a.deviceFingerprint} & SĐT ${a.phone} (${a.ruleLabel} · ${a.hitCountPerHour} mã/giờ)`,
                                      blockPhoneAlso: true
                                    })
                                  }}
                                >
                                  Chặn thiết bị
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn ghost xs"
                                onClick={() => openAuditDrawer(`Audit Diff · ${a.alertCode}`, `${a.deviceFingerprint} · ${a.phone}`, a.auditTrail)}
                              >
                                Diff ({a.auditTrail?.length || 0})
                              </button>
                            </div>
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              </div>
              <div style={{ padding: '10px 14px' }}>
                <Pager
                  page={alertsRes.page}
                  pageSize={alertsRes.pageSize}
                  totalCount={alertsRes.total}
                  totalPages={alertsRes.totalPages}
                  onPage={setPage}
                  onPageSize={(ps) => { setPageSize(ps); setPage(1) }}
                />
              </div>
            </>
          )
        ) : (dossiersRes.items || []).length === 0 ? (
          <VinaEmptyState
            title="Chưa có hồ sơ Sở Công Thương phù hợp"
            description="Tạo hồ sơ mới để hệ thống tự động kiểm định trần giảm giá 50% / 100% theo NĐ 81/2018 & NĐ 128/2024."
            action={{ label: 'Tạo Hồ sơ NĐ 81/128', onClick: () => setDossierModalOpen(true) }}
            secondaryAction={{ label: 'Đặt lại bộ lọc', onClick: resetAllFilters }}
          />
        ) : (
          <>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã hồ sơ &amp; Chiến dịch</th>
                    <th>Chương trình &amp; Căn cứ pháp lý</th>
                    <th>Cơ quan tiếp nhận</th>
                    <th>Thời gian áp dụng</th>
                    <th className="right">Mức giảm / Trần NĐ 81-128</th>
                    <th className="right">Tổng giá trị KM</th>
                    <th>Trạng thái</th>
                    <th className="right">Kiểm toán</th>
                  </tr>
                </thead>
                <tbody>
                  {dossiersRes.items.map((d) => {
                    const stMeta = FILING_STATUS_META[d.filingStatus] || { label: d.filingStatus, css: 'secondary' }
                    return (
                      <tr key={d.id}>
                        <td>
                          <div className="mono" style={{ fontWeight: 700 }}>{d.dossierCode}</div>
                          <div className="muted mono" style={{ fontSize: 12 }}>{d.campaignCode}</div>
                        </td>
                        <td style={{ maxWidth: 280 }}>
                          <div style={{ fontWeight: 600 }}>{d.programName}</div>
                          <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>
                            {d.filingType === 'DangKy' ? 'Đăng ký KM (May rủi)' : 'Thông báo KM'} · {d.decreeRef}
                          </div>
                        </td>
                        <td>
                          <div>{d.authorityName}</div>
                          <div className="muted" style={{ fontSize: 11 }}>{d.provinceScope}</div>
                        </td>
                        <td className="mono" style={{ fontSize: 12 }}>
                          {fmtDate(d.startDate)} → {fmtDate(d.endDate)}
                        </td>
                        <td className="right tnum">
                          <Badge
                            text={`${d.discountPercent}% / trần ${d.maxAllowedPercent}%`}
                            css={d.isConcentratedPromo ? 'warning' : 'success'}
                          />
                          <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>
                            {d.isConcentratedPromo ? 'Đợt KM tập trung' : 'Chương trình thường'}
                          </div>
                        </td>
                        <td className="right tnum" style={{ fontWeight: 600 }}>
                          {fmtMoney(d.totalPromoValue)}
                        </td>
                        <td>
                          <Badge text={stMeta.label} css={stMeta.css} />
                        </td>
                        <td className="right">
                          <button
                            type="button"
                            className="btn ghost xs"
                            onClick={() => openAuditDrawer(`Audit Diff · ${d.dossierCode}`, `${d.campaignCode} · ${d.decreeRef}`, d.auditTrail)}
                          >
                            Diff ({d.auditTrail?.length || 0})
                          </button>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
            <div style={{ padding: '10px 14px' }}>
              <Pager
                page={dossiersRes.page}
                pageSize={dossiersRes.pageSize}
                totalCount={dossiersRes.total}
                totalPages={dossiersRes.totalPages}
                onPage={setPage}
                onPageSize={(ps) => { setPageSize(ps); setPage(1) }}
              />
            </div>
          </>
        )}
      </div>

      <VinaFloatingBulkBar
        selectedCount={mode === 'alerts' ? selectedAlertIds.length : 0}
        totalCount={alertsRes.items?.length || 0}
        unitLabel="cảnh báo gian lận"
        onSelectAll={toggleAllAlerts}
        onClearSelection={() => setSelectedAlertIds([])}
        actions={[
          {
            key: 'batch-block',
            label: 'Chặn thiết bị & SĐT hàng loạt',
            variant: 'danger',
            loading: batchBusy,
            loadingLabel: 'Đang chặn...',
            onClick: handleBatchBlock
          }
        ]}
      />

      {blockTarget && (
        <Modal
          title={`Chặn thiết bị gian lận · ${blockTarget.alertCode}`}
          small
          onClose={() => setBlockTarget(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setBlockTarget(null)}>Hủy</button>
              <button
                type="submit"
                form="block-device-form"
                className="btn danger sm"
                disabled={busyId === `blk-${blockTarget.id}`}
              >
                {busyId === `blk-${blockTarget.id}` ? 'Đang chặn...' : 'Xác nhận chặn ngay'}
              </button>
            </>
          }
        >
          <form id="block-device-form" onSubmit={handleBlockDevice} style={{ display: 'grid', gap: 12 }}>
            <div style={{ fontSize: 13 }}>
              Device Fingerprint: <strong className="mono">{blockTarget.deviceFingerprint}</strong><br />
              SĐT: <strong className="mono">{blockTarget.phone}</strong> · Vi phạm: <strong>{blockTarget.ruleLabel}</strong>
            </div>
            <label style={{ display: 'flex', gap: 8, alignItems: 'center', fontSize: 13 }}>
              <input
                type="checkbox"
                checked={blockForm.blockPhoneAlso}
                onChange={(e) => setBlockForm((f) => ({ ...f, blockPhoneAlso: e.target.checked }))}
              />
              <span>Đưa đồng thời SĐT ({blockTarget.phone}) vào danh sách đen</span>
            </label>
            <Field label="Lý do chặn (lưu bất biến vào nhật ký xử lý)">
              <textarea
                rows={3}
                value={blockForm.reason}
                onChange={(e) => setBlockForm((f) => ({ ...f, reason: e.target.value }))}
              />
            </Field>
          </form>
        </Modal>
      )}

      {dossierModalOpen && (
        <Modal
          title="Tạo Hồ sơ Sở Công Thương (NĐ 81/2018 & NĐ 128/2024/NĐ-CP)"
          wide
          onClose={() => setDossierModalOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setDossierModalOpen(false)}>Hủy</button>
              <button
                type="submit"
                form="create-dossier-form"
                className="btn sm"
                disabled={busyId === 'create-dossier'}
              >
                {busyId === 'create-dossier' ? 'Đang kiểm định...' : 'Kiểm định NĐ 81/128 & Tạo hồ sơ'}
              </button>
            </>
          }
        >
          <form id="create-dossier-form" onSubmit={handleCreateDossier} style={{ display: 'grid', gap: 12 }}>
            {dossierError && <div className="flash err">{dossierError}</div>}
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <Field label="Mã chiến dịch *">
                <input
                  required
                  value={dossierForm.campaignCode}
                  onChange={(e) => setDossierForm((f) => ({ ...f, campaignCode: e.target.value }))}
                  placeholder="VD: TET2026-SALE"
                />
              </Field>
              <Field label="Hình thức thủ tục">
                <select
                  value={dossierForm.filingType}
                  onChange={(e) => setDossierForm((f) => ({ ...f, filingType: e.target.value }))}
                >
                  <option value="ThongBao">Thông báo hoạt động khuyến mãi</option>
                  <option value="DangKy">Đăng ký khuyến mãi (Mang tính may rủi)</option>
                </select>
              </Field>
            </div>
            <Field label="Tên chương trình khuyến mãi *">
              <input
                required
                value={dossierForm.programName}
                onChange={(e) => setDossierForm((f) => ({ ...f, programName: e.target.value }))}
                placeholder="VD: Khuyến mãi giảm giá 45% cuối năm"
              />
            </Field>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <Field label="Cơ quan tiếp nhận">
                <select
                  value={dossierForm.authorityName}
                  onChange={(e) => setDossierForm((f) => ({ ...f, authorityName: e.target.value }))}
                >
                  <option value="Sở Công Thương TP.HCM">Sở Công Thương TP.HCM</option>
                  <option value="Sở Công Thương Hà Nội">Sở Công Thương Hà Nội</option>
                  <option value="Sở Công Thương Đà Nẵng">Sở Công Thương Đà Nẵng</option>
                  <option value="Cục Xúc tiến thương mại - Bộ Công Thương">Cục Xúc tiến thương mại - Bộ Công Thương</option>
                </select>
              </Field>
              <Field label="Phạm vi địa bàn">
                <select
                  value={dossierForm.provinceScope}
                  onChange={(e) => setDossierForm((f) => ({ ...f, provinceScope: e.target.value }))}
                >
                  <option value="1 Tỉnh/TP">1 Tỉnh/TP (Sở Công Thương)</option>
                  <option value=">= 2 Tỉnh/TP (Bộ CT)">&gt;= 2 Tỉnh/TP (Cục XTTM - Bộ CT)</option>
                </select>
              </Field>
            </div>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 12 }}>
              <Field label={`Mức giảm giá áp dụng (%) · Trần ${liveMaxCap}%`}>
                <input
                  type="number"
                  min="1"
                  max="100"
                  step="0.5"
                  required
                  value={dossierForm.discountPercent}
                  onChange={(e) => setDossierForm((f) => ({ ...f, discountPercent: e.target.value }))}
                />
              </Field>
              <Field label="Tổng giá trị khuyến mãi (VNĐ)">
                <input
                  type="number"
                  min="0"
                  step="1000000"
                  value={dossierForm.totalPromoValue}
                  onChange={(e) => setDossierForm((f) => ({ ...f, totalPromoValue: e.target.value }))}
                />
              </Field>
              <Field label="Từ ngày">
                <input
                  type="date"
                  value={dossierForm.startDate}
                  onChange={(e) => setDossierForm((f) => ({ ...f, startDate: e.target.value }))}
                />
              </Field>
              <Field label="Đến ngày">
                <input
                  type="date"
                  value={dossierForm.endDate}
                  onChange={(e) => setDossierForm((f) => ({ ...f, endDate: e.target.value }))}
                />
              </Field>
            </div>
            <label style={{ display: 'flex', gap: 8, alignItems: 'center', fontSize: 13 }}>
              <input
                type="checkbox"
                checked={dossierForm.isConcentratedPromo}
                onChange={(e) => setDossierForm((f) => ({ ...f, isConcentratedPromo: e.target.checked }))}
              />
              <span>Thuộc Đợt Khuyến mãi tập trung quốc gia / dịp Tết (cho phép trần tối đa 100% theo NĐ 81/2018 &amp; NĐ 128/2024)</span>
            </label>
            <div
              style={{
                padding: '10px 12px',
                borderRadius: 8,
                fontSize: 12,
                background: liveCapViolated ? '#fef2f2' : '#f0fdf4',
                border: `1px solid ${liveCapViolated ? '#fecaca' : '#bbf7d0'}`,
                color: liveCapViolated ? '#991b1b' : '#166534'
              }}
            >
              {liveCapViolated
                ? `Cảnh báo pháp lý NĐ 81/128: Mức giảm ${dossierForm.discountPercent}% vượt trần tối đa ${liveMaxCap}%. Backend sẽ từ chối (HTTP 400) nếu chưa bật Đợt Khuyến mãi tập trung.`
                : `Đạt điều kiện trần pháp lý NĐ 81/2018 & NĐ 128/2024: ${dossierForm.discountPercent}% <= ${liveMaxCap}%.`}
            </div>
            <Field label="Ghi chú hồ sơ">
              <textarea
                rows={2}
                value={dossierForm.notes}
                onChange={(e) => setDossierForm((f) => ({ ...f, notes: e.target.value }))}
                placeholder="Ghi chú mẫu thông báo 01/02 theo NĐ 128/2024..."
              />
            </Field>
          </form>
        </Modal>
      )}

      <VinaAuditDiffDrawer
        open={auditState.open}
        onClose={() => setAuditState((s) => ({ ...s, open: false }))}
        title={auditState.title}
        subtitle={auditState.subtitle}
        entries={auditState.entries}
        fieldLabels={AUDIT_FIELD_LABELS}
      />
    </div>
  )
}
