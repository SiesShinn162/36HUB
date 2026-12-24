import { useState, useEffect } from 'react'
import { Pencil, Wallet, ChevronRight } from 'lucide-react'
import {
  useHub,
  Modal,
  Table,
  Field,
  Info,
  MemberSelect,
  Toggle,
  Notice,
  SearchBox,
  txType,
  roles,
  request,
  money,
  when,
  dayInput,
  matches,
} from './core'
export function Members() {
  const { members, wallet, open, admin } = useHub(),
    [q, search] = useState('')
  const list = members.filter((m) => matches(m.name + ' ' + m.username + ' ' + m.phone, q))
  return (
    <div className="panel">
      <div className="panelhead">
        <h2>{list.length} tài khoản</h2>
        <SearchBox value={q} set={search} placeholder="Tên, tài khoản, điện thoại" />
      </div>
      <Table cols={['Thành viên', 'Điện thoại', 'Vai trò', 'Hạng', 'Số dư', '']} empty={!list.length}>
        {list.map((m) => (
          <tr key={m.id}>
            <td>
              <b>{m.name}</b>
              <small>@{m.username}</small>
            </td>
            <td>{m.phone}</td>
            <td>{roles[m.role]}</td>
            <td>
              {m.tierName} · {m.discount}%
            </td>
            <td>{money(wallet(m.id))}</td>
            <td>
              <div className="flex gap-3 items-center justify-end">
                {m.role === 'Customer' && (
                  <button className="link" onClick={() => open('topup', m)}>
                    <Wallet size={16} />
                    Nạp tiền
                  </button>
                )}
                {admin && (
                  <button className="icon" aria-label={'Sửa ' + m.name} onClick={() => open('editMember', m)}>
                    <Pencil size={16} />
                  </button>
                )}
              </div>
            </td>
          </tr>
        ))}
      </Table>
    </div>
  )
}
export function Finance() {
  const { transactions, invoices, open, member, staff, user, wallet } = useHub()
  const [invoice, mode] = useState(false),
    [q, set] = useState('')
  const items = (invoice ? invoices : transactions)
    .filter((t) => matches(member(t.memberId) + ' ' + t.description + ' ' + txType[t.type], q))
    .sort((a, b) => b.id - a.id)
  return (
    <div className="panel transactions">
      {!staff && (
        <div className="panelhead">
          <h2>Số dư ví</h2>
          <h2>{money(wallet(user.id))}</h2>
        </div>
      )}
      <div className="panelhead">
        <Toggle
          items={[
            [false, 'Giao dịch'],
            [true, 'Hóa đơn'],
          ]}
          value={invoice}
          set={mode}
        />
        <SearchBox value={q} set={set} />
      </div>
      <Table
        cols={['Mã', 'Thời gian', 'Thành viên', 'Loại', 'Nội dung', 'Số tiền', '']}
        empty={!items.length}
      >
        {items.map((t) => (
          <tr key={t.id}>
            <td>#{t.id}</td>
            <td>{when(t.createdAt)}</td>
            <td>{member(t.memberId)}</td>
            <td>{txType[t.type]}</td>
            <td className="wrap">{t.description}</td>
            <td>
              <b className={['TopUp', 'Refund'].includes(t.type) ? 'positive' : ''}>
                {['TopUp', 'Refund'].includes(t.type) ? '+' : '−'}
                {money(t.amount)}
              </b>
            </td>
            <td>
              {invoice && (
                <button className="link" onClick={() => open('invoice', t)}>
                  Chi tiết
                </button>
              )}
            </td>
          </tr>
        ))}
      </Table>
    </div>
  )
}
function Topup({ m }) {
  const { write, wallet, staff, user, refresh } = useHub()
  const [selected, select] = useState(m?.id || ''),
    [amount, set] = useState(100000),
    [retry, remember] = useState(null)
  const id = staff ? selected : user.id
  async function submit() {
    const payload = retry ?? {
      ...(staff ? { memberId: id } : {}),
      amount: +amount,
      requestId: crypto.randomUUID(),
    }
    try {
      await write(
        staff ? 'wallets/topup' : 'wallets/me/topup',
        payload,
        (r) => 'Nạp tiền thành công · Số dư ' + money(r.balance),
      )
    } catch (error) {
      remember(!error.status || error.status >= 500 ? payload : null)
      refresh()
      throw error
    }
  }
  if (retry)
    return (
      <Modal title="Nạp tiền" action="Thử lại giao dịch" submit={submit}>
        <Info label="Số tiền">{money(retry.amount)}</Info>
        <p>Chưa xác nhận kết quả nạp tiền. Thử lại sẽ dùng cùng giao dịch.</p>
      </Modal>
    )
  return (
    <Modal title="Nạp tiền" action="Xác nhận nạp tiền" disabled={!id || !amount} submit={submit}>
      {staff && <MemberSelect value={id} set={select} />}
      <Field label="Số tiền (đ)">
        <input
          required
          min={1}
          max={100000000}
          type="number"
          value={amount}
          onChange={(e) => set(e.target.value)}
        />
      </Field>
      <div className="presets">
        {[20000, 50000, 100000, 200000].map((n) => (
          <button key={n} type="button" onClick={() => set(n)} aria-pressed={+amount === n}>
            {money(n)}
          </button>
        ))}
      </div>
      {id !== '' && (
        <div className="summary">
          <Info label="Số dư hiện tại">{money(wallet(id))}</Info>
          <Info label="Sau khi nạp">{money(wallet(id) + Number(amount))}</Info>
        </div>
      )}
    </Modal>
  )
}
export function AccountDialogs() {
  const {
    modal: { type, item: p },
    tiers,
    user,
    member,
    wallet,
    open,
    write,
    setUser,
  } = useHub()
  switch (type) {
    case 'topup':
      return <Topup m={p} />
    case 'profile':
      return (
        <Modal title="Tài khoản">
          <Info label="Họ tên">{user.name}</Info>
          <Info label="Tài khoản">@{user.username}</Info>
          <Info label="Vai trò">{roles[user.role]}</Info>
          {user.phone && <Info label="Điện thoại">{user.phone}</Info>}
          {user.role === 'Customer' && (
            <>
              <Info label="Hạng">
                {user.tierName}
                {user.discount > 0 && ' · Giảm ' + user.discount + '%'}
              </Info>
              <Info label="Số dư ví">{money(wallet(user.id))}</Info>
            </>
          )}
        </Modal>
      )
    case 'invoice':
      return (
        <Modal title={'Hóa đơn #' + p.id}>
          <Info label="Thời gian">{when(p.createdAt)}</Info>
          <Info label="Thành viên">{member(p.memberId)}</Info>
          <div className="summary">
            {p.items.map((row, i) => (
              <Info key={i} label={row.quantity + ' × ' + row.name}>
                {money(row.price * row.quantity)}
              </Info>
            ))}
          </div>
          <Info label={p.type === 'Refund' ? 'Đã hoàn' : 'Đã thanh toán'}>{money(p.amount)}</Info>
        </Modal>
      )
    case 'tiers':
      return (
        <Modal title="Hạng thành viên">
          {tiers.map((t) => (
            <button type="button" className="rowlink" key={t.id} onClick={() => open('tier', t)}>
              <b>{t.name}</b>
              <span className="grow" />
              Giảm {t.discount}% tiền giờ
              <ChevronRight size={16} />
            </button>
          ))}
        </Modal>
      )
    case 'tier':
      return (
        <Modal
          title="Sửa hạng thành viên"
          submit={(f) =>
            write('tiers/' + p.id, { name: f.name, discount: +f.discount }, 'Đã lưu chính sách ưu đãi', 'PUT')
          }
        >
          <Field label="Tên hạng">
            <input name="name" required defaultValue={p.name} />
          </Field>
          <Field label="Giảm tiền giờ (%)">
            <input name="discount" type="number" min={0} max={100} required defaultValue={p.discount} />
          </Field>
        </Modal>
      )
    case 'editMember':
      return (
        <Modal
          title={'Chỉnh sửa @' + p.username}
          submit={async (f) => {
            const updated = await write(
              'members/' + p.id,
              { ...f, tierId: +f.tierId },
              'Đã lưu thông tin thành viên',
              'PUT',
            )
            if (p.id === user.id && updated?.username) setUser(updated)
          }}
        >
          <Field label="Họ và tên">
            <input name="name" required defaultValue={p.name} />
          </Field>
          <Field label="Điện thoại">
            <input name="phone" type="tel" required={Boolean(p.phone)} defaultValue={p.phone} />
          </Field>
          <div className="form-grid">
            <Field label="Vai trò">
              <select name="role" defaultValue={p.role}>
                {Object.entries(roles).map(([k, v]) => (
                  <option value={k} key={k}>
                    {v}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Hạng">
              <select name="tierId" defaultValue={p.tierId}>
                {tiers.map((t) => (
                  <option value={t.id} key={t.id}>
                    {t.name} ({t.discount}%)
                  </option>
                ))}
              </select>
            </Field>
          </div>
        </Modal>
      )
    default:
      return null
  }
}
export function Reports() {
  const hub = useHub(),
    today = dayInput().slice(0, 10)
  const [monthly, mode] = useState(true),
    [value, change] = useState(today),
    [result, store] = useState()
  const from = monthly ? value.slice(0, 7) + '-01' : value
  const lastDay = new Date(from + 'T00:00:00Z')
  if (monthly) lastDay.setUTCMonth(lastDay.getUTCMonth() + 1, 0)
  const to = lastDay.toISOString().slice(0, 10)
  const query = 'from=' + from + '&to=' + to
  useEffect(() => {
    let live = true
    Promise.all([request('reports/revenue?' + query), request('products/top?' + query)])
      .then(([report, top]) => {
        if (live) store({ query, report, top })
      })
      .catch((e) => {
        if (live) store({ query, error: e.message })
      })
    return () => {
      live = false
    }
  }, [query, hub.transactions])
  const { report, top, error } = result?.query === query ? result : {}
  return (
    <div className="panel">
      <div className="panelhead">
        <Toggle
          items={[
            [false, 'Theo ngày'],
            [true, 'Theo tháng'],
          ]}
          value={monthly}
          set={mode}
        />
        <input
          aria-label="Thời gian thống kê"
          type={monthly ? 'month' : 'date'}
          min={monthly ? '0002-01' : '0002-01-01'}
          max={monthly ? '9998-12' : '9998-12-31'}
          value={monthly ? value.slice(0, 7) : value}
          onChange={(e) => {
            if (e.target.value && e.target.validity.valid) change(e.target.value + (monthly ? '-01' : ''))
          }}
        />
      </div>
      <Notice>{error}</Notice>
      {!report && !error && (
        <div role="status" className="panelhead muted">
          Đang tải…
        </div>
      )}
      {report && !error && (
        <>
          <div className="totals">
            {[
              ['Tiền giờ', report.gaming],
              ['Tiền món', report.food],
              ['Tổng doanh thu', report.total],
            ].map(([label, n]) => (
              <div key={label}>
                <p>{label}</p>
                <b>{money(n)}</b>
              </div>
            ))}
          </div>
          <Table
            cols={['Ngày', 'Tiền giờ', 'Tiền món sau hoàn', 'Doanh thu']}
            empty={!report.days.some((d) => d.food || d.gaming) && 'Chưa phát sinh doanh thu'}
          >
            {report.days
              .filter((d) => d.food || d.gaming)
              .map((d) => (
                <tr key={d.date}>
                  <td>{d.date.split('-').reverse().join('/')}</td>
                  <td>{money(d.gaming)}</td>
                  <td>{money(d.food)}</td>
                  <td>
                    <b>{money(d.total)}</b>
                  </td>
                </tr>
              ))}
          </Table>
          <div className="panelhead">
            <h2>Món bán chạy</h2>
          </div>
          <Table cols={['Tên món', 'Số lượng', 'Doanh thu']} empty={!top.length && 'Chưa có món được giao'}>
            {top.map((p) => (
              <tr key={p.id}>
                <td>{p.name}</td>
                <td>{p.quantity}</td>
                <td>{money(p.revenue)}</td>
              </tr>
            ))}
          </Table>
        </>
      )}
    </div>
  )
}
