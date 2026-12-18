const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = { error: text } }
  if (!res.ok) throw new Error(data?.error || data?.msg || `Lỗi HTTP ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

export async function downloadBlob(path, fallbackName, opts = {}) {
  const url = path.startsWith('/api/') ? path : base + path
  const res = await fetch(url, {
    credentials: 'same-origin',
    method: opts.method || 'GET',
    headers: opts.body !== undefined ? { 'Content-Type': 'application/json', ...(opts.headers || {}) } : opts.headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) {
    let msg = `Lỗi xuất tệp HTTP ${res.status}`
    try {
      const d = await res.json()
      msg = d?.error || d?.message || msg
    } catch { /* ignore */ }
    throw new Error(msg)
  }
  const blob = await res.blob()
  const cd = res.headers.get('Content-Disposition') || ''
  const m = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(cd)
  const fileName = m ? decodeURIComponent(m[1] || m[2]) : fallbackName
  const objUrl = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = objUrl
  a.download = fileName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(objUrl), 1500)
}

const qs = (obj) => {
  const sp = new URLSearchParams()
  Object.entries(obj || {}).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  dashboard: () => req('/dashboard'),

  // Campaigns & Approval
  campaigns: (p) => req(`/campaigns${qs(p)}`),
  campaign: (id) => req(`/campaigns/${id}`),
  campaignByCode: (code) => req(`/campaigns/by-code/${encodeURIComponent(code)}`),
  createCampaign: (b) => req('/campaigns', { method: 'POST', body: b }),
  updateCampaign: (id, b) => req(`/campaigns/${id}`, { method: 'PUT', body: b }),
  deleteCampaign: (id) => req(`/campaigns/${id}`, { method: 'DELETE' }),
  setStatus: (id, status) => req(`/campaigns/${id}/status`, { method: 'POST', body: { status } }),
  submitApproval: (id, b) => req(`/campaigns/${id}/submit-approval`, { method: 'POST', body: b || {} }),
  approveCampaign: (id, b) => req(`/campaigns/${id}/approve`, { method: 'POST', body: b || {} }),
  rejectCampaign: (id, b) => req(`/campaigns/${id}/reject`, { method: 'POST', body: b || {} }),
  pauseCampaign: (id, b) => req(`/campaigns/${id}/pause`, { method: 'POST', body: b || {} }),
  endCampaign: (id) => req(`/campaigns/${id}/end`, { method: 'POST' }),

  // Prizes
  addPrize: (id, b) => req(`/campaigns/${id}/prizes`, { method: 'POST', body: b }),
  updatePrize: (id, b) => req(`/prizes/${id}`, { method: 'PUT', body: b }),
  deletePrize: (id) => req(`/prizes/${id}`, { method: 'DELETE' }),

  // Entries & Play
  entries: (p) => req(`/entries${qs(p)}`),
  setClaim: (id, status, notes) => req(`/entries/${id}/claim`, { method: 'POST', body: { status, notes } }),
  play: (b) => req('/play', { method: 'POST', body: b }),

  // Vouchers, Batches & Simulator
  vouchers: (p) => req(`/vouchers${qs(p)}`),
  voucherBatches: (p) => req(`/voucher-batches${qs(p)}`),
  generateVoucherBatch: (b) => req('/voucher-batches/generate', { method: 'POST', body: b }),
  generateVouchers: (campaignId, b) => req(`/campaigns/${campaignId}/vouchers/generate`, { method: 'POST', body: b }),
  createVoucher: (b) => req('/vouchers', { method: 'POST', body: b }),
  updateVoucher: (id, b) => req(`/vouchers/${id}`, { method: 'PUT', body: b }),
  deleteVoucher: (id) => req(`/vouchers/${id}`, { method: 'DELETE' }),
  voidVoucher: (id, reason) => req(`/vouchers/${id}/void`, { method: 'POST', body: { reason } }),
  redeemVoucher: (b) => req('/vouchers/redeem', { method: 'POST', body: b }),
  simulateCart: (b) => req('/cart/simulate', { method: 'POST', body: b }),

  // Anti-Fraud
  antiFraudRules: (p) => req(`/anti-fraud/rules${qs(p)}`),
  createAntiFraudRule: (b) => req('/anti-fraud/rules', { method: 'POST', body: b }),
  updateAntiFraudRule: (id, b) => req(`/anti-fraud/rules/${id}`, { method: 'PUT', body: b }),
  deleteAntiFraudRule: (id) => req(`/anti-fraud/rules/${id}`, { method: 'DELETE' }),
  blockedEntries: (p) => req(`/anti-fraud/blocked${qs(p)}`),

  // Orgs
  orgs: (p) => req(`/orgs${qs(p)}`),
  createOrg: (b) => req('/orgs', { method: 'POST', body: b }),
  updateOrg: (id, b) => req(`/orgs/${id}`, { method: 'PUT', body: b }),
  deleteOrg: (id) => req(`/orgs/${id}`, { method: 'DELETE' }),
  switchOrg: (id) => req(`/orgs/${id}/switch`, { method: 'POST' }),
  rotateOrgKey: (id) => req(`/orgs/${id}/rotate-key`, { method: 'POST' }),

  // Reports & Exports & QR
  promoBi: () => req('/reports/promo-bi'),
  deepBi: () => req('/reports/promo-bi-deep'),
  budgetLedgers: (p) => req(`/budget-ledgers${qs(p)}`),
  exportBudgetXlsx: () => downloadBlob('/export/promo.xlsx', 'minipromo-budget-ledger.xlsx').catch(() => downloadBlob('/budget-ledgers/export.xlsx', 'minipromo-budget-ledger.xlsx')),
  exportBudgetLedgersXlsx: () => downloadBlob('/budget-ledgers/export.xlsx', 'minipromo-budget-ledger.xlsx'),
  exportBudgetLedgersPdf: () => downloadBlob('/budget-ledgers/export.pdf', 'minipromo-budget-ledger.pdf'),

  // Wave 2-3: Rules, Stacking Matrix & Cart Evaluate
  rules: (p) => req(`/rules${qs(p)}`),
  upsertRule: (b) => req('/rules', { method: 'POST', body: b }),
  deleteRule: (id) => req(`/rules/${id}`, { method: 'DELETE' }),
  stackingMatrix: () => req('/stacking-matrix'),
  upsertStackingMatrix: (b) => req('/stacking-matrix', { method: 'POST', body: b }),
  deleteStackingMatrix: (id) => req(`/stacking-matrix/${id}`, { method: 'DELETE' }),
  evaluateCart: (b) => req('/cart/evaluate', { method: 'POST', body: b }),
  exportRulesXlsx: () => downloadBlob('/rules/export.xlsx', 'minipromo-rules.xlsx'),
  exportRulesPdf: () => downloadBlob('/rules/export.pdf', 'minipromo-rules.pdf'),

  // Wave 2-3: Flash Sales, Stock Lock, Bundles & Serial Batches
  flashSales: () => req('/flash-sales'),
  createFlashSale: (b) => req('/flash-sales', { method: 'POST', body: b }),
  addFlashSaleItem: (slotId, b) => req(`/flash-sales/${slotId}/items`, { method: 'POST', body: b }),
  reserveFlashSale: (b) => req('/checkout/reserve', { method: 'POST', body: b }),
  commitReservation: (b) => req('/checkout/commit', { method: 'POST', body: b }),
  voidReservation: (b) => req('/checkout/void', { method: 'POST', body: b }),
  bundles: (p) => req(`/bundles${qs(p)}`),
  upsertBundle: (b) => req('/bundles', { method: 'POST', body: b }),
  deleteBundle: (id) => req(`/bundles/${id}`, { method: 'DELETE' }),
  serialBatches: (p) => req(`/serial-batches${qs(p)}`),
  createSerialBatch: (b) => req('/serial-batches', { method: 'POST', body: b }),
  issueSerial: (batchId, b) => req(`/serial-batches/${batchId}/issue`, { method: 'POST', body: b || {} }),
  exportFlashSalesXlsx: () => downloadBlob('/flash-sales/export.xlsx', 'minipromo-flashsales.xlsx'),
  exportFlashSalesPdf: () => downloadBlob('/flash-sales/export.pdf', 'minipromo-flashsales.pdf'),

  // Wave 2-3: Legal Decree 81 & PIT 10% Claims
  tradeFilings: (p) => req(`/trade-filings${qs(p)}`),
  upsertFiling: (b) => req('/trade-filings', { method: 'POST', body: b }),
  deleteFiling: (id) => req(`/trade-filings/${id}`, { method: 'DELETE' }),
  claims: (p) => req(`/claims${qs(p)}`),
  createClaim: (b) => req('/claims', { method: 'POST', body: b }),
  withholdTax: (id, b) => req(`/claims/${id}/withhold-tax`, { method: 'POST', body: b || {} }),
  exportFilingsXlsx: () => downloadBlob('/trade-filings/export.xlsx', 'minipromo-nd81.xlsx'),
  exportFilingsPdf: () => downloadBlob('/trade-filings/export.pdf', 'minipromo-nd81.pdf'),

  // Anti-Fraud Voucher Guard & Hồ sơ Sở Công Thương NĐ 81/128
  afNd81Summary: () => req('/antifraud-nd81/summary'),
  afNd81Alerts: (p) => req(`/antifraud-nd81/alerts${qs(p)}`),
  afNd81BlockDevice: (id, b) => req(`/antifraud-nd81/alerts/${id}/block-device`, { method: 'POST', body: b || {} }),
  afNd81BatchBlock: (b) => req('/antifraud-nd81/alerts/batch-block', { method: 'POST', body: b }),
  afNd81Dossiers: (p) => req(`/antifraud-nd81/dossiers${qs(p)}`),
  afNd81CreateDossier: (b) => req('/antifraud-nd81/dossiers', { method: 'POST', body: b }),

  // Routing Forms, Weighted Round-Robin & No-Show Recovery
  routingForms: (p) => req(`/routing-forms${qs(p)}`),
  upsertRoutingForm: (b) => req('/routing-forms', { method: 'POST', body: b }),
  evaluateRoutingForm: (id, b) => req(`/routing-forms/${id}/evaluate`, { method: 'POST', body: b }),
  assignmentPolicies: (p) => req(`/assignment-policies${qs(p)}`),
  upsertAssignmentPolicy: (b) => req('/assignment-policies', { method: 'POST', body: b }),
  pickNextRoundRobin: (b) => req('/assignments/round-robin/next', { method: 'POST', body: b }),
  bookings: (p) => req(`/bookings${qs(p)}`),
  markBookingNoShow: (id, b) => req(`/bookings/${id}/mark-noshow`, { method: 'POST', body: b || {} }),
  markBookingRedeemed: (id) => req(`/bookings/${id}/redeem`, { method: 'POST' }),
  reengageCampaignNoShow: (campaignId, b) => req(`/campaigns/${campaignId}/reengage-noshow`, { method: 'POST', body: b || {} }),
  reengagements: (p) => req(`/reengagements${qs(p)}`),
  advanceReengagement: (id, b) => req(`/reengagements/${id}/advance`, { method: 'POST', body: b || {} }),
  savedViewsCatalog: (screenKey) => req(`/saved-views/catalog${qs({ screenKey })}`),

  qrSvgUrl: (text) => `${base}/public/qr.svg?text=${encodeURIComponent(text || 'MINIPROMO')}`,
  exportPromoXlsx: () => downloadBlob('/export/promo.xlsx', 'khuyen-mai-voucher.xlsx'),
  exportPromoPdf: () => downloadBlob('/export/promo.pdf', 'bao-cao-khuyen-mai.pdf'),
  exportBiExcel: () => downloadBlob('/export/bi.xlsx', 'MiniPromo-ROI-BI.xlsx'),
  exportBiPdf: () => downloadBlob('/export/bi.pdf', 'MiniPromo-ROI-BI.pdf'),
  exportCampaignReportPdf: (id) => downloadBlob(`/export/campaigns/${id}/report.pdf`, `quyet-toan-chien-dich-${id}.pdf`),
  exportTableXlsx: (payload) => downloadBlob('/export/table.xlsx', payload?.fileName || 'du-lieu-promo.xlsx', { method: 'POST', body: payload }),
  exportTablePdf: (payload) => downloadBlob('/export/table.pdf', payload?.fileName || 'bao-cao-promo.pdf', { method: 'POST', body: payload })
}

export const fmtMoney = (n) => (Number(n || 0)).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'

export const CAMP_STATUSES = [
  { value: 0, label: 'Nháp (Draft)', css: 'secondary' },
  { value: 3, label: 'Chờ duyệt', css: 'warning' },
  { value: 1, label: 'Đang chạy (Live)', css: 'success' },
  { value: 4, label: 'Tạm dừng (Paused)', css: 'warning' },
  { value: 2, label: 'Kết thúc', css: 'dark' }
]
export const CHANNELS = ['Omnichannel', 'TikTok Shop', 'Shopee Mall', 'VietQR POS', 'Showroom', 'Zalo OA', 'B2B']
export const FRAUD_TYPES = [
  { value: 0, label: 'Giới hạn lượt quay / SĐT' },
  { value: 1, label: 'Giới hạn lượt quay / Thiết bị' },
  { value: 2, label: 'Giới hạn đổi Voucher / SĐT' },
  { value: 3, label: 'Kiểm soát tần suất (Cooldown)' }
]
