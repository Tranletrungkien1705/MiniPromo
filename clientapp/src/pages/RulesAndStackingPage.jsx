import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Icon, Badge, Flash, Field, Pager, Modal } from '../components/Ui'
import { VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui'

export default function RulesAndStackingPage() {
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const initTab = searchParams.get('tab')
  const [tab, setTab] = useState(['rules', 'matrix'].includes(initTab) ? initTab : 'rules')
  const [rules, setRules] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [matrix, setMatrix] = useState([])
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [msg, setMsg] = useState(null)
  const [ruleModal, setRuleModal] = useState(null)
  const [mtxModal, setMtxModal] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    try {
      const [r, m] = await Promise.all([api.rules({ q, page: p, pageSize: ps }), api.stackingMatrix()])
      setRules(r.data)
      setMatrix(m.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  useVinaPageExport(
    tab === 'rules'
      ? {
          title: 'Quy tắc Khuyến mãi (Rule Engine)',
          onExportExcel: () => api.exportRulesXlsx(),
          onExportPdf: () => api.exportRulesPdf()
        }
      : {
          title: 'Ma trận Tương thích & Xếp chồng (Stacking Matrix)',
          onExportExcel: () => api.exportTableXlsx({
            title: 'Ma trận Tương thích & Xếp chồng Khuyến mãi',
            sheetName: 'StackingMatrix',
            fileName: 'minipromo-stacking-matrix.xlsx',
            columns: [
              { header: 'Mã Ma trận', key: 'matrixCode', width: 18 },
              { header: 'Nhóm A', key: 'primaryGroup', width: 18 },
              { header: 'Nhóm B', key: 'secondaryGroup', width: 18 },
              { header: 'Tương thích', key: 'compatibility', width: 20 },
              { header: 'Giải thích quy tắc', key: 'reason', width: 42 }
            ],
            rows: matrix
          }),
          onExportPdf: () => api.exportTablePdf({
            title: 'MA TRẬN TƯƠNG THÍCH & XẾP CHỒNG KHUYẾN MÃI',
            subtitle: `Tổng ${matrix.length} quy tắc cặp nhóm`,
            fileName: 'minipromo-stacking-matrix.pdf',
            columns: [
              { header: 'Mã Ma trận', key: 'matrixCode', width: 16 },
              { header: 'Nhóm A', key: 'primaryGroup', width: 16 },
              { header: 'Nhóm B', key: 'secondaryGroup', width: 16 },
              { header: 'Tương thích', key: 'compatibility', width: 18 },
              { header: 'Giải thích', key: 'reason', width: 34 }
            ],
            rows: matrix
          })
        },
    [tab, matrix]
  )

  return (
    <div data-no-row-detail="true">
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'rules' ? 'active' : ''}`} onClick={() => { setTab('rules'); setSearchParams({ tab: 'rules' }, { replace: true }) }}>
          Quy tắc Khuyến mãi ({rules.totalCount})
        </button>
        <button type="button" className={`tab-btn ${tab === 'matrix' ? 'active' : ''}`} onClick={() => { setTab('matrix'); setSearchParams({ tab: 'matrix' }, { replace: true }) }}>
          Ma trận Xung đột / Xếp chồng ({matrix.length})
        </button>
      </div>

      {tab === 'rules' ? (
        <div className="card">
          <div className="card-header">
            <h1 className="card-title">Danh mục Promotion Rules (Cart, Qty, Tier, Flash Sale)</h1>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setRuleModal({ ruleCode: '', ruleName: '', triggerType: 'CartTotal', minOrderAmount: 500000, minQty: 1, discountType: 1, discountPercent: 10, discountValue: 0, maxDiscountAmount: 200000, stackingGroup: 'CART_RULE', stackingPolicy: 'Stackable', priority: 90, isActive: true })}><Icon name="plus" size={14} /> Thêm Quy tắc</button>
            </div>
          </div>

          <VinaSavedViewsBar
            appCode="minipromo"
            screenKey="rules"
            apiBaseUrl="/api/v1/saved-views"
            currentFilters={{ q }}
            defaultViews={[
              { id: 'vip-rules', name: 'Ưu đãi VIP', isPinned: true, filters: { q: 'VIP' } },
              { id: 'b2b-rules', name: 'Chiết khấu B2B', isPinned: false, filters: { q: 'B2B' } }
            ]}
            onApplyView={(f) => {
              setQ(f.q || '')
              setPage(1)
            }}
            onResetFilters={() => {
              setQ('')
              setPage(1)
            }}
          />

          <div className="filter-bar">
            <div className="f-item" style={{ maxWidth: 280 }}>
              <label>Tìm mã hoặc tên quy tắc</label>
              <input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} placeholder="VD: PR-VIP-10..." />
            </div>
            <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Tìm</button>
          </div>

          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Mã Rule</th><th>Tên quy tắc</th><th>Trigger</th><th className="right">Ngưỡng tối thiểu</th><th className="right">Ưu đãi</th><th>Nhóm</th><th>Policy</th><th className="right">Ưu tiên</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {(rules.items || []).map(r => (
                  <tr
                    key={r.id}
                    className="clickable"
                    data-no-row-detail="true"
                    onClick={() => nav(`/stacking-rules/${r.id}`)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>{r.ruleCode}</td>
                    <td><strong>{r.ruleName}</strong></td>
                    <td><Badge text={r.triggerType} css="info" /></td>
                    <td className="right tnum">{fmtMoney(r.minOrderAmount)} · SL≥{r.minQty}</td>
                    <td className="right tnum">{r.discountType === 1 ? `${r.discountPercent}%` : fmtMoney(r.discountValue)}</td>
                    <td className="mono">{r.stackingGroup}</td>
                    <td><Badge text={r.stackingPolicy} css={r.stackingPolicy === 'Stackable' ? 'success' : 'warning'} /></td>
                    <td className="right tnum">{r.priority}</td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/stacking-rules/${r.id}`)}>Chi tiết ›</button>
                        <button type="button" className="btn ghost xs" onClick={() => setRuleModal({ ...r })}><Icon name="edit" size={12} /></button>
                        <button type="button" className="btn gray xs" onClick={async () => { if (!confirm(`Xóa ${r.ruleCode}?`)) return; await api.deleteRule(r.id); setMsg({ ok: true, text: `Đã xóa ${r.ruleCode}` }); load() }}><Icon name="trash" size={12} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={rules.page} pageSize={pageSize} totalCount={rules.totalCount} totalPages={rules.totalPages} onPage={setPage} onPageSize={ps => { setPageSize(ps); setPage(1) }} />
        </div>
      ) : (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Ma trận Tương thích &amp; Xếp chồng (Stacking Matrix)</h2>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => setMtxModal({ matrixCode: '', primaryGroup: 'VOUCHER', secondaryGroup: 'CART_RULE', compatibility: 'Allowed', reason: '', isActive: true })}><Icon name="plus" size={14} /> Thêm Cặp Xếp chồng</button>
            </div>
          </div>

          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Mã Ma trận</th><th>Nhóm A</th><th>Nhóm B</th><th>Tương thích</th><th>Giải thích quy tắc</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {matrix.map(m => (
                  <tr
                    key={m.id}
                    className="clickable"
                    data-no-row-detail="true"
                    onClick={() => nav(`/stacking-rules/matrix-${m.id}`)}
                  >
                    <td className="mono" style={{ fontWeight: 700 }}>{m.matrixCode}</td>
                    <td><Badge text={m.primaryGroup} css="primary" /></td>
                    <td><Badge text={m.secondaryGroup} css="info" /></td>
                    <td><Badge text={m.compatibility} css={m.compatibility === 'Allowed' ? 'success' : m.compatibility === 'Blocked' ? 'danger' : 'warning'} /></td>
                    <td>{m.reason}</td>
                    <td className="right" onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/stacking-rules/matrix-${m.id}`)}>Chi tiết ›</button>
                        <button type="button" className="btn gray xs" onClick={async () => { await api.deleteStackingMatrix(m.id); load() }}><Icon name="trash" size={12} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {ruleModal && (
        <Modal title="Cấu hình Promotion Rule" onClose={() => setRuleModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setRuleModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={async () => {
            try { await api.upsertRule({ ...ruleModal, minOrderAmount: Number(ruleModal.minOrderAmount), minQty: Number(ruleModal.minQty), discountType: Number(ruleModal.discountType), discountPercent: Number(ruleModal.discountPercent), discountValue: Number(ruleModal.discountValue), maxDiscountAmount: Number(ruleModal.maxDiscountAmount), priority: Number(ruleModal.priority) }); setRuleModal(null); setMsg({ ok: true, text: 'Đã lưu Quy tắc!' }); load() }
            catch (e) { setMsg({ ok: false, text: e.message }) }
          }}>Lưu Quy tắc</button>
        </>}>
          <div className="form-grid">
            <Field label="Mã Rule *"><input value={ruleModal.ruleCode} onChange={e => setRuleModal({ ...ruleModal, ruleCode: e.target.value })} /></Field>
            <Field label="Tên quy tắc *"><input value={ruleModal.ruleName} onChange={e => setRuleModal({ ...ruleModal, ruleName: e.target.value })} /></Field>
            <Field label="Loại điều kiện">
              <select value={ruleModal.triggerType} onChange={e => setRuleModal({ ...ruleModal, triggerType: e.target.value })}>
                <option value="CartTotal">CartTotal</option><option value="ProductQty">ProductQty</option><option value="Channel">Channel</option>
              </select>
            </Field>
            <Field label="Đơn tối thiểu (đ)"><input type="number" value={ruleModal.minOrderAmount} onChange={e => setRuleModal({ ...ruleModal, minOrderAmount: e.target.value })} /></Field>
            <Field label="SL tối thiểu"><input type="number" min="1" value={ruleModal.minQty} onChange={e => setRuleModal({ ...ruleModal, minQty: e.target.value })} /></Field>
            <Field label="Nhóm Stacking"><input value={ruleModal.stackingGroup} onChange={e => setRuleModal({ ...ruleModal, stackingGroup: e.target.value })} /></Field>
            <Field label="Chính sách">
              <select value={ruleModal.stackingPolicy} onChange={e => setRuleModal({ ...ruleModal, stackingPolicy: e.target.value })}>
                <option value="Stackable">Stackable</option><option value="Exclusive">Exclusive</option>
              </select>
            </Field>
            <Field label="Ưu đãi (%)"><input type="number" value={ruleModal.discountPercent} onChange={e => setRuleModal({ ...ruleModal, discountPercent: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {mtxModal && (
        <Modal title="Thêm quy tắc Ma trận Xếp chồng" onClose={() => setMtxModal(null)} footer={<>
          <button type="button" className="btn gray sm" onClick={() => setMtxModal(null)}>Hủy</button>
          <button type="button" className="btn sm" onClick={async () => {
            try { await api.upsertStackingMatrix(mtxModal); setMtxModal(null); setMsg({ ok: true, text: 'Đã lưu Ma trận!' }); load() }
            catch (e) { setMsg({ ok: false, text: e.message }) }
          }}>Lưu</button>
        </>}>
          <div className="form-grid">
            <Field label="Mã Ma trận *"><input value={mtxModal.matrixCode} onChange={e => setMtxModal({ ...mtxModal, matrixCode: e.target.value })} /></Field>
            <Field label="Nhóm A"><input value={mtxModal.primaryGroup} onChange={e => setMtxModal({ ...mtxModal, primaryGroup: e.target.value })} /></Field>
            <Field label="Nhóm B"><input value={mtxModal.secondaryGroup} onChange={e => setMtxModal({ ...mtxModal, secondaryGroup: e.target.value })} /></Field>
            <Field label="Quy tắc">
              <select value={mtxModal.compatibility} onChange={e => setMtxModal({ ...mtxModal, compatibility: e.target.value })}>
                <option value="Allowed">Allowed (Cho phép)</option>
                <option value="Blocked">Blocked (Chặn cộng dồn)</option>
                <option value="ExclusiveBestWins">ExclusiveBestWins (Lợi nhất cho KH)</option>
              </select>
            </Field>
          </div>
          <div style={{ marginTop: 10 }}><Field label="Giải thích"><input value={mtxModal.reason} onChange={e => setMtxModal({ ...mtxModal, reason: e.target.value })} /></Field></div>
        </Modal>
      )}
    </div>
  )
}
