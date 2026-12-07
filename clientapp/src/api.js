const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = { error: text } }
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

export async function downloadBlob(path, fallbackName, opts = {}) {
  const url = path.startsWith('/api/') ? path : base + path
  const res = await fetch(url, {
    credentials: 'same-origin',
    method: opts.method || 'GET',
    headers: opts.body ? { 'Content-Type': 'application/json', ...(opts.headers || {}) } : opts.headers,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) {
    const txt = await res.text().catch(() => '')
    throw new Error(txt || `Lỗi xuất tệp (${res.status})`)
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
  document.body.removeChild(a)
  setTimeout(() => URL.revokeObjectURL(objUrl), 1500)
}

export const api = {
  dashboard: () => req('/dashboard'),
  campaigns: () => req('/campaigns'),
  campaign: (id) => req(`/campaigns/${id}`),
  createCampaign: (b) => req('/campaigns', { method: 'POST', body: b }),
  setStatus: (id, status) => req(`/campaigns/${id}/status`, { method: 'POST', body: { status } }),
  addPrize: (id, b) => req(`/campaigns/${id}/prizes`, { method: 'POST', body: b }),
  entries: (campaignId, result) => req(`/entries?${campaignId ? `campaignId=${campaignId}&` : ''}${result != null ? `result=${result}` : ''}`),
  setClaim: (id, status) => req(`/entries/${id}/claim`, { method: 'POST', body: { status } }),
  play: (b) => req('/play', { method: 'POST', body: b }),
  vouchers: (campaignId, status) => req(`/vouchers?${campaignId ? `campaignId=${campaignId}&` : ''}${status != null ? `status=${status}` : ''}`),
  generateVouchers: (campaignId, b) => req(`/campaigns/${campaignId}/vouchers/generate`, { method: 'POST', body: b }),
  redeemVoucher: (b) => req('/vouchers/redeem', { method: 'POST', body: b }),
  exportPromoXlsx: () => downloadBlob('/export/promo.xlsx', 'khuyen-mai-voucher.xlsx'),
  exportPromoPdf: () => downloadBlob('/export/promo.pdf', 'bao-cao-khuyen-mai.pdf'),
  exportCampaignReportPdf: (id) => downloadBlob(`/export/campaigns/${id}/report.pdf`, `quyet-toan-chien-dich-${id}.pdf`),
  exportTableXlsx: (payload) => downloadBlob('/export/table.xlsx', payload?.fileName || 'du-lieu-promo.xlsx', { method: 'POST', body: payload }),
  exportTablePdf: (payload) => downloadBlob('/export/table.pdf', payload?.fileName || 'bao-cao-promo.pdf', { method: 'POST', body: payload })
}

export const fmtMoney = (n) => (n ?? 0).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'
export const CSTATUS = ['Nháp', 'Đang chạy', 'Kết thúc']
