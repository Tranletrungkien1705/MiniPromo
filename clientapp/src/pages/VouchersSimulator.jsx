import React, { useEffect, useState } from 'react'
import { api, fmtMoney, fmtDate, fmtDateTime } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal, Drawer, QrImg } from '../components/Ui'
import { VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui'

export function Vouchers() {
  const [tab, setTab] = useState('vouchers') // vouchers | batches
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [batches, setBatches] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [camps, setCamps] = useState([])
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [campId, setCampId] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selected, setSelected] = useState(null)
  const [showBatch, setShowBatch] = useState(false)
  const [editVoucher, setEditVoucher] = useState(null)
  const [msg, setMsg] = useState(null)

  const loadCamps = () => api.campaigns().then(r => setCamps(Array.isArray(r.data) ? r.data : (r.data.items || []))).catch(() => {})

  const load = async (p = page, ps = pageSize) => {
    if (tab === 'vouchers') {
      const r = await api.vouchers({ q, campaignId: campId || undefined, status: status === '' ? undefined : Number(status), page: p, pageSize: ps })
      setData(r.data)
    } else {
      const r = await api.voucherBatches({ campaignId: campId || undefined, page: p, pageSize: ps })
      setBatches(r.data)
    }
  }
  useEffect(() => { loadCamps() }, [])
  useEffect(() => { load(page, pageSize) }, [tab, page, pageSize, status, campId])

  const rows = data.items || []
  const batchRows = batches.items || []

  useVinaPageExport(
    tab === 'vouchers'
      ? {
          title: 'Kho mã Voucher & Đổi thưởng',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Kho mã Voucher',
            sheetName: 'KhoVoucher',
            fileName: 'kho-voucher.xlsx',
            columns: [
              { header: 'Mã Voucher', key: 'code', width: 20 },
              { header: 'Chiến dịch', key: 'campaign', width: 28 },
              { header: 'Mệnh giá', key: 'discountValue', width: 16 },
              { header: 'Đơn tối thiểu', key: 'minOrderAmount', width: 16 },
              { header: 'Xếp chồng', key: 'isStackable', width: 12 },
              { header: 'Trạng thái', key: 'statusText', width: 16 },
              { header: 'Người sử dụng', key: 'redeemedBy', width: 22 }
            ],
            rows
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'KHO MÃ VOUCHER & ĐỔI THƯỞNG',
            subtitle: `Trang ${data.page} · Tổng ${data.totalCount} mã voucher`,
            fileName: 'kho-voucher.pdf',
            columns: [
              { header: 'Mã Voucher', key: 'code', width: 18 },
              { header: 'Chiến dịch', key: 'campaign', width: 24 },
              { header: 'Mệnh giá', key: 'discountValue', width: 14, align: 'right' },
              { header: 'Đơn tối thiểu', key: 'minOrderAmount', width: 14, align: 'right' },
              { header: 'Trạng thái', key: 'statusText', width: 14 },
              { header: 'Người sử dụng', key: 'redeemedBy', width: 18 }
            ],
            rows
          })
        }
      : {
          title: 'Lô phát hành Voucher hàng loạt (Batches)',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Danh sách Lô phát hành Voucher hàng loạt',
            sheetName: 'LoVoucher',
            fileName: 'lo-phat-hanh-voucher.xlsx',
            columns: [
              { header: 'Mã lô', key: 'batchCode', width: 18 },
              { header: 'Tên lô', key: 'batchName', width: 28 },
              { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
              { header: 'Mệnh giá / %', key: 'discountValue', width: 16 },
              { header: 'Đơn tối thiểu', key: 'minOrderAmount', width: 16 },
              { header: 'Số lượng mã', key: 'totalGenerated', width: 14 }
            ],
            rows: batchRows
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'DANH SÁCH LÔ PHÁT HÀNH VOUCHER HÀNG LOẠT',
            subtitle: `Trang ${batches.page} · Tổng ${batches.totalCount} lô phát hành`,
            fileName: 'lo-phat-hanh-voucher.pdf',
            columns: [
              { header: 'Mã lô', key: 'batchCode', width: 16 },
              { header: 'Tên lô', key: 'batchName', width: 26 },
              { header: 'Chiến dịch', key: 'campaignCode', width: 14 },
              { header: 'Ưu đãi', key: 'discountValue', width: 14 },
              { header: 'SL mã', key: 'totalGenerated', width: 12 }
            ],
            rows: batchRows
          })
        },
    [tab, rows, data.page, data.totalCount, batchRows, batches.page, batches.totalCount]
  )

  const remove = async (e, v) => {
    e.stopPropagation()
    if (!confirm(`Xóa voucher ${v.code}?`)) return
    try {
      const r = await api.deleteVoucher(v.id)
      setMsg({ ok: true, text: r.data.msg })
      load(page, pageSize)
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'vouchers' ? 'active' : ''}`} onClick={() => { setTab('vouchers'); setPage(1) }}>Kho mã Voucher</button>
        <button type="button" className={`tab-btn ${tab === 'batches' ? 'active' : ''}`} onClick={() => { setTab('batches'); setPage(1) }}>Lô phát hành hàng loạt (Batches)</button>
      </div>

      {tab === 'vouchers' ? (
        <div className="card">
          <div className="card-header">
            <h1 className="card-title">Kho mã Voucher & Đổi thưởng</h1>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setShowBatch(true)}><Icon name="plus" size={14} /> Sinh lô Voucher</button>
            </div>
          </div>

          <VinaSavedViewsBar
            appCode="minipromo"
            screenKey="vouchers"
            apiBaseUrl="/api/v1/saved-views"
            currentFilters={{ q, campId, status }}
            defaultViews={[
              { id: 'unused-vouchers', name: 'Chưa dùng', isPinned: true, filters: { status: '0' } },
              { id: 'redeemed-vouchers', name: 'Đã sử dụng', isPinned: true, filters: { status: '1' } },
              { id: 'expired-vouchers', name: 'Hết hạn (Cần Re-engage)', isPinned: false, filters: { status: '2' } }
            ]}
            onApplyView={(f) => {
              setQ(f.q || '')
              setCampId(f.campId !== undefined ? String(f.campId) : '')
              setStatus(f.status !== undefined ? String(f.status) : '')
              setPage(1)
            }}
            onResetFilters={() => {
              setQ('')
              setCampId('')
              setStatus('')
              setPage(1)
            }}
          />

          <div className="filter-bar">
            <div className="f-item" style={{ maxWidth: 260 }}>
              <label>Tìm mã voucher / SĐT / khách hàng</label>
              <input placeholder="VD: TET-VCH, VQR15..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
            </div>
            <div className="f-item" style={{ maxWidth: 210 }}>
              <label>Chiến dịch</label>
              <select value={campId} onChange={e => { setCampId(e.target.value); setPage(1) }}>
                <option value="">— Tất cả chiến dịch —</option>
                {camps.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </div>
            <div className="f-item" style={{ maxWidth: 170 }}>
              <label>Trạng thái</label>
              <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
                <option value="">— Tất cả —</option>
                <option value="0">Chưa dùng</option>
                <option value="1">Đã sử dụng</option>
                <option value="2">Hết hạn</option>
                <option value="3">Đã thu hồi</option>
              </select>
            </div>
            <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
          </div>

          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã Voucher</th><th>Chiến dịch</th><th className="right">Ưu đãi</th><th className="right">Đơn tối thiểu</th><th>Stack</th><th>Hạn dùng</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {rows.map(v => (
                  <tr key={v.id} className="clickable" onClick={() => setSelected(v)}>
                    <td className="mono" style={{ fontWeight: 700 }}>{v.code}</td>
                    <td><div className="cell-ellipsis">{v.campaign} <span className="pill mono">{v.campaignCode}</span></div></td>
                    <td className="right tnum" style={{ fontWeight: 600 }}>
                      {v.discountType === 1 ? `${v.discountPercent}% (tối đa ${fmtMoney(v.maxDiscountAmount || v.discountValue)})` : fmtMoney(v.discountValue)}
                    </td>
                    <td className="right tnum muted">{v.minOrderAmount > 0 ? fmtMoney(v.minOrderAmount) : '0đ'}</td>
                    <td><Badge text={v.isStackable ? 'Cộng dồn' : 'Độc quyền'} css={v.isStackable ? 'primary' : 'secondary'} /></td>
                    <td className="tnum muted">{fmtDate(v.expiresAt)}</td>
                    <td><Badge text={v.statusText} css={v.statusCss} /></td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        {v.status === 0 && <button type="button" className="btn ghost xs" title="Sửa" onClick={() => setEditVoucher(v)}><Icon name="edit" size={12} /></button>}
                        {v.status !== 1 && <button type="button" className="btn gray xs" title="Xóa" onClick={(e) => remove(e, v)}><Icon name="trash" size={12} /></button>}
                      </div>
                    </td>
                  </tr>
                ))}
                {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có mã voucher phù hợp.</td></tr>}
              </tbody>
            </table>
          </div>
          <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
            onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
        </div>
      ) : (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Danh sách Lô phát hành Voucher hàng loạt</h2>
            <button type="button" className="btn sm" onClick={() => setShowBatch(true)}><Icon name="plus" size={14} /> Tạo lô phát hành mới</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã lô</th><th>Tên lô</th><th>Chiến dịch</th><th className="right">Ưu đãi</th><th className="right">Đơn tối thiểu</th><th>Stack</th><th className="right">Số lượng mã</th><th>Hạn dùng</th></tr></thead>
              <tbody>
                {batchRows.map(b => (
                  <tr key={b.id}>
                    <td className="mono" style={{ fontWeight: 700 }}>{b.batchCode}</td>
                    <td><div className="cell-ellipsis">{b.batchName}</div></td>
                    <td><span className="pill mono">{b.campaignCode}</span> {b.campaign}</td>
                    <td className="right tnum" style={{ fontWeight: 600 }}>
                      {b.discountType === 1 ? `${b.discountPercent}% (max ${fmtMoney(b.maxDiscountAmount || b.discountValue)})` : fmtMoney(b.discountValue)}
                    </td>
                    <td className="right tnum">{fmtMoney(b.minOrderAmount)}</td>
                    <td><Badge text={b.isStackable ? 'Cộng dồn' : 'Độc quyền'} css={b.isStackable ? 'primary' : 'secondary'} /></td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{b.totalGenerated}</td>
                    <td className="tnum muted">{fmtDate(b.expiresAt)}</td>
                  </tr>
                ))}
                {batchRows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có lô phát hành nào.</td></tr>}
              </tbody>
            </table>
          </div>
          <Pager page={batches.page} pageSize={pageSize} totalCount={batches.totalCount} totalPages={batches.totalPages}
            onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
        </div>
      )}

      {selected && (
        <VoucherDetailDrawer v={selected} onClose={() => setSelected(null)} onChanged={(m) => { setMsg({ ok: true, text: m }); setSelected(null); load(page, pageSize) }} />
      )}
      {showBatch && (
        <VoucherBatchModal camps={camps} onClose={() => setShowBatch(false)} onSaved={(m) => { setShowBatch(false); setMsg({ ok: true, text: m }); load(1, pageSize) }} />
      )}
      {editVoucher && (
        <VoucherEditModal v={editVoucher} onClose={() => setEditVoucher(null)} onSaved={(m) => { setEditVoucher(null); setMsg({ ok: true, text: m }); load(page, pageSize) }} />
      )}
    </>
  )
}

function VoucherDetailDrawer({ v, onClose, onChanged }) {
  const [name, setName] = useState('')
  const [phone, setPhone] = useState('')
  const [orderAmount, setOrderAmount] = useState(Math.max(500000, v.minOrderAmount || 500000))
  const [orderRef, setOrderRef] = useState('ORD-2026-001')
  const [voidReason, setVoidReason] = useState('')
  const [err, setErr] = useState('')

  const redeem = async () => {
    try {
      const r = await api.redeemVoucher({
        campaignCode: v.campaignCode, code: v.code, name: name || 'Khách tại quầy',
        phone, orderAmount: Number(orderAmount), orderRef
      })
      onChanged(r.data.msg)
    } catch (e) { setErr(e.message) }
  }

  const doVoid = async () => {
    try {
      const r = await api.voidVoucher(v.id, voidReason || 'Thu hồi theo yêu cầu')
      onChanged(r.data.msg)
    } catch (e) { setErr(e.message) }
  }

  return (
    <Drawer title={`Voucher ${v.code}`} subtitle={`${v.campaign} (${v.campaignCode})`}
      badge={<Badge text={v.statusText} css={v.statusCss} />}
      onClose={onClose}
      footer={v.status !== 3 ? (
        <div className="row" style={{ gap: 6 }}>
          <input style={{ width: 200, padding: '4px 8px', fontSize: 12 }} placeholder="Lý do thu hồi (Void)..." value={voidReason} onChange={e => setVoidReason(e.target.value)} />
          <button type="button" className="btn danger sm" onClick={doVoid}>Thu hồi Voucher (Void)</button>
        </div>
      ) : null}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center', marginBottom: 14, gap: 12 }}>
        <div className="dl" style={{ flex: 1, marginBottom: 0 }}>
          <div className="dl-item"><span className="k">Mã Voucher</span><span className="v mono">{v.code}</span></div>
          <div className="dl-item"><span className="k">Loại & Giá trị</span><span className="v tnum">{v.discountType === 1 ? `${v.discountPercent}% (Max ${fmtMoney(v.maxDiscountAmount)})` : fmtMoney(v.discountValue)}</span></div>
          <div className="dl-item"><span className="k">Đơn tối thiểu</span><span className="v tnum">{fmtMoney(v.minOrderAmount)}</span></div>
          <div className="dl-item"><span className="k">Xếp chồng</span><span className="v">{v.isStackable ? 'Cho phép cộng dồn' : 'Độc quyền (Exclusive)'}</span></div>
          <div className="dl-item"><span className="k">Hạn sử dụng</span><span className="v tnum">{fmtDate(v.expiresAt)}</span></div>
        </div>
        <QrImg text={v.code} size={82} />
      </div>

      {v.status === 0 ? (
        <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
          <div className="section-h" style={{ marginTop: 0 }}>Kiểm tra điều kiện & Áp dụng Voucher</div>
          <div className="form-grid">
            <Field label="Tên khách hàng"><input placeholder="VD: Nguyễn Văn An" value={name} onChange={e => setName(e.target.value)} /></Field>
            <Field label="Số điện thoại"><input placeholder="VD: 0909888777" value={phone} onChange={e => setPhone(e.target.value)} /></Field>
            <Field label="Giá trị đơn hàng (đ)"><input type="number" value={orderAmount} onChange={e => setOrderAmount(e.target.value)} /></Field>
            <Field label="Mã đơn hàng (OrderRef)"><input value={orderRef} onChange={e => setOrderRef(e.target.value)} /></Field>
          </div>
          <div style={{ marginTop: 12 }}><button type="button" className="btn sm" onClick={redeem}>Xác nhận áp dụng Voucher</button></div>
        </div>
      ) : (
        <div className="dl">
          <div className="dl-item"><span className="k">Người sử dụng</span><span className="v">{v.redeemedBy || '—'} ({v.redeemedPhone || '—'})</span></div>
          <div className="dl-item"><span className="k">Đơn hàng</span><span className="v mono">{v.redeemedOrderRef || '—'} · {v.redeemedOrderAmount ? fmtMoney(v.redeemedOrderAmount) : '—'}</span></div>
          <div className="dl-item"><span className="k">Thời điểm đổi</span><span className="v tnum">{fmtDateTime(v.redeemedAt)}</span></div>
          {v.voidReason && <div className="dl-item"><span className="k">Lý do thu hồi</span><span className="v">{v.voidReason}</span></div>}
        </div>
      )}
    </Drawer>
  )
}

function VoucherBatchModal({ camps, onClose, onSaved }) {
  const [f, setF] = useState({
    campaignId: camps[0]?.id || '',
    batchName: '',
    count: 10,
    prefix: '',
    discountType: 0,
    discountValue: 100000,
    discountPercent: 10,
    maxDiscountAmount: 150000,
    minOrderAmount: 300000,
    isStackable: true,
    expiresAt: ''
  })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      if (!f.campaignId) { setErr('Cần chọn chiến dịch.'); return }
      const r = await api.generateVoucherBatch({
        ...f,
        campaignId: Number(f.campaignId),
        count: Number(f.count),
        discountType: Number(f.discountType),
        discountValue: Number(f.discountValue),
        discountPercent: Number(f.discountPercent),
        maxDiscountAmount: Number(f.maxDiscountAmount),
        minOrderAmount: Number(f.minOrderAmount),
        expiresAt: f.expiresAt || null
      })
      onSaved(r.data.msg)
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Phát hành Lô Voucher hàng loạt (Batch Generator)" wide onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Phát hành lô Voucher</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Chiến dịch áp dụng *">
          <select value={f.campaignId} onChange={e => setF({ ...f, campaignId: e.target.value })}>
            {camps.length === 0 && <option value="">— Chưa có chiến dịch —</option>}
            {camps.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
            {f.campaignId && !camps.some(c => String(c.id) === String(f.campaignId)) && (
              <option value={f.campaignId}>Chiến dịch #{f.campaignId}</option>
            )}
          </select>
        </Field>
        <Field label="Tên lô phát hành"><input placeholder="VD: Lô Flash Sale 12.12" value={f.batchName} onChange={e => setF({ ...f, batchName: e.target.value })} /></Field>
        <Field label="Số lượng mã (1–500)"><input type="number" min="1" max="500" value={f.count} onChange={e => setF({ ...f, count: e.target.value })} /></Field>
        <Field label="Tiền tố mã (Prefix)"><input placeholder="VD: VIP12" value={f.prefix} onChange={e => setF({ ...f, prefix: e.target.value })} /></Field>
        <Field label="Loại ưu đãi">
          <select value={f.discountType} onChange={e => setF({ ...f, discountType: Number(e.target.value) })}>
            <option value={0}>Giảm tiền cố định (đ)</option>
            <option value={1}>Giảm theo % (có trần tối đa)</option>
          </select>
        </Field>
        {Number(f.discountType) === 0 ? (
          <Field label="Mệnh giá giảm (đ)"><input type="number" min="1000" value={f.discountValue} onChange={e => setF({ ...f, discountValue: e.target.value })} /></Field>
        ) : (
          <>
            <Field label="Phần trăm giảm (%)"><input type="number" min="1" max="100" value={f.discountPercent} onChange={e => setF({ ...f, discountPercent: e.target.value })} /></Field>
            <Field label="Giảm tối đa (MaxCap đ)"><input type="number" min="0" value={f.maxDiscountAmount} onChange={e => setF({ ...f, maxDiscountAmount: e.target.value })} /></Field>
          </>
        )}
        <Field label="Giá trị đơn tối thiểu (đ)"><input type="number" min="0" value={f.minOrderAmount} onChange={e => setF({ ...f, minOrderAmount: e.target.value })} /></Field>
        <Field label="Ngày hết hạn"><input type="date" value={f.expiresAt} onChange={e => setF({ ...f, expiresAt: e.target.value })} /></Field>
      </div>
      <div style={{ marginTop: 12 }}>
        <label className="row" style={{ cursor: 'pointer' }}>
          <input type="checkbox" checked={f.isStackable} onChange={e => setF({ ...f, isStackable: e.target.checked })} />
          <span>Cho phép xếp chồng (Stackable) với các mã cộng dồn khác trong giỏ hàng</span>
        </label>
      </div>
    </Modal>
  )
}

function VoucherEditModal({ v, onClose, onSaved }) {
  const [f, setF] = useState({
    discountType: v.discountType || 0,
    discountValue: v.discountValue || 0,
    discountPercent: v.discountPercent || 0,
    maxDiscountAmount: v.maxDiscountAmount || 0,
    minOrderAmount: v.minOrderAmount || 0,
    isStackable: !!v.isStackable
  })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      const r = await api.updateVoucher(v.id, {
        ...f, discountType: Number(f.discountType), discountValue: Number(f.discountValue),
        discountPercent: Number(f.discountPercent), maxDiscountAmount: Number(f.maxDiscountAmount), minOrderAmount: Number(f.minOrderAmount)
      })
      onSaved(r.data.msg)
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title={`Chỉnh sửa Voucher ${v.code}`} onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu thay đổi</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Mệnh giá (đ)"><input type="number" value={f.discountValue} onChange={e => setF({ ...f, discountValue: e.target.value })} /></Field>
        <Field label="Đơn tối thiểu (đ)"><input type="number" value={f.minOrderAmount} onChange={e => setF({ ...f, minOrderAmount: e.target.value })} /></Field>
        <Field label="Phần trăm giảm (%)"><input type="number" value={f.discountPercent} onChange={e => setF({ ...f, discountPercent: e.target.value })} /></Field>
        <Field label="Giảm tối đa (đ)"><input type="number" value={f.maxDiscountAmount} onChange={e => setF({ ...f, maxDiscountAmount: e.target.value })} /></Field>
      </div>
      <div style={{ marginTop: 12 }}>
        <label className="row" style={{ cursor: 'pointer' }}>
          <input type="checkbox" checked={f.isStackable} onChange={e => setF({ ...f, isStackable: e.target.checked })} />
          <span>Cho phép cộng dồn (Stackable)</span>
        </label>
      </div>
    </Modal>
  )
}

export function CartSimulator() {
  const [orderAmount, setOrderAmount] = useState(1600000)
  const [codesText, setCodesText] = useState('TT12-VCH-002, VQR15-0003, TET-VCH-001')
  const [customerTier, setCustomerTier] = useState('VIP')
  const [policyMode, setPolicyMode] = useState('BestForCustomer')
  const [isConcentratedPromo, setIsConcentratedPromo] = useState(false)
  const [available, setAvailable] = useState([])
  const [res, setRes] = useState(null)
  const [ruleEval, setRuleEval] = useState(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    api.vouchers({ status: 0, page: 1, pageSize: 50 }).then(r => setAvailable(r.data.items || [])).catch(() => {})
  }, [])

  const runSim = async (overrideCodes) => {
    try {
      setErr('')
      const codes = (overrideCodes ?? codesText).split(/[,;\n\s]+/).map(s => s.trim()).filter(Boolean)
      const [r, re] = await Promise.all([
        api.simulateCart({ orderAmount: Number(orderAmount), voucherCodes: codes }),
        api.evaluateCart({ orderAmount: Number(orderAmount), totalQty: 2, voucherCodes: codes, customerTier, policyMode, isConcentratedPromo }).catch(() => ({ data: null }))
      ])
      setRes(r.data)
      setRuleEval(re?.data)
    } catch (e) { setErr(e.message) }
  }

  useEffect(() => { runSim() }, [])

  const toggleCode = (code) => {
    const cur = codesText.split(/[,;\n\s]+/).map(s => s.trim()).filter(Boolean)
    const exists = cur.some(x => x.toUpperCase() === code.toUpperCase())
    const next = exists ? cur.filter(x => x.toUpperCase() !== code.toUpperCase()) : [...cur, code]
    const nextStr = next.join(', ')
    setCodesText(nextStr)
    runSim(nextStr)
  }

  const simExportRows = [
    ...(ruleEval?.applied || []).map(a => ({ code: a.code, name: a.name, mechanism: a.group, status: 'ÁP DỤNG (Rule)', discountApplied: a.discountApplied, reason: `Nguồn: ${a.source}` })),
    ...(ruleEval?.rejections || []).map(r => ({ code: r.code, name: r.name, mechanism: r.group, status: 'LOẠI / XUNG ĐỘT', discountApplied: 0, reason: r.reason })),
    ...(res?.evaluations || []).map(ev => ({ code: ev.code, name: ev.campaignName || 'Voucher', mechanism: ev.isStackable ? 'Stackable' : 'Exclusive', status: ev.applied ? 'ÁP DỤNG (Voucher)' : ev.eligible ? 'BỊ LOẠI' : 'KHÔNG ĐỦ ĐK', discountApplied: ev.discountApplied, reason: ev.reason }))
  ]

  useVinaPageExport({
    title: 'Giả lập Xếp chồng Giỏ hàng NĐ 81/2018',
    onExportExcel: res
      ? () => api.exportTableXlsx({
          title: `Kết quả Giả lập Giỏ hàng ${fmtMoney(res.orderAmount)} (Sau giảm: ${fmtMoney(res.finalAmount)})`,
          sheetName: 'GiaLapXepChong',
          fileName: 'gia-lap-xep-chong-nd81.xlsx',
          columns: [
            { header: 'Mã ưu đãi', key: 'code', width: 20 },
            { header: 'Chương trình / Rule', key: 'name', width: 28 },
            { header: 'Nhóm / Cơ chế', key: 'mechanism', width: 16 },
            { header: 'Kết quả', key: 'status', width: 18 },
            { header: 'Giảm thực tế (đ)', key: 'discountApplied', width: 18 },
            { header: 'Giải trình', key: 'reason', width: 38 }
          ],
          rows: simExportRows
        })
      : null,
    onExportPdf: res
      ? () => api.exportTablePdf({
          title: 'KẾT QUẢ GIẢ LẬP GIỎ HÀNG & MA TRẬN XẾP CHỒNG NĐ 81',
          subtitle: `Đơn gốc: ${fmtMoney(res.orderAmount)} · Giảm Voucher: ${fmtMoney(res.totalDiscount)} (${res.discountRatePct}%) · Thanh toán: ${fmtMoney(res.finalAmount)}`,
          fileName: 'gia-lap-xep-chong-nd81.pdf',
          columns: [
            { header: 'Mã', key: 'code', width: 16 },
            { header: 'Chương trình / Rule', key: 'name', width: 24 },
            { header: 'Cơ chế', key: 'mechanism', width: 14 },
            { header: 'Kết quả', key: 'status', width: 16 },
            { header: 'Giảm (đ)', key: 'discountApplied', width: 14 },
            { header: 'Giải trình', key: 'reason', width: 26 }
          ],
          rows: simExportRows
        })
      : null
  }, [res, ruleEval])

  return (
    <>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h1 className="card-title">Giả lập Giỏ hàng, Rule Engine &amp; Ma trận Xếp chồng NĐ 81</h1></div>
          <div className="form-grid">
            <Field label="Tổng giá trị đơn hàng (đ) *">
              <input type="number" min="0" step="50000" value={orderAmount} onChange={e => setOrderAmount(e.target.value)} />
            </Field>
            <Field label="Danh sách mã Voucher thử nghiệm (cách nhau dấu phẩy)">
              <input value={codesText} onChange={e => setCodesText(e.target.value)} placeholder="VD: TT12-VCH-002, VQR15-0003, TET-VCH-001" />
            </Field>
            <Field label="Hạng khách hàng">
              <select value={customerTier} onChange={e => setCustomerTier(e.target.value)}>
                <option value="VIP">VIP</option><option value="B2B">B2B</option><option value="ALL">Khách thường</option>
              </select>
            </Field>
            <Field label="Chế độ giải xung đột">
              <select value={policyMode} onChange={e => setPolicyMode(e.target.value)}>
                <option value="BestForCustomer">Lợi nhất cho Khách (BestForCustomer)</option>
                <option value="HighestPriority">Ưu tiên Rule cao nhất (HighestPriority)</option>
              </select>
            </Field>
          </div>
          <label className="row" style={{ marginTop: 8 }}>
            <input type="checkbox" checked={isConcentratedPromo} onChange={e => setIsConcentratedPromo(e.target.checked)} />
            <span>Chương trình KM Tập trung (NĐ 128/2024: Cho phép tổng giảm &gt; 50%, mặc định giới hạn trần 50% theo NĐ 81)</span>
          </label>
          <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
            <div className="row" style={{ gap: 6 }}>
              <button type="button" className="btn ghost xs" onClick={() => { setOrderAmount(600000); setCodesText('TT12-VCH-002, VQR15-0003'); runSim('TT12-VCH-002, VQR15-0003') }}>Kịch bản 2 mã Stackable</button>
              <button type="button" className="btn ghost xs" onClick={() => { setOrderAmount(1500000); setCodesText('TET-VCH-001, TT12-VCH-002, VQR15-0003'); runSim('TET-VCH-001, TT12-VCH-002, VQR15-0003') }}>Kịch bản Xung đột Exclusive</button>
              <button type="button" className="btn ghost xs" onClick={() => { setOrderAmount(250000); setCodesText('TET-VCH-001, VQR15-0003'); runSim('TET-VCH-001, VQR15-0003') }}>Đơn chưa đạt MinOrder</button>
            </div>
            <button type="button" className="btn sm" onClick={() => runSim()}><Icon name="cart" size={14} /> Tính toán giảm giá</button>
          </div>
          <div className="section-h">Chọn nhanh Voucher chưa dùng trong kho ({available.length})</div>
          <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
            {available.slice(0, 12).map(v => {
              const active = codesText.toUpperCase().includes(v.code.toUpperCase())
              return (
                <button key={v.id} type="button" className={`btn xs ${active ? '' : 'ghost'}`} onClick={() => toggleCode(v.code)}>
                  <span className="mono">{v.code}</span> · {v.isStackable ? 'Stack' : 'Excl'} ({v.discountType === 1 ? `${v.discountPercent}%` : fmtMoney(v.discountValue)})
                </button>
              )
            })}
          </div>
        </div>

        {res && (
          <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
            <div className="card-header" style={{ borderColor: 'var(--brand-border)' }}>
              <h2 className="card-title">Kết quả tính giá giỏ hàng</h2>
              {res.hasConflict && <Badge text="Phát hiện xung đột Exclusive" css="warning" />}
            </div>
            <div className="dl">
              <div className="dl-item"><span className="k">Giá trị đơn gốc</span><span className="v tnum">{fmtMoney(res.orderAmount)}</span></div>
              <div className="dl-item"><span className="k">Tổng giảm Voucher</span><span className="v tnum" style={{ color: 'var(--ok)', fontSize: 17 }}>{fmtMoney(res.totalDiscount)} ({res.discountRatePct}%)</span></div>
              <div className="dl-item"><span className="k">Sau Voucher</span><span className="v tnum" style={{ color: 'var(--brand)', fontSize: 18 }}>{fmtMoney(res.finalAmount)}</span></div>
              {ruleEval && (
                <div className="dl-item"><span className="k">Rule Engine + NĐ 81 (Max {ruleEval.decree81MaxCapPct}%)</span><span className="v tnum" style={{ color: 'var(--ok)' }}>Giảm tổng {fmtMoney(ruleEval.totalDiscount)} ({ruleEval.effectiveDiscountPct}%)</span></div>
              )}
            </div>
            <p style={{ margin: 0, fontWeight: 600 }}>{res.summary}</p>
          </div>
        )}
      </div>

      {ruleEval && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Đánh giá Rule Engine &amp; StackingMatrix Đa tầng</h2>
            {ruleEval.conflictDetected && <Badge text="StackingMatrix đã lọc xung đột" css="warning" />}
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Tên chương trình / Rule</th><th>Nhóm</th><th>Nguồn</th><th className="right">Tiền giảm thực tế</th><th>Trạng thái / Lý do</th></tr></thead>
              <tbody>
                {(ruleEval.applied || []).map((a, i) => (
                  <tr key={`app-${i}`}>
                    <td className="mono"><strong>{a.code}</strong></td>
                    <td>{a.name}</td>
                    <td><Badge text={a.group} css="primary" /></td>
                    <td>{a.source}</td>
                    <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(a.discountApplied)}</td>
                    <td><Badge text="ÁP DỤNG" css="success" /></td>
                  </tr>
                ))}
                {(ruleEval.rejections || []).map((r, i) => (
                  <tr key={`rej-${i}`}>
                    <td className="mono">{r.code}</td>
                    <td>{r.name}</td>
                    <td><Badge text={r.group} css="secondary" /></td>
                    <td>Rule/Voucher</td>
                    <td className="right tnum muted">0đ</td>
                    <td>{r.reason}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {res && (
        <div className="card">
          <div className="card-header"><h2 className="card-title">Chi tiết đánh giá từng mã Voucher trong giỏ hàng</h2></div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã Voucher</th><th>Chiến dịch</th><th>Cơ chế</th><th className="right">Đơn tối thiểu</th><th className="right">Tiền giảm áp dụng</th><th>Kết quả</th><th>Giải trình quy tắc</th></tr></thead>
              <tbody>
                {(res.evaluations || []).map((ev, i) => (
                  <tr key={i}>
                    <td className="mono" style={{ fontWeight: 700 }}>{ev.code}</td>
                    <td>{ev.campaignName || '—'}</td>
                    <td><Badge text={ev.isStackable ? 'Stackable' : 'Exclusive'} css={ev.isStackable ? 'primary' : 'secondary'} /></td>
                    <td className="right tnum">{fmtMoney(ev.minOrderAmount)}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: ev.applied ? 'var(--ok)' : 'var(--text-muted)' }}>{fmtMoney(ev.discountApplied)}</td>
                    <td><Badge text={ev.applied ? 'ÁP DỤNG' : ev.eligible ? 'BỊ LOẠI (XUNG ĐỘT)' : 'KHÔNG ĐỦ ĐK'} css={ev.applied ? 'success' : ev.eligible ? 'warning' : 'danger'} /></td>
                    <td><div className="cell-ellipsis" title={ev.reason}>{ev.reason}</div></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </>
  )
}
