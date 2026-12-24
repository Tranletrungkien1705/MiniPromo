import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, CHANNELS, fmtDateTime, fmtMoney } from '../api'
import { Badge, Field, Flash, Icon, Modal, Pager } from '../components/Ui'
import { VinaKpiStrip, VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui'

const BOOKING_STATUS_META = {
  Assigned: { label: 'Đã phân bổ Sales', css: 'info' },
  Redeemed: { label: 'Đã đổi ưu đãi', css: 'success' },
  NoShow: { label: 'No-Show / Quá hạn', css: 'danger' },
  Reengaged: { label: 'Đang Re-engage', css: 'warning' },
  Recovered: { label: 'Đã khôi phục', css: 'primary' },
  Disqualified: { label: 'Chưa đạt ĐK', css: 'secondary' }
}

const RECOVERY_STATUS_META = {
  Queued: { label: 'Chờ gửi', css: 'warning' },
  Sent: { label: 'Đã ghi nhận gửi tay', css: 'info' },
  Converted: { label: 'Đã chuyển đổi', css: 'success' },
  Cancelled: { label: 'Đã hủy', css: 'secondary' }
}

export function RoutingFormBuilder({ forms, campaigns, policies, onSaved, onEvaluate, onError }) {
  const [modalOpen, setModalOpen] = useState(false)
  const [evalTarget, setEvalTarget] = useState(null)
  const [evalResult, setEvalResult] = useState(null)
  const [busy, setBusy] = useState(false)

  const [formDraft, setFormDraft] = useState({
    id: null,
    formCode: '',
    formName: '',
    campaignId: '',
    channel: 'Omnichannel',
    description: '',
    defaultPolicyId: '',
    minOrderValue: 1000000,
    minQty: 1,
    qualifiedTier: 'VIP',
    autoIssueVoucherValue: 200000,
    isActive: true
  })

  const [evalInput, setEvalInput] = useState({
    customerName: 'Nguyễn Minh Tâm',
    customerPhone: '0909123456',
    estimatedOrderValue: 2500000,
    quantity: 2,
    customerTier: 'VIP',
    channel: 'Omnichannel'
  })

  const openCreate = () => {
    setFormDraft({
      id: null,
      formCode: '',
      formName: '',
      campaignId: campaigns[0]?.id || '',
      channel: 'Omnichannel',
      description: '',
      defaultPolicyId: policies[0]?.id || '',
      minOrderValue: 1000000,
      minQty: 1,
      qualifiedTier: 'VIP',
      autoIssueVoucherValue: 200000,
      isActive: true
    })
    setModalOpen(true)
  }

  const openEdit = (rf) => {
    let minOrderValue = 500000
    let minQty = 1
    let qualifiedTier = 'VIP'
    let autoIssueVoucherValue = 100000
    try {
      const parsed = JSON.parse(rf.rulesJson || '[]')
      if (Array.isArray(parsed) && parsed[0]) {
        minOrderValue = Number(parsed[0].minOrderValue ?? 500000)
        minQty = Number(parsed[0].minQty ?? 1)
        qualifiedTier = parsed[0].qualifiedTier || 'VIP'
        autoIssueVoucherValue = Number(parsed[0].autoIssueVoucherValue ?? 100000)
      }
    } catch (err) {
      console.warn('[MiniPromo] Không đọc được RulesJson của form:', err?.message || err)
    }
    setFormDraft({
      id: rf.id,
      formCode: rf.formCode,
      formName: rf.formName,
      campaignId: rf.campaignId,
      channel: rf.channel || 'Omnichannel',
      description: rf.description || '',
      defaultPolicyId: rf.defaultPolicyId || '',
      minOrderValue,
      minQty,
      qualifiedTier,
      autoIssueVoucherValue,
      isActive: rf.isActive
    })
    setModalOpen(true)
  }

  const saveForm = async () => {
    if (!formDraft.formName.trim()) {
      onError?.('Vui lòng nhập tên Form định tuyến.')
      return
    }
    setBusy(true)
    try {
      const rules = [
        {
          name: `Đơn >= ${Number(formDraft.minOrderValue || 0).toLocaleString('vi-VN')}đ`,
          minOrderValue: Number(formDraft.minOrderValue || 0),
          minQty: Number(formDraft.minQty || 1),
          policyId: formDraft.defaultPolicyId ? Number(formDraft.defaultPolicyId) : null,
          qualifiedTier: formDraft.qualifiedTier || 'VIP',
          autoIssueVoucherValue: Number(formDraft.autoIssueVoucherValue || 0)
        }
      ]
      const fields = [
        { key: 'estimatedOrderValue', label: 'Giá trị đơn dự kiến (đ)', type: 'number', required: true },
        { key: 'quantity', label: 'Số lượng sản phẩm', type: 'number', required: true },
        { key: 'customerTier', label: 'Phân khúc khách hàng', type: 'select', options: ['VIP', 'Standard', 'B2B'] },
        { key: 'channel', label: 'Kênh tiếp nhận', type: 'select', options: CHANNELS }
      ]
      const res = await api.upsertRoutingForm({
        id: formDraft.id,
        formCode: formDraft.formCode,
        formName: formDraft.formName,
        campaignId: Number(formDraft.campaignId || campaigns[0]?.id || 1),
        channel: formDraft.channel,
        description: formDraft.description,
        defaultPolicyId: formDraft.defaultPolicyId ? Number(formDraft.defaultPolicyId) : null,
        fieldsJson: JSON.stringify(fields),
        rulesJson: JSON.stringify(rules),
        isActive: formDraft.isActive
      })
      setModalOpen(false)
      onSaved?.(res.data?.msg || 'Đã lưu Form định tuyến.')
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  const runEvaluate = async () => {
    if (!evalTarget) return
    setBusy(true)
    try {
      const res = await api.evaluateRoutingForm(evalTarget.id, {
        ...evalInput,
        estimatedOrderValue: Number(evalInput.estimatedOrderValue || 0),
        quantity: Number(evalInput.quantity || 1)
      })
      setEvalResult(res.data)
      onEvaluate?.(res.data?.msg || 'Đã đánh giá và phân bổ khách hàng.')
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Form Sàng lọc & Định tuyến Khách hàng Khuyến mãi (Pre-Qualification)</h2>
          <div className="muted">Kiểm tra ngưỡng đơn hàng / phân khúc trước khi cấp Voucher và phân bổ tự động sang Sales Pool.</div>
        </div>
        <button type="button" className="btn sm" onClick={openCreate}>
          <Icon name="plus" size={14} /> Tạo Routing Form
        </button>
      </div>

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Mã Form</th>
              <th>Tên Form Định tuyến</th>
              <th>Chiến dịch</th>
              <th>Kênh</th>
              <th className="right">Lượt gửi / Đạt ĐK</th>
              <th>Trạng thái</th>
              <th className="right">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {forms.map(rf => (
              <tr key={rf.id}>
                <td className="mono" style={{ fontWeight: 700 }}>{rf.formCode}</td>
                <td>
                  <div style={{ fontWeight: 600 }}>{rf.formName}</div>
                  {rf.description && <div className="muted" style={{ fontSize: 11.5 }}>{rf.description}</div>}
                </td>
                <td><span className="pill mono">{rf.campaignCode}</span></td>
                <td><span className="pill">{rf.channel}</span></td>
                <td className="right tnum">
                  <strong>{rf.qualifiedCount}</strong> / {rf.submissionCount}
                </td>
                <td><Badge text={rf.isActive ? 'Đang bật' : 'Tạm ngưng'} css={rf.isActive ? 'success' : 'secondary'} /></td>
                <td className="right">
                  <div className="row" style={{ justifyContent: 'flex-end', gap: 6 }}>
                    <button
                      type="button"
                      className="btn sm"
                      onClick={() => {
                        setEvalTarget(rf)
                        setEvalResult(null)
                        setEvalInput(cur => ({ ...cur, channel: rf.channel || 'Omnichannel' }))
                      }}
                    >
                      Chấm điểm & Phân bổ
                    </button>
                    <button type="button" className="btn ghost xs" onClick={() => openEdit(rf)} title="Chỉnh sửa Form">
                      <Icon name="edit" size={12} />
                    </button>
                  </div>
                </td>
              </tr>
            ))}
            {forms.length === 0 && (
              <tr><td colSpan={7} className="muted center" style={{ padding: 20 }}>Chưa có Routing Form nào.</td></tr>
            )}
          </tbody>
        </table>
      </div>

      {modalOpen && (
        <Modal
          title={formDraft.id ? `Chỉnh sửa ${formDraft.formCode}` : 'Tạo Form Định tuyến Khuyến mãi'}
          onClose={() => setModalOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setModalOpen(false)}>Hủy</button>
              <button type="button" className="btn sm" disabled={busy} onClick={saveForm}>
                {busy ? 'Đang lưu...' : 'Lưu Form'}
              </button>
            </>
          }
        >
          <div className="form-grid">
            <Field label="Mã Form"><input placeholder="Tự sinh nếu trống" value={formDraft.formCode} disabled={!!formDraft.id} onChange={e => setFormDraft({ ...formDraft, formCode: e.target.value })} /></Field>
            <Field label="Tên Form *"><input placeholder="VD: Form Sàng lọc VIP Q2" value={formDraft.formName} onChange={e => setFormDraft({ ...formDraft, formName: e.target.value })} /></Field>
            <Field label="Chiến dịch liên kết">
              <select value={formDraft.campaignId} onChange={e => setFormDraft({ ...formDraft, campaignId: e.target.value })}>
                {campaigns.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </Field>
            <Field label="Kênh triển khai">
              <select value={formDraft.channel} onChange={e => setFormDraft({ ...formDraft, channel: e.target.value })}>
                {CHANNELS.map(ch => <option key={ch} value={ch}>{ch}</option>)}
              </select>
            </Field>
            <Field label="Pool Sales Round-Robin">
              <select value={formDraft.defaultPolicyId} onChange={e => setFormDraft({ ...formDraft, defaultPolicyId: e.target.value })}>
                <option value="">— Chọn mặc định —</option>
                {policies.map(p => <option key={p.id} value={p.id}>{p.policyCode} — {p.policyName}</option>)}
              </select>
            </Field>
            <Field label="Hạng mục tiêu sau đạt ĐK">
              <select value={formDraft.qualifiedTier} onChange={e => setFormDraft({ ...formDraft, qualifiedTier: e.target.value })}>
                <option value="VIP">VIP</option>
                <option value="B2B">B2B</option>
                <option value="Standard">Standard</option>
              </select>
            </Field>
            <Field label="Ngưỡng đơn tối thiểu (đ)"><input type="number" min="0" value={formDraft.minOrderValue} onChange={e => setFormDraft({ ...formDraft, minOrderValue: e.target.value })} /></Field>
            <Field label="Số lượng tối thiểu"><input type="number" min="1" value={formDraft.minQty} onChange={e => setFormDraft({ ...formDraft, minQty: e.target.value })} /></Field>
            <Field label="Tự cấp Voucher (đ, 0 = không)"><input type="number" min="0" value={formDraft.autoIssueVoucherValue} onChange={e => setFormDraft({ ...formDraft, autoIssueVoucherValue: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}>
            <Field label="Mô tả điều kiện"><textarea rows={2} value={formDraft.description} onChange={e => setFormDraft({ ...formDraft, description: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {evalTarget && (
        <Modal
          title={`Đánh giá & Phân bổ: ${evalTarget.formCode}`}
          onClose={() => setEvalTarget(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setEvalTarget(null)}>Đóng</button>
              <button type="button" className="btn sm" disabled={busy} onClick={runEvaluate}>
                {busy ? 'Đang chấm điểm...' : 'Chạy Đánh giá & Gán Sales'}
              </button>
            </>
          }
        >
          <div className="form-grid">
            <Field label="Họ tên khách hàng"><input value={evalInput.customerName} onChange={e => setEvalInput({ ...evalInput, customerName: e.target.value })} /></Field>
            <Field label="Số điện thoại"><input value={evalInput.customerPhone} onChange={e => setEvalInput({ ...evalInput, customerPhone: e.target.value })} /></Field>
            <Field label="Giá trị đơn dự kiến (đ)"><input type="number" min="0" value={evalInput.estimatedOrderValue} onChange={e => setEvalInput({ ...evalInput, estimatedOrderValue: e.target.value })} /></Field>
            <Field label="Số lượng SP"><input type="number" min="1" value={evalInput.quantity} onChange={e => setEvalInput({ ...evalInput, quantity: e.target.value })} /></Field>
            <Field label="Phân khúc KH">
              <select value={evalInput.customerTier} onChange={e => setEvalInput({ ...evalInput, customerTier: e.target.value })}>
                <option value="VIP">VIP</option>
                <option value="Standard">Standard</option>
                <option value="B2B">B2B</option>
              </select>
            </Field>
            <Field label="Kênh tiếp nhận">
              <select value={evalInput.channel} onChange={e => setEvalInput({ ...evalInput, channel: e.target.value })}>
                {CHANNELS.map(ch => <option key={ch} value={ch}>{ch}</option>)}
              </select>
            </Field>
          </div>
          {evalResult && (
            <div className={`flash ${evalResult.result?.qualified ? 'ok' : 'err'}`} style={{ marginTop: 12, marginBottom: 0, flexDirection: 'column', alignItems: 'flex-start' }}>
              <div><strong>{evalResult.msg}</strong></div>
              <div style={{ fontSize: 12 }}>
                Điểm sàng lọc: <b>{evalResult.result?.qualificationScore}/100</b>
                {evalResult.result?.issuedVoucherCode && <> · Mã Voucher cấp: <span className="mono">{evalResult.result.issuedVoucherCode}</span></>}
                {evalResult.result?.booking?.bookingCode && <> · Mã Booking: <span className="mono">{evalResult.result.booking.bookingCode}</span></>}
              </div>
            </div>
          )}
        </Modal>
      )}
    </div>
  )
}

export function RoundRobinConfig({ policies, campaigns, onChanged, onError }) {
  const [modalOpen, setModalOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [lastPick, setLastPick] = useState(null)
  const [draft, setDraft] = useState({
    id: null,
    policyCode: '',
    policyName: '',
    campaignId: '',
    channel: 'Omnichannel',
    strategy: 'WeightedRoundRobin',
    members: [
      { agentCode: 'SALE-01', agentName: 'Nguyễn Minh Quân', teamName: 'Sales Promo', weight: 3, maxDailyCapacity: 40, isAvailable: true },
      { agentCode: 'SALE-02', agentName: 'Trần Thu Hà', teamName: 'Sales Promo', weight: 2, maxDailyCapacity: 40, isAvailable: true }
    ]
  })

  const openCreate = () => {
    setDraft({
      id: null,
      policyCode: '',
      policyName: '',
      campaignId: campaigns[0]?.id || '',
      channel: 'Omnichannel',
      strategy: 'WeightedRoundRobin',
      members: [
        { agentCode: 'SALE-01', agentName: 'Nguyễn Minh Quân', teamName: 'Sales Promo', weight: 3, maxDailyCapacity: 40, isAvailable: true },
        { agentCode: 'SALE-02', agentName: 'Trần Thu Hà', teamName: 'Sales Promo', weight: 2, maxDailyCapacity: 40, isAvailable: true }
      ]
    })
    setModalOpen(true)
  }

  const openEdit = (p) => {
    setDraft({
      id: p.id,
      policyCode: p.policyCode,
      policyName: p.policyName,
      campaignId: p.campaignId || '',
      channel: p.channel || 'Omnichannel',
      strategy: p.strategy || 'WeightedRoundRobin',
      members: (p.members || []).map(m => ({
        agentCode: m.agentCode,
        agentName: m.agentName,
        agentEmail: m.agentEmail || '',
        teamName: m.teamName || 'Sales Promo',
        weight: m.weight,
        maxDailyCapacity: m.maxDailyCapacity,
        isAvailable: m.isAvailable
      }))
    })
    setModalOpen(true)
  }

  const savePolicy = async () => {
    if (!draft.policyName.trim()) {
      onError?.('Vui lòng nhập tên chính sách Round-Robin.')
      return
    }
    setBusy(true)
    try {
      const r = await api.upsertAssignmentPolicy({
        ...draft,
        campaignId: draft.campaignId ? Number(draft.campaignId) : null,
        members: draft.members.map(m => ({
          ...m,
          weight: Number(m.weight || 1),
          maxDailyCapacity: Number(m.maxDailyCapacity || 40)
        }))
      })
      setModalOpen(false)
      onChanged?.(r.data?.msg || 'Đã lưu chính sách Weighted Round-Robin.')
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  const pickNext = async (p) => {
    setBusy(true)
    try {
      const r = await api.pickNextRoundRobin({ policyId: p.id, policyCode: p.policyCode })
      setLastPick(r.data?.assignment)
      onChanged?.(r.data?.msg || 'Đã xoay vòng chọn Sales tiếp theo.')
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Cấu hình Weighted Round-Robin Pool Sales Khuyến mãi</h2>
          <div className="muted">Phân bổ khách hàng từ Form / Voucher theo trọng số (Smooth Weighted Round-Robin) và công suất ngày.</div>
        </div>
        <button type="button" className="btn sm" onClick={openCreate}>
          <Icon name="plus" size={14} /> Thêm Policy Round-Robin
        </button>
      </div>

      {lastPick && (
        <div className="flash ok">
          <span>
            Lượt vừa chọn từ <strong className="mono">{lastPick.policyCode}</strong> (Con trỏ #{lastPick.roundRobinCursor}):{' '}
            <strong>{lastPick.selectedAgent?.agentName}</strong> (<span className="mono">{lastPick.selectedAgent?.agentCode}</span> · Trọng số {lastPick.selectedAgent?.weight} · Hôm nay {lastPick.selectedAgent?.assignedToday})
          </span>
          <button type="button" className="btn xs gray" onClick={() => setLastPick(null)}>Đóng</button>
        </div>
      )}

      <div style={{ display: 'grid', gap: 14 }}>
        {policies.map(p => (
          <div key={p.id} className="card" style={{ marginBottom: 0, background: 'var(--surface-subtle)' }}>
            <div className="card-header" style={{ marginBottom: 10 }}>
              <div>
                <div className="row" style={{ gap: 8 }}>
                  <span className="pill mono">{p.policyCode}</span>
                  <strong>{p.policyName}</strong>
                  <Badge text={p.strategy} css="primary" />
                  <Badge text={`Cursor #${p.roundRobinCursor}`} css="info" />
                </div>
                <div className="muted" style={{ fontSize: 12, marginTop: 4 }}>
                  Kênh: {p.channel} · {(p.members || []).length} nhân sự phụ trách
                </div>
              </div>
              <div className="row" style={{ gap: 6 }}>
                <button type="button" className="btn sm" disabled={busy} onClick={() => pickNext(p)}>
                  Xoay vòng chọn Sales tiếp theo
                </button>
                <button type="button" className="btn ghost sm" onClick={() => openEdit(p)}>
                  <Icon name="edit" size={13} /> Cấu hình Pool
                </button>
              </div>
            </div>

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã Sales</th>
                    <th>Họ tên</th>
                    <th>Nhóm</th>
                    <th className="right">Trọng số (Weight)</th>
                    <th className="right">CurrentWeight</th>
                    <th className="right">Hôm nay / Giới hạn</th>
                    <th className="right">Tổng đã nhận</th>
                    <th>Sẵn sàng</th>
                  </tr>
                </thead>
                <tbody>
                  {(p.members || []).map(m => (
                    <tr key={m.id || m.agentCode}>
                      <td className="mono" style={{ fontWeight: 700 }}>{m.agentCode}</td>
                      <td><strong>{m.agentName}</strong></td>
                      <td><span className="pill">{m.teamName}</span></td>
                      <td className="right tnum"><strong>{m.weight}</strong></td>
                      <td className="right tnum mono">{m.currentWeight}</td>
                      <td className="right tnum">{m.assignedToday} / {m.maxDailyCapacity}</td>
                      <td className="right tnum">{m.totalAssigned}</td>
                      <td><Badge text={m.isAvailable ? 'Online' : 'Tạm nghỉ'} css={m.isAvailable ? 'success' : 'secondary'} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        ))}
        {policies.length === 0 && <div className="muted center" style={{ padding: 20 }}>Chưa có chính sách Round-Robin.</div>}
      </div>

      {modalOpen && (
        <Modal
          title={draft.id ? `Cấu hình ${draft.policyCode}` : 'Tạo Chính sách Weighted Round-Robin'}
          wide
          onClose={() => setModalOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setModalOpen(false)}>Hủy</button>
              <button type="button" className="btn sm" disabled={busy} onClick={savePolicy}>
                {busy ? 'Đang lưu...' : 'Lưu chính sách'}
              </button>
            </>
          }
        >
          <div className="form-grid">
            <Field label="Mã Policy"><input placeholder="Tự sinh nếu trống" disabled={!!draft.id} value={draft.policyCode} onChange={e => setDraft({ ...draft, policyCode: e.target.value })} /></Field>
            <Field label="Tên Chính sách *"><input value={draft.policyName} onChange={e => setDraft({ ...draft, policyName: e.target.value })} /></Field>
            <Field label="Kênh">
              <select value={draft.channel} onChange={e => setDraft({ ...draft, channel: e.target.value })}>
                {CHANNELS.map(ch => <option key={ch} value={ch}>{ch}</option>)}
              </select>
            </Field>
            <Field label="Thuật toán">
              <select value={draft.strategy} onChange={e => setDraft({ ...draft, strategy: e.target.value })}>
                <option value="WeightedRoundRobin">WeightedRoundRobin (Xoay vòng theo trọng số)</option>
                <option value="LeastLoaded">LeastLoaded (Ít việc nhất trong ngày)</option>
              </select>
            </Field>
          </div>

          <div className="row" style={{ justifyContent: 'space-between', marginTop: 14, marginBottom: 8 }}>
            <strong>Danh sách Sales trong Pool ({draft.members.length})</strong>
            <button
              type="button"
              className="btn ghost xs"
              onClick={() => setDraft({
                ...draft,
                members: [...draft.members, { agentCode: `SALE-0${draft.members.length + 1}`, agentName: '', teamName: 'Sales Promo', weight: 1, maxDailyCapacity: 40, isAvailable: true }]
              })}
            >
              + Thêm Sales
            </button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Họ tên *</th><th>Nhóm</th><th>Trọng số</th><th>Max/ngày</th><th>Sẵn sàng</th><th></th></tr></thead>
              <tbody>
                {draft.members.map((m, idx) => (
                  <tr key={idx}>
                    <td><input value={m.agentCode} onChange={e => { const next = [...draft.members]; next[idx] = { ...m, agentCode: e.target.value }; setDraft({ ...draft, members: next }) }} /></td>
                    <td><input value={m.agentName} placeholder="Tên nhân sự..." onChange={e => { const next = [...draft.members]; next[idx] = { ...m, agentName: e.target.value }; setDraft({ ...draft, members: next }) }} /></td>
                    <td><input value={m.teamName} onChange={e => { const next = [...draft.members]; next[idx] = { ...m, teamName: e.target.value }; setDraft({ ...draft, members: next }) }} /></td>
                    <td style={{ width: 80 }}><input type="number" min="1" max="50" value={m.weight} onChange={e => { const next = [...draft.members]; next[idx] = { ...m, weight: e.target.value }; setDraft({ ...draft, members: next }) }} /></td>
                    <td style={{ width: 90 }}><input type="number" min="1" max="500" value={m.maxDailyCapacity} onChange={e => { const next = [...draft.members]; next[idx] = { ...m, maxDailyCapacity: e.target.value }; setDraft({ ...draft, members: next }) }} /></td>
                    <td><input type="checkbox" checked={m.isAvailable} onChange={e => { const next = [...draft.members]; next[idx] = { ...m, isAvailable: e.target.checked }; setDraft({ ...draft, members: next }) }} /></td>
                    <td><button type="button" className="btn gray xs" onClick={() => setDraft({ ...draft, members: draft.members.filter((_, i) => i !== idx) })}><Icon name="trash" size={12} /></button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function AssignmentQueuePage({ onChanged, onError }) {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [busyId, setBusyId] = useState(null)

  const load = useCallback(async (p = page, ps = pageSize) => {
    try {
      const r = await api.bookings({ q, status, page: p, pageSize: ps })
      setData(r.data)
    } catch (err) {
      onError?.(err.message)
    }
  }, [q, status, page, pageSize, onError])

  useEffect(() => { load(page, pageSize) }, [page, pageSize, status])

  const markNoShow = async (bk) => {
    setBusyId(bk.id)
    try {
      const r = await api.markBookingNoShow(bk.id, { reason: 'Quá hạn nhận tư vấn / chưa đổi voucher', autoQueueRecovery: true })
      onChanged?.(r.data?.msg || 'Đã đánh dấu No-Show.')
      await load(page, pageSize)
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusyId(null)
    }
  }

  const markRedeemed = async (bk) => {
    setBusyId(bk.id)
    try {
      const r = await api.markBookingRedeemed(bk.id)
      onChanged?.(r.data?.msg || 'Đã xác nhận đổi ưu đãi.')
      await load(page, pageSize)
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusyId(null)
    }
  }

  const rows = data.items || []

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Hàng đợi Phân bổ Sales & Theo dõi Đổi Voucher (Bookings)</h2>
          <div className="muted">Theo dõi khách hàng đã qua Form sàng lọc, Sales phụ trách và đánh dấu No-Show khi quá hạn.</div>
        </div>
      </div>

      <VinaSavedViewsBar
        appCode="minipromo"
        screenKey="bookings"
        apiBaseUrl="/api/v1/saved-views"
        currentFilters={{ q, status }}
        defaultViews={[
          { id: 'assigned-bk', name: 'Đang chờ xử lý', isPinned: true, filters: { status: 'Assigned' } },
          { id: 'noshow-bk', name: 'Cần cứu No-Show', isPinned: true, filters: { status: 'NoShow' } },
          { id: 'recovered-bk', name: 'Đã khôi phục', isPinned: false, filters: { status: 'Recovered' } }
        ]}
        onApplyView={(f) => {
          setQ(f.q || '')
          setStatus(f.status || '')
          setPage(1)
        }}
        onResetFilters={() => {
          setQ('')
          setStatus('')
          setPage(1)
        }}
      />

      <div className="filter-bar">
        <div className="f-item" style={{ maxWidth: 260 }}>
          <label>Tìm mã booking / KH / SĐT / Sales</label>
          <input placeholder="VD: BK-2026, Nguyễn..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
        </div>
        <div className="f-item" style={{ maxWidth: 190 }}>
          <label>Trạng thái</label>
          <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
            <option value="">— Tất cả —</option>
            <option value="Assigned">Đã phân bổ Sales</option>
            <option value="NoShow">No-Show / Quá hạn</option>
            <option value="Reengaged">Đang Re-engage</option>
            <option value="Redeemed">Đã đổi ưu đãi</option>
            <option value="Recovered">Đã khôi phục</option>
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}>
          <Icon name="search" size={14} /> Lọc
        </button>
      </div>

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Mã Booking</th>
              <th>Khách hàng</th>
              <th>Chiến dịch</th>
              <th>Sales phụ trách</th>
              <th className="right">Giá trị dự kiến</th>
              <th>Voucher</th>
              <th>Trạng thái</th>
              <th className="right">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(bk => {
              const meta = BOOKING_STATUS_META[bk.status] || { label: bk.status, css: 'secondary' }
              return (
                <tr key={bk.id}>
                  <td className="mono" style={{ fontWeight: 700 }}>{bk.bookingCode}</td>
                  <td>
                    <div><strong>{bk.customerName}</strong> <span className="pill">{bk.customerTier}</span></div>
                    <div className="muted tnum" style={{ fontSize: 11.5 }}>{bk.customerPhone} · Điểm: {bk.qualificationScore}</div>
                  </td>
                  <td><span className="pill mono">{bk.campaignCode}</span></td>
                  <td>{bk.assignedAgentName ? `${bk.assignedAgentName} (${bk.assignedAgentCode})` : <span className="muted">—</span>}</td>
                  <td className="right tnum">{fmtMoney(bk.estimatedOrderValue)}</td>
                  <td className="mono">{bk.voucherCode || '—'}</td>
                  <td><Badge text={meta.label} css={meta.css} /></td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                      {bk.status === 'Assigned' && (
                        <>
                          <button type="button" className="btn success xs" disabled={busyId === bk.id} onClick={() => markRedeemed(bk)}>Đã đổi</button>
                          <button type="button" className="btn warning xs" disabled={busyId === bk.id} onClick={() => markNoShow(bk)}>Đánh dấu No-Show</button>
                        </>
                      )}
                      {(bk.status === 'NoShow' || bk.status === 'Reengaged') && (
                        <button type="button" className="btn success xs" disabled={busyId === bk.id} onClick={() => markRedeemed(bk)}>Xác nhận đã đổi</button>
                      )}
                    </div>
                  </td>
                </tr>
              )
            })}
            {rows.length === 0 && (
              <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có lượt phân bổ nào.</td></tr>
            )}
          </tbody>
        </table>
      </div>
      <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages} onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
    </div>
  )
}

export function NoShowWorkflow({ campaigns, onChanged, onError }) {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [campaignId, setCampaignId] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [busy, setBusy] = useState(false)
  const [channel, setChannel] = useState('Zalo OA')
  const [recoveryDiscount, setRecoveryDiscount] = useState(100000)

  const load = useCallback(async (p = page, ps = pageSize) => {
    try {
      const r = await api.reengagements({ campaignId: campaignId || undefined, status: status || undefined, page: p, pageSize: ps })
      setData(r.data)
    } catch (err) {
      onError?.(err.message)
    }
  }, [campaignId, status, page, pageSize, onError])

  useEffect(() => { load(page, pageSize) }, [page, pageSize, campaignId, status])

  const triggerCampaignReengage = async () => {
    const targetCampId = Number(campaignId || campaigns[0]?.id || 0)
    if (!targetCampId) {
      onError?.('Vui lòng chọn chiến dịch cần quét No-Show / Voucher hết hạn.')
      return
    }
    setBusy(true)
    try {
      const r = await api.reengageCampaignNoShow(targetCampId, {
        channel,
        recoveryDiscountValue: Number(recoveryDiscount || 100000),
        extendDays: 7,
        autoCreateRecoveryVoucher: true
      })
      onChanged?.(r.data?.msg || 'Đã chạy chuỗi Re-engagement No-Show.')
      await load(1, pageSize)
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  const advance = async (item, action) => {
    setBusy(true)
    try {
      const r = await api.advanceReengagement(item.id, { action })
      onChanged?.(r.data?.msg || 'Đã cập nhật chuỗi Re-engagement.')
      await load(page, pageSize)
    } catch (err) {
      onError?.(err.message)
    } finally {
      setBusy(false)
    }
  }

  const rows = data.items || []

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Chuỗi Tự động Khôi phục No-Show & Voucher Hết hạn (Re-engagement)</h2>
          <div className="muted">Quét Voucher hết hạn / khách No-Show theo chiến dịch để cấp mã gia hạn 7 ngày và chạy sequence 3 bước.</div>
        </div>
      </div>

      <div className="filter-bar">
        <div className="f-item" style={{ maxWidth: 240 }}>
          <label>Chiến dịch quét</label>
          <select value={campaignId} onChange={e => { setCampaignId(e.target.value); setPage(1) }}>
            <option value="">— Chọn / Tất cả chiến dịch —</option>
            {campaigns.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
          </select>
        </div>
        <div className="f-item" style={{ maxWidth: 150 }}>
          <label>Kênh gửi bước 1</label>
          <select value={channel} onChange={e => setChannel(e.target.value)}>
            <option value="Zalo OA">Zalo OA</option>
            <option value="SMS Brandname">SMS Brandname</option>
            <option value="Email">Email</option>
          </select>
        </div>
        <div className="f-item" style={{ maxWidth: 160 }}>
          <label>Mệnh giá mã bù (đ)</label>
          <input type="number" min="10000" step="10000" value={recoveryDiscount} onChange={e => setRecoveryDiscount(e.target.value)} />
        </div>
        <div className="f-item" style={{ maxWidth: 160 }}>
          <label>Trạng thái hàng đợi</label>
          <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
            <option value="">— Tất cả —</option>
            <option value="Queued">Chờ gửi</option>
            <option value="Sent">Đã ghi nhận gửi tay</option>
            <option value="Converted">Đã chuyển đổi</option>
          </select>
        </div>
        <button type="button" className="btn sm" disabled={busy} onClick={triggerCampaignReengage}>
          {busy ? 'Đang quét...' : 'Quét & Kích hoạt Re-engage'}
        </button>
      </div>

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Khách hàng</th>
              <th>Chiến dịch</th>
              <th>Lý do kích hoạt</th>
              <th>Bước / Kênh</th>
              <th>Mã gốc → Mã khôi phục</th>
              <th>Nội dung chuỗi chăm sóc</th>
              <th>Trạng thái</th>
              <th className="right">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(item => {
              const meta = RECOVERY_STATUS_META[item.status] || { label: item.status, css: 'secondary' }
              return (
                <tr key={item.id}>
                  <td>
                    <div><strong>{item.customerName}</strong></div>
                    <div className="muted tnum" style={{ fontSize: 11.5 }}>{item.customerPhone}</div>
                  </td>
                  <td><span className="pill mono">{item.campaignCode}</span></td>
                  <td><Badge text={item.triggerReason} css="warning" /></td>
                  <td>
                    <span className="pill">Bước {item.sequenceStep}/3</span>
                    <div className="muted" style={{ fontSize: 11.5 }}>{item.channel}</div>
                  </td>
                  <td className="mono">
                    {item.voucherCode || '—'} → <strong>{item.recoveryVoucherCode || '—'}</strong>
                  </td>
                  <td><div style={{ maxWidth: 320, fontSize: 12 }}>{item.messagePreview}</div></td>
                  <td>
                    <Badge text={meta.label} css={meta.css} />
                    {item.sentAt && <div className="muted" style={{ fontSize: 11 }}>{fmtDateTime(item.sentAt)}</div>}
                  </td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                      {item.status !== 'Converted' && item.status !== 'Cancelled' && (
                        <>
                          <button type="button" className="btn ghost xs" disabled={busy} onClick={() => advance(item, 'send')}>
                            {item.status === 'Queued' ? 'Ghi nhận đã gửi' : 'Bước tiếp ›'}
                          </button>
                          <button type="button" className="btn success xs" disabled={busy} onClick={() => advance(item, 'convert')}>
                            Đã chốt
                          </button>
                        </>
                      )}
                    </div>
                  </td>
                </tr>
              )
            })}
            {rows.length === 0 && (
              <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có dữ liệu chuỗi Re-engagement.</td></tr>
            )}
          </tbody>
        </table>
      </div>
      <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages} onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
    </div>
  )
}

export default function RoutingFormsPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const initTab = searchParams.get('tab')
  const [tab, setTab] = useState(['forms', 'round-robin', 'queue', 'noshow'].includes(initTab) ? initTab : 'forms')
  const [forms, setForms] = useState([])
  const [policies, setPolicies] = useState([])
  const [campaigns, setCampaigns] = useState([])
  const [bookingsSummary, setBookingsSummary] = useState({ total: 0, noShow: 0, reengagements: 0 })
  const [msg, setMsg] = useState(null)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
  }, [])

  const loadAll = useCallback(async () => {
    try {
      const [rfRes, polRes, campRes, bkRes, reRes] = await Promise.all([
        api.routingForms(),
        api.assignmentPolicies(),
        api.campaigns(),
        api.bookings({ page: 1, pageSize: 1 }),
        api.reengagements({ page: 1, pageSize: 1 })
      ])
      setForms(rfRes.data?.items || [])
      setPolicies(polRes.data?.items || [])
      setCampaigns(Array.isArray(campRes.data) ? campRes.data : (campRes.data?.items || []))
      const noShowRes = await api.bookings({ status: 'NoShow', page: 1, pageSize: 1 })
      setBookingsSummary({
        total: bkRes.data?.totalCount ?? 0,
        noShow: noShowRes.data?.totalCount ?? 0,
        reengagements: reRes.data?.totalCount ?? 0
      })
    } catch (err) {
      flash(false, err.message || 'Không tải được dữ liệu Routing & Round-Robin.')
    }
  }, [flash])

  useEffect(() => { loadAll() }, [loadAll])

  const kpis = useMemo(() => [
    { label: 'Form Định tuyến', value: forms.length, sub: `${forms.filter(x => x.isActive).length} form đang bật`, tone: 'brand' },
    { label: 'Pool Round-Robin', value: policies.length, sub: `${policies.reduce((a, p) => a + (p.members?.length || 0), 0)} Sales sẵn sàng`, tone: 'info' },
    { label: 'Booking đã phân bổ', value: bookingsSummary.total, sub: `${bookingsSummary.noShow} trường hợp No-Show`, tone: bookingsSummary.noShow > 0 ? 'warn' : 'ok' },
    { label: 'Chuỗi Re-engagement', value: bookingsSummary.reengagements, sub: 'Tự động khôi phục Voucher', tone: 'ok' }
  ], [forms, policies, bookingsSummary])

  useVinaPageExport({
    title: 'Định tuyến Khuyến mãi, Weighted Round-Robin & Khôi phục No-Show',
    onExportExcel: () => api.exportTableXlsx({
      title: 'Danh sách Form Định tuyến & Pool Round-Robin',
      sheetName: 'RoutingForms',
      fileName: 'MiniPromo-Routing-RoundRobin.xlsx',
      columns: [
        { header: 'Mã Form', key: 'formCode', width: 16 },
        { header: 'Tên Form', key: 'formName', width: 34 },
        { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
        { header: 'Kênh', key: 'channel', width: 16 },
        { header: 'Lượt gửi', key: 'submissionCount', width: 12 },
        { header: 'Đạt ĐK', key: 'qualifiedCount', width: 12 }
      ],
      rows: forms
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'BÁO CÁO ĐỊNH TUYẾN KHUYẾN MÃI & ROUND-ROBIN',
      subtitle: `${forms.length} Form · ${policies.length} Chính sách Round-Robin · ${bookingsSummary.reengagements} Re-engagement`,
      fileName: 'MiniPromo-Routing-RoundRobin.pdf',
      columns: [
        { header: 'Mã Form', key: 'formCode', width: 16 },
        { header: 'Tên Form', key: 'formName', width: 34 },
        { header: 'Chiến dịch', key: 'campaignCode', width: 16 },
        { header: 'Kênh', key: 'channel', width: 16 },
        { header: 'Đạt ĐK', key: 'qualifiedCount', width: 12 }
      ],
      rows: forms
    })
  }, [forms, policies.length, bookingsSummary.reengagements])

  const changeTab = (next) => {
    setTab(next)
    setSearchParams({ tab: next }, { replace: true })
  }

  return (
    <div data-no-row-detail="true">
      <Flash msg={msg} />
      <VinaKpiStrip items={kpis} />

      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'forms' ? 'active' : ''}`} onClick={() => changeTab('forms')}>
          Form Định tuyến ({forms.length})
        </button>
        <button type="button" className={`tab-btn ${tab === 'round-robin' ? 'active' : ''}`} onClick={() => changeTab('round-robin')}>
          Weighted Round-Robin ({policies.length})
        </button>
        <button type="button" className={`tab-btn ${tab === 'queue' ? 'active' : ''}`} onClick={() => changeTab('queue')}>
          Hàng đợi Phân bổ ({bookingsSummary.total})
        </button>
        <button type="button" className={`tab-btn ${tab === 'noshow' ? 'active' : ''}`} onClick={() => changeTab('noshow')}>
          Khôi phục No-Show ({bookingsSummary.reengagements})
        </button>
      </div>

      {tab === 'forms' && (
        <RoutingFormBuilder
          forms={forms}
          campaigns={campaigns}
          policies={policies}
          onSaved={(text) => { flash(true, text); loadAll() }}
          onEvaluate={(text) => { flash(true, text); loadAll() }}
          onError={(text) => flash(false, text)}
        />
      )}

      {tab === 'round-robin' && (
        <RoundRobinConfig
          policies={policies}
          campaigns={campaigns}
          onChanged={(text) => { flash(true, text); loadAll() }}
          onError={(text) => flash(false, text)}
        />
      )}

      {tab === 'queue' && (
        <AssignmentQueuePage
          onChanged={(text) => { flash(true, text); loadAll() }}
          onError={(text) => flash(false, text)}
        />
      )}

      {tab === 'noshow' && (
        <NoShowWorkflow
          campaigns={campaigns}
          onChanged={(text) => { flash(true, text); loadAll() }}
          onError={(text) => flash(false, text)}
        />
      )}
    </div>
  )
}
