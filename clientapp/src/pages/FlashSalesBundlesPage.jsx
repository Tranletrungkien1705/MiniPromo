import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtMoney, fmtDateTime } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'

const MEDIA_SPLIT_RX = /(?:\r?\n|;\s*(?=https?:|data:|\/)|,\s*(?=https?:|data:|\/))/i

function splitMediaUrls(raw) {
  if (!raw) return []
  return String(raw).split(MEDIA_SPLIT_RX).map(x => x.trim()).filter(Boolean)
}

function buildPromoSkuSvgDataUrl(code = 'SKU', name = 'Khuyến mãi', hex = '#b45309') {
  const safeCode = String(code || 'SKU').replace(/[<>&"']/g, '').slice(0, 18)
  const safeName = String(name || safeCode).replace(/[<>&"']/g, '').slice(0, 22)
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="160" height="100" viewBox="0 0 160 100"><defs><linearGradient id="fg" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="${hex}"/><stop offset="100%" stop-color="#0f172a"/></linearGradient></defs><rect width="160" height="100" rx="10" fill="url(#fg)"/><text x="12" y="34" font-family="monospace" font-size="11" font-weight="700" fill="#fde68a">${safeCode}</text><text x="12" y="64" font-family="sans-serif" font-size="12" font-weight="700" fill="#ffffff">${safeName}</text></svg>`
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
}

function readPromoFileDataUrl(file) {
  return new Promise((resolve, reject) => {
    const r = new FileReader()
    r.onload = () => resolve(String(r.result || ''))
    r.onerror = () => reject(new Error('Không đọc được tệp.'))
    r.readAsDataURL(file)
  })
}

export default function FlashSalesBundlesPage() {
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const initTab = searchParams.get('tab')
  const [tab, setTab] = useState(['flash', 'bundles', 'serials'].includes(initTab) ? initTab : 'flash')
  const [fsData, setFsData] = useState({ slots: [], reservations: [] })
  const [bundles, setBundles] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [serials, setSerials] = useState({ paged: { items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 }, recentCodes: [] })
  const [msg, setMsg] = useState(null)

  const [reserveModal, setReserveModal] = useState(null)
  const [bundleModal, setBundleModal] = useState(null)
  const [serialModal, setSerialModal] = useState(null)

  const loadAll = async () => {
    try {
      const [fs, b, s] = await Promise.all([api.flashSales(), api.bundles({ page: 1, pageSize: 15 }), api.serialBatches({ page: 1, pageSize: 15 })])
      setFsData(fs.data)
      setBundles(b.data)
      setSerials(s.data)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  useEffect(() => { loadAll() }, [])

  const doAction = async (fn, successMsg) => {
    try { await fn(); setMsg({ ok: true, text: successMsg }); await loadAll() }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const allItems = (fsData.slots || []).flatMap(sl => (sl.items || []).map(it => ({ ...it, slotCode: sl.slotCode, slotName: sl.slotName })))
  const bundleRows = bundles.items || []
  const serialRows = serials.paged?.items || []

  useVinaPageExport(
    tab === 'flash'
      ? {
          title: 'Flash Sale & Giữ chỗ Tồn kho TTL',
          onExportExcel: () => api.exportFlashSalesXlsx(),
          onExportPdf: () => api.exportFlashSalesPdf()
        }
      : tab === 'bundles'
        ? {
            title: 'Danh mục Combo / Gói Khuyến mãi (Bundles)',
            onExportExcel: () => api.exportTableXlsx({
              title: 'Danh mục Combo & Gói Sản phẩm Khuyến mãi',
              sheetName: 'ComboBundles',
              fileName: 'minipromo-bundles.xlsx',
              columns: [
                { header: 'Mã Combo', key: 'bundleCode', width: 18 },
                { header: 'Tên Combo', key: 'bundleName', width: 30 },
                { header: 'Thành phần SKU', key: 'skuSummary', width: 28 },
                { header: 'Giá lẻ gốc (đ)', key: 'regularPriceTotal', width: 16 },
                { header: 'Giá bán Combo (đ)', key: 'bundlePrice', width: 16 },
                { header: 'Tồn kho', key: 'stockQty', width: 12 },
                { header: 'Đã bán', key: 'soldQty', width: 12 }
              ],
              rows: bundleRows
            }),
            onExportPdf: () => api.exportTablePdf({
              title: 'DANH MỤC COMBO / GÓI KHUYẾN MÃI (BUNDLES)',
              subtitle: `Tổng ${bundles.totalCount} gói Combo`,
              fileName: 'minipromo-bundles.pdf',
              columns: [
                { header: 'Mã Combo', key: 'bundleCode', width: 16 },
                { header: 'Tên Combo', key: 'bundleName', width: 26 },
                { header: 'Thành phần', key: 'skuSummary', width: 24 },
                { header: 'Giá lẻ', key: 'regularPriceTotal', width: 14 },
                { header: 'Giá Combo', key: 'bundlePrice', width: 14 },
                { header: 'Tồn', key: 'stockQty', width: 10 }
              ],
              rows: bundleRows
            })
          }
        : {
            title: 'Lô Tem Serial QR Chống giả',
            onExportExcel: () => api.exportTableXlsx({
              title: 'Danh sách Lô Phát hành Tem Serial QR',
              sheetName: 'SerialBatches',
              fileName: 'minipromo-serial-batches.xlsx',
              columns: [
                { header: 'Mã lô', key: 'batchCode', width: 18 },
                { header: 'Tên lô', key: 'batchName', width: 28 },
                { header: 'Tiền tố', key: 'prefix', width: 14 },
                { header: 'Kênh', key: 'channel', width: 18 },
                { header: 'Tổng tạo', key: 'totalCount', width: 12 },
                { header: 'Đã phát', key: 'issuedCount', width: 12 },
                { header: 'Đã quét', key: 'scannedCount', width: 12 }
              ],
              rows: serialRows
            }),
            onExportPdf: () => api.exportTablePdf({
              title: 'DANH SÁCH LÔ TEM SERIAL QR CHỐNG GIẢ',
              subtitle: `Tổng ${serials.paged?.totalCount || serialRows.length} lô tem Serial`,
              fileName: 'minipromo-serial-batches.pdf',
              columns: [
                { header: 'Mã lô', key: 'batchCode', width: 16 },
                { header: 'Tên lô', key: 'batchName', width: 26 },
                { header: 'Tiền tố', key: 'prefix', width: 12 },
                { header: 'Kênh', key: 'channel', width: 16 },
                { header: 'Tổng', key: 'totalCount', width: 10 },
                { header: 'Phát', key: 'issuedCount', width: 10 },
                { header: 'Quét', key: 'scannedCount', width: 10 }
              ],
              rows: serialRows
            })
          },
    [tab, bundleRows, bundles.totalCount, serialRows, serials.paged?.totalCount]
  )

  return (
    <>
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'flash' ? 'active' : ''}`} onClick={() => { setTab('flash'); setSearchParams({ tab: 'flash' }, { replace: true }) }}>
          1. Flash Sale &amp; Giữ chỗ Tồn kho TTL ({allItems.length})
        </button>
        <button type="button" className={`tab-btn ${tab === 'bundles' ? 'active' : ''}`} onClick={() => { setTab('bundles'); setSearchParams({ tab: 'bundles' }, { replace: true }) }}>
          2. Combo / Gói Khuyến mãi ({bundles.totalCount})
        </button>
        <button type="button" className={`tab-btn ${tab === 'serials' ? 'active' : ''}`} onClick={() => { setTab('serials'); setSearchParams({ tab: 'serials' }, { replace: true }) }}>
          3. Lô Tem Serial QR ({serials.paged?.totalCount || 0})
        </button>
      </div>

      {tab === 'flash' && (
        <>
          <div className="card">
            <div className="card-header">
              <h1 className="card-title">Phân bổ Quota Flash Sale &amp; Giữ chỗ Chống Oversell (15 phút TTL)</h1>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead><tr><th>Khung giờ</th><th>SKU</th><th>Sản phẩm</th><th className="right">Giá gốc</th><th className="right">Giá Flash</th><th className="right">Quota</th><th className="right">Đã bán</th><th className="right">Đang Lock</th><th className="right">Còn lại</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {allItems.map(it => (
                    <tr key={it.id} className="clickable" data-no-row-detail="true" onClick={() => nav(`/flash-sales/${encodeURIComponent(it.slotCode)}`)}>
                      <td className="mono"><strong>{it.slotCode}</strong></td>
                      <td className="mono">{it.skuCode}</td>
                      <td>
                        <div className="row" style={{ gap: 8, alignItems: 'center' }}>
                          <img
                            src={splitMediaUrls(it.imageUrl || '')[0] || buildPromoSkuSvgDataUrl(it.skuCode, it.skuName, '#d97706')}
                            alt={it.skuName}
                            style={{ width: 42, height: 28, objectFit: 'cover', borderRadius: 6, border: '1px solid var(--border)', flexShrink: 0 }}
                            onError={e => {
                              const fb = buildPromoSkuSvgDataUrl(it.skuCode, it.skuName, '#d97706')
                              if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                            }}
                          />
                          <span>{it.skuName}</span>
                        </div>
                      </td>
                      <td className="right tnum muted">{fmtMoney(it.originalPrice)}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>{fmtMoney(it.flashPrice)}</td>
                      <td className="right tnum">{it.allocatedQuota}</td>
                      <td className="right tnum">{it.soldQty}</td>
                      <td className="right tnum">{it.reservedQty}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: it.remainingQty <= 5 ? 'var(--err)' : 'var(--ok)' }}>{it.remainingQty}</td>
                      <td className="right" onClick={e => e.stopPropagation()}>
                        <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                          <button type="button" className="btn ghost xs" onClick={() => nav(`/flash-sales/${encodeURIComponent(it.slotCode)}`)}>Chi tiết ›</button>
                          <button type="button" className="btn sm" disabled={it.remainingQty <= 0} onClick={() => setReserveModal({ flashSaleItemId: it.id, skuCode: it.skuCode, qty: 1, customerPhone: '0909123456' })}>Giữ chỗ</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card">
            <div className="card-header"><h2 className="card-title">Hàng đợi Stock Reservations (Reserve → Commit / Void)</h2></div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã giữ chỗ</th><th>SKU × SL</th><th>SĐT</th><th>Đơn hàng</th><th className="right">Trợ giá</th><th>Trạng thái</th><th>Hết hạn TTL</th><th className="right">Xử lý</th></tr></thead>
                <tbody>
                  {(fsData.reservations || []).map(r => (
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
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                            <button type="button" className="btn success xs" onClick={() => doAction(() => api.commitReservation({ reservationId: r.reservationId }), `Đã Commit ${r.reservationId}`)}>Commit</button>
                            <button type="button" className="btn danger xs" onClick={() => doAction(() => api.voidReservation({ reservationId: r.reservationId }), `Đã Void/Hoàn kho ${r.reservationId}`)}>Void</button>
                          </div>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {tab === 'bundles' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Danh mục Combo / Gói Sản phẩm Khuyến mãi (Bundles)</h2>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setBundleModal({ bundleCode: '', bundleName: '', regularPriceTotal: 1500000, bundlePrice: 1190000, skuSummary: '', stockQty: 50, isActive: true })}><Icon name="plus" size={14} /> Thêm Combo</button>
            </div>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã Combo</th><th>Tên Combo</th><th>Thành phần SKU</th><th className="right">Giá lẻ</th><th className="right">Giá Combo</th><th className="right">Tồn / Đã bán</th><th className="right">Xóa</th></tr></thead>
              <tbody>
                {(bundles.items || []).map(b => (
                  <tr key={b.id}>
                    <td className="mono"><strong>{b.bundleCode}</strong></td>
                    <td>
                      <div className="row" style={{ gap: 8, alignItems: 'center' }}>
                        <img
                          src={splitMediaUrls(b.imageUrl || '')[0] || buildPromoSkuSvgDataUrl(b.bundleCode, b.bundleName, '#059669')}
                          alt={b.bundleName}
                          style={{ width: 42, height: 28, objectFit: 'cover', borderRadius: 6, border: '1px solid var(--border)', flexShrink: 0 }}
                          onError={e => {
                            const fb = buildPromoSkuSvgDataUrl(b.bundleCode, b.bundleName, '#059669')
                            if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                          }}
                        />
                        <span>{b.bundleName}</span>
                      </div>
                    </td>
                    <td>{b.skuSummary}</td>
                    <td className="right tnum muted">{fmtMoney(b.regularPriceTotal)}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: 'var(--ok)' }}>{fmtMoney(b.bundlePrice)}</td>
                    <td className="right tnum">{b.stockQty} / {b.soldQty}</td>
                    <td className="right">
                      <button type="button" className="btn gray xs" onClick={() => doAction(() => api.deleteBundle(b.id), `Đã xóa ${b.bundleCode}`)}><Icon name="trash" size={12} /></button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={bundles.page} pageSize={bundles.pageSize} totalCount={bundles.totalCount} totalPages={bundles.totalPages} onPage={p => api.bundles({ page: p, pageSize: bundles.pageSize }).then(r => setBundles(r.data))} onPageSize={ps => api.bundles({ page: 1, pageSize: ps }).then(r => setBundles(r.data))} />
        </div>
      )}

      {tab === 'serials' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Lô Phát hành Tem Serial QR &amp; Trạng thái Quét (Issued → Scanned)</h2>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setSerialModal({ batchName: 'Lô Tem Chiến dịch Mới', prefix: 'PR26', count: 20, channel: 'Tem cào QR' })}><Icon name="plus" size={14} /> Tạo Lô Serial</button>
            </div>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Mã lô</th><th>Tên lô</th><th>Tiền tố</th><th>Kênh</th><th className="right">Tổng tạo</th><th className="right">Đã phát</th><th className="right">Đã quét</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {(serials.paged?.items || []).map(sb => (
                  <tr key={sb.id} className="clickable" data-no-row-detail="true" onClick={() => nav(`/serial-batches/${encodeURIComponent(sb.batchCode)}`)}>
                    <td className="mono"><strong>{sb.batchCode}</strong></td>
                    <td>{sb.batchName}</td>
                    <td className="mono">{sb.prefix}</td>
                    <td>{sb.channel}</td>
                    <td className="right tnum">{sb.totalCount}</td>
                    <td className="right tnum">{sb.issuedCount}</td>
                    <td className="right tnum">{sb.scannedCount}</td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/serial-batches/${encodeURIComponent(sb.batchCode)}`)}>Mở lô ›</button>
                        <button type="button" className="btn ghost xs" onClick={() => doAction(() => api.issueSerial(sb.id, { phone: '0908111222' }), `Đã phát 1 mã tem từ lô ${sb.batchCode}`)}>Phát 1 tem</button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {reserveModal && (
        <Modal title={`Giữ chỗ Flash Sale SKU ${reserveModal.skuCode}`} onClose={() => setReserveModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setReserveModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={() => { doAction(() => api.reserveFlashSale(reserveModal), 'Đã Lock tồn kho Flash Sale trong 15 phút!'); setReserveModal(null) }}>Khóa Giữ chỗ (15m TTL)</button>
        </>}>
          <div className="form-grid">
            <Field label="Số lượng mua"><input type="number" min="1" max="5" value={reserveModal.qty} onChange={e => setReserveModal({ ...reserveModal, qty: Number(e.target.value) })} /></Field>
            <Field label="SĐT Khách hàng"><input value={reserveModal.customerPhone} onChange={e => setReserveModal({ ...reserveModal, customerPhone: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {bundleModal && (
        <Modal title="Thêm Combo Khuyến mãi" onClose={() => setBundleModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setBundleModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={() => { doAction(() => api.upsertBundle({ ...bundleModal, regularPriceTotal: Number(bundleModal.regularPriceTotal), bundlePrice: Number(bundleModal.bundlePrice), stockQty: Number(bundleModal.stockQty) }), 'Đã lưu Combo!'); setBundleModal(null) }}>Lưu Combo</button>
        </>}>
          <div className="form-grid">
            <Field label="Mã Combo *"><input value={bundleModal.bundleCode} onChange={e => setBundleModal({ ...bundleModal, bundleCode: e.target.value })} /></Field>
            <Field label="Tên Combo *"><input value={bundleModal.bundleName} onChange={e => setBundleModal({ ...bundleModal, bundleName: e.target.value })} /></Field>
            <Field label="Thành phần SKU"><input value={bundleModal.skuSummary} onChange={e => setBundleModal({ ...bundleModal, skuSummary: e.target.value })} /></Field>
            <Field label="Giá lẻ gốc (đ)"><input type="number" value={bundleModal.regularPriceTotal} onChange={e => setBundleModal({ ...bundleModal, regularPriceTotal: e.target.value })} /></Field>
            <Field label="Giá bán Combo (đ)"><input type="number" value={bundleModal.bundlePrice} onChange={e => setBundleModal({ ...bundleModal, bundlePrice: e.target.value })} /></Field>
            <Field label="Tồn kho Combo"><input type="number" value={bundleModal.stockQty} onChange={e => setBundleModal({ ...bundleModal, stockQty: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {serialModal && (
        <Modal title="Phát hành Lô Tem Serial Chống giả" onClose={() => setSerialModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setSerialModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={() => { doAction(() => api.createSerialBatch({ ...serialModal, count: Number(serialModal.count) }), 'Đã sinh lô Serial QR!'); setSerialModal(null) }}>Sinh Lô Serial</button>
        </>}>
          <div className="form-grid">
            <Field label="Tên lô Serial"><input value={serialModal.batchName} onChange={e => setSerialModal({ ...serialModal, batchName: e.target.value })} /></Field>
            <Field label="Tiền tố"><input value={serialModal.prefix} onChange={e => setSerialModal({ ...serialModal, prefix: e.target.value })} /></Field>
            <Field label="Số lượng tem (1-200)"><input type="number" min="1" max="200" value={serialModal.count} onChange={e => setSerialModal({ ...serialModal, count: e.target.value })} /></Field>
            <Field label="Kênh phát hành"><input value={serialModal.channel} onChange={e => setSerialModal({ ...serialModal, channel: e.target.value })} /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}
