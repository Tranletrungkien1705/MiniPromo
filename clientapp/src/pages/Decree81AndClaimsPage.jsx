import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney, fmtDate } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui'

export default function Decree81AndClaimsPage() {
  const nav = useNavigate()
  const [tab, setTab] = useState('filings')
  const [filings, setFilings] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [claims, setClaims] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [msg, setMsg] = useState(null)
  const [filingModal, setFilingModal] = useState(null)
  const [claimModal, setClaimModal] = useState(null)

  const load = async (fp = filings.page, fps = filings.pageSize, cp = claims.page, cps = claims.pageSize) => {
    try {
      const [f, c] = await Promise.all([api.tradeFilings({ page: fp, pageSize: fps }), api.claims({ page: cp, pageSize: cps })])
      setFilings(f.data)
      setClaims(c.data)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  useEffect(() => { load(1, 15, 1, 15) }, [])

  const claimRows = claims.items || []
  useVinaPageExport(
    tab === 'filings'
      ? {
          title: 'Hồ sơ Công bố Sở Công Thương NĐ 81/2018',
          onExportExcel: () => api.exportFilingsXlsx(),
          onExportPdf: () => api.exportFilingsPdf()
        }
      : {
          title: 'Hồ sơ Trả thưởng & Khấu trừ Thuế TNCN 10%',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Danh sách Hồ sơ Trả thưởng & Khấu trừ Thuế TNCN 10%',
            sheetName: 'TraThuongTNCN',
            fileName: 'minipromo-claims-tncn.xlsx',
            columns: [
              { header: 'Khách trúng giải', key: 'customerName', width: 24 },
              { header: 'SĐT', key: 'phone', width: 14 },
              { header: 'CCCD', key: 'idCardNo', width: 16 },
              { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
              { header: 'Giải thưởng', key: 'prizeName', width: 26 },
              { header: 'Giá trị giải (đ)', key: 'prizeValue', width: 18 },
              { header: 'Thuế TNCN 10%', key: 'pitTaxAmount', width: 18 },
              { header: 'Thực nhận (đ)', key: 'netPrizeValue', width: 18 },
              { header: 'Trạng thái', key: 'deliveryStatus', width: 16 }
            ],
            rows: claimRows
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'HỒ SƠ TRẢ THƯỞNG & KHẤU TRỪ THUẾ TNCN 10%',
            subtitle: `Trang ${claims.page} · Tổng ${claims.totalCount} hồ sơ trả thưởng`,
            fileName: 'minipromo-claims-tncn.pdf',
            columns: [
              { header: 'Khách trúng', key: 'customerName', width: 20 },
              { header: 'Chiến dịch', key: 'campaignCode', width: 14 },
              { header: 'Giải thưởng', key: 'prizeName', width: 22 },
              { header: 'Giá trị giải', key: 'prizeValue', width: 16 },
              { header: 'Thuế TNCN', key: 'pitTaxAmount', width: 14 },
              { header: 'Thực nhận', key: 'netPrizeValue', width: 16 },
              { header: 'Trạng thái', key: 'deliveryStatus', width: 14 }
            ],
            rows: claimRows
          })
        },
    [tab, claimRows, claims.page, claims.totalCount]
  )

  return (
    <>
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'filings' ? 'active' : ''}`} onClick={() => setTab('filings')}>
          1. Công bố Sở Công Thương &amp; NĐ 81/2018 ({filings.totalCount})
        </button>
        <button type="button" className={`tab-btn ${tab === 'claims' ? 'active' : ''}`} onClick={() => setTab('claims')}>
          2. Trả thưởng &amp; Khấu trừ Thuế TNCN 10% ({claims.totalCount})
        </button>
      </div>

      {tab === 'filings' ? (
        <div className="card">
          <div className="card-header">
            <h1 className="card-title">Theo dõi Hồ sơ Sở Công Thương &amp; Nghĩa vụ NSNN 50% (NĐ 81/2018 &amp; 128/2024)</h1>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setFilingModal({ filingNo: '', campaignCode: 'TET2026', authorityName: 'Sở Công Thương TP.HCM', promoForm: 'Quay số may mắn >= 100Tr', totalPrizeValue: 100000000, maxDiscountPctApplied: 35, isConcentratedProgram: false, unclaimedPrizeValue: 0, filingStatus: 'Submitted', notes: '' })}><Icon name="plus" size={14} /> Đăng ký Hồ sơ NĐ 81</button>
            </div>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Số văn bản</th><th>Chiến dịch</th><th>Cơ quan</th><th>Hình thức</th><th className="right">Tổng giải</th><th className="right">Trần % giảm</th><th className="right">Giải tồn (45d)</th><th className="right">Nộp NSNN 50%</th><th>Trạng thái</th><th className="right">Xóa</th></tr></thead>
              <tbody>
                {(filings.items || []).map(f => (
                  <tr key={f.id} className="clickable" data-no-row-detail="true" onClick={() => f.campaignCode && nav(`/campaigns/${encodeURIComponent(f.campaignCode)}?tab=legal`)}>
                    <td className="mono"><strong>{f.filingNo}</strong></td>
                    <td className="mono" style={{ color: 'var(--brand)', fontWeight: 600 }}>{f.campaignCode}</td>
                    <td>{f.authorityName}</td>
                    <td>{f.promoForm}</td>
                    <td className="right tnum">{fmtMoney(f.totalPrizeValue)}</td>
                    <td className="right tnum">
                      <Badge text={`${f.maxDiscountPctApplied}% ${f.isConcentratedProgram ? '(Tập trung)' : ''}`} css={f.maxDiscountPctApplied > 50 && f.isConcentratedProgram ? 'warning' : 'primary'} />
                    </td>
                    <td className="right tnum">{fmtMoney(f.unclaimedPrizeValue)}</td>
                    <td className="right tnum" style={{ color: f.stateDutyPayable50Pct > 0 ? 'var(--err)' : 'inherit', fontWeight: 700 }}>{fmtMoney(f.stateDutyPayable50Pct)}</td>
                    <td><Badge text={f.filingStatus} css={f.filingStatus === 'ApprovedGov' ? 'success' : 'info'} /></td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <button type="button" className="btn gray xs" onClick={async () => { await api.deleteFiling(f.id); load() }}><Icon name="trash" size={12} /></button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={filings.page} pageSize={filings.pageSize} totalCount={filings.totalCount} totalPages={filings.totalPages} onPage={p => load(p, filings.pageSize)} onPageSize={ps => load(1, ps)} />
        </div>
      ) : (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Hồ sơ Trả thưởng &amp; Khấu trừ Thuế TNCN 10% (Phần vượt 10 triệu đ)</h2>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setClaimModal({ customerName: '', phone: '', idCardNo: '', taxCode: '', prizeName: 'Giải Nhất 30Tr', prizeValue: 30000000, campaignCode: 'TET2026' })}><Icon name="plus" size={14} /> Tạo Hồ sơ Trả thưởng</button>
            </div>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Khách trúng</th><th>CCCD / MST</th><th>Giải thưởng</th><th className="right">Giá trị giải</th><th className="right">Thuế TNCN 10% (&gt;10Tr)</th><th className="right">Thực nhận</th><th>Trạng thái</th><th className="right">Xử lý</th></tr></thead>
              <tbody>
                {(claims.items || []).map(c => (
                  <tr key={c.id} className="clickable" data-no-row-detail="true" onClick={() => c.campaignCode && nav(`/campaigns/${encodeURIComponent(c.campaignCode)}?tab=legal`)}>
                    <td><strong>{c.customerName}</strong><div className="muted mono">{c.phone} · {c.campaignCode}</div></td>
                    <td className="mono">{c.idCardNo || '—'}<div className="muted">MST: {c.taxCode || '—'}</div></td>
                    <td>{c.prizeName}</td>
                    <td className="right tnum">{fmtMoney(c.prizeValue)}</td>
                    <td className="right tnum" style={{ color: c.pitTaxAmount > 0 ? 'var(--err)' : 'inherit', fontWeight: 700 }}>{fmtMoney(c.pitTaxAmount)}</td>
                    <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(c.netPrizeValue)}</td>
                    <td><Badge text={c.deliveryStatus} css={c.deliveryStatus === 'Delivered' ? 'success' : 'warning'} /></td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      {c.deliveryStatus !== 'Delivered' && (
                        <button type="button" className="btn success xs" onClick={async () => { await api.withholdTax(c.id, { markDelivered: true, trackingCode: 'VTP-' + c.id }); setMsg({ ok: true, text: `Đã quyết toán thuế TNCN & giao giải cho ${c.customerName}` }); load() }}>
                          Khấu trừ 10% &amp; Giao giải
                        </button>
                      )}
                      {c.deliveredAt && <span className="muted">{fmtDate(c.deliveredAt)}</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={claims.page} pageSize={claims.pageSize} totalCount={claims.totalCount} totalPages={claims.totalPages} onPage={p => load(filings.page, filings.pageSize, p, claims.pageSize)} onPageSize={ps => load(filings.page, filings.pageSize, 1, ps)} />
        </div>
      )}

      {filingModal && (
        <Modal title="Đăng ký Hồ sơ Pháp lý Sở Công Thương (NĐ 81/2018)" onClose={() => setFilingModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setFilingModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={async () => {
            try { await api.upsertFiling({ ...filingModal, totalPrizeValue: Number(filingModal.totalPrizeValue), maxDiscountPctApplied: Number(filingModal.maxDiscountPctApplied), unclaimedPrizeValue: Number(filingModal.unclaimedPrizeValue) }); setFilingModal(null); setMsg({ ok: true, text: 'Đã lưu hồ sơ NĐ 81!' }); load() }
            catch (e) { setMsg({ ok: false, text: e.message }) }
          }}>Lưu Hồ sơ</button>
        </>}>
          <div className="form-grid">
            <Field label="Số văn bản / Thông báo *"><input value={filingModal.filingNo} onChange={e => setFilingModal({ ...filingModal, filingNo: e.target.value })} placeholder="VD: 81/SCT-2026-099" /></Field>
            <Field label="Cơ quan tiếp nhận"><input value={filingModal.authorityName} onChange={e => setFilingModal({ ...filingModal, authorityName: e.target.value })} /></Field>
            <Field label="Tổng giá trị giải (đ)"><input type="number" value={filingModal.totalPrizeValue} onChange={e => setFilingModal({ ...filingModal, totalPrizeValue: e.target.value })} /></Field>
            <Field label="Mức giảm giá tối đa (%)"><input type="number" max="100" value={filingModal.maxDiscountPctApplied} onChange={e => setFilingModal({ ...filingModal, maxDiscountPctApplied: e.target.value })} /></Field>
            <Field label="Giải tồn không người nhận (đ)"><input type="number" value={filingModal.unclaimedPrizeValue} onChange={e => setFilingModal({ ...filingModal, unclaimedPrizeValue: e.target.value })} /></Field>
            <Field label="Chiến dịch"><input value={filingModal.campaignCode} onChange={e => setFilingModal({ ...filingModal, campaignCode: e.target.value })} /></Field>
          </div>
          <label className="row" style={{ marginTop: 10 }}>
            <input type="checkbox" checked={filingModal.isConcentratedProgram} onChange={e => setFilingModal({ ...filingModal, isConcentratedProgram: e.target.checked })} />
            <span>Chương trình Khuyến mãi Tập trung (Cho phép vượt trần 50% theo NĐ 128/2024)</span>
          </label>
        </Modal>
      )}

      {claimModal && (
        <Modal title="Tạo Hồ sơ Trả thưởng & Tính Thuế TNCN 10%" onClose={() => setClaimModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setClaimModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={async () => {
            try { await api.createClaim({ ...claimModal, prizeValue: Number(claimModal.prizeValue) }); setClaimModal(null); setMsg({ ok: true, text: 'Đã tạo hồ sơ & tự động khấu trừ 10% TNCN!' }); load() }
            catch (e) { setMsg({ ok: false, text: e.message }) }
          }}>Tạo &amp; Tính thuế</button>
        </>}>
          <div className="form-grid">
            <Field label="Khách hàng trúng giải *"><input value={claimModal.customerName} onChange={e => setClaimModal({ ...claimModal, customerName: e.target.value })} /></Field>
            <Field label="Số điện thoại"><input value={claimModal.phone} onChange={e => setClaimModal({ ...claimModal, phone: e.target.value })} /></Field>
            <Field label="CCCD"><input value={claimModal.idCardNo} onChange={e => setClaimModal({ ...claimModal, idCardNo: e.target.value })} /></Field>
            <Field label="Mã số thuế cá nhân"><input value={claimModal.taxCode} onChange={e => setClaimModal({ ...claimModal, taxCode: e.target.value })} /></Field>
            <Field label="Tên giải thưởng"><input value={claimModal.prizeName} onChange={e => setClaimModal({ ...claimModal, prizeName: e.target.value })} /></Field>
            <Field label="Giá trị giải (đ) *"><input type="number" value={claimModal.prizeValue} onChange={e => setClaimModal({ ...claimModal, prizeValue: e.target.value })} /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}
