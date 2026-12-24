import {
  Children,
  cloneElement,
  createContext,
  useContext,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
} from 'react'
import { X, LoaderCircle, Search, SearchX, AlertCircle } from 'lucide-react'
export const Context = createContext(null)
export const useHub = () => useContext(Context)
export const roles = { Admin: 'Quản trị viên', Staff: 'Nhân viên', Customer: 'Khách hàng' }
export const states = {
  Available: 'Máy trống',
  Playing: 'Đang chơi',
  Reserved: 'Đã đặt',
  Maintenance: 'Bảo trì',
}
export const orderState = {
  Pending: 'Chờ nhận',
  Preparing: 'Đang làm',
  Delivered: 'Đã giao',
  Cancelled: 'Đã hủy',
}
export const bookingState = {
  Reserved: 'Đã đặt',
  CheckedIn: 'Đã nhận máy',
  Expired: 'Hết hạn',
  Cancelled: 'Đã hủy',
}
export const txType = {
  TopUp: 'Nạp tiền',
  Gaming: 'Giờ chơi',
  Food: 'Đồ ăn, nước uống',
  Refund: 'Hoàn tiền',
}
export const money = (n) => Number(n || 0).toLocaleString('vi-VN') + 'đ'
export const zoneNames = ['Standard', 'VIP', 'Gaming']
const format = (opts) => new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', ...opts })
const fullDate = format({ day: '2-digit', month: '2-digit', year: 'numeric' })
const shortTime = format({ hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
const fullTime = format({ hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' })
export const date = (d) => fullDate.format(new Date(d))
export const hm = (d) => shortTime.format(new Date(d))
export const clock = (d) => fullTime.format(new Date(d))
export const when = (d) => hm(d) + ' · ' + date(d)
export const dayInput = (d = Date.now()) => new Date(+new Date(d) + 7 * 3600000).toISOString().slice(0, 16)
export const utc = (s) => new Date(s + ':00+07:00').toISOString()
export const elapsed = (opened, end = Date.now()) => {
  const secs = Math.max(0, Math.floor((new Date(end) - new Date(opened)) / 1000))
  return [Math.floor(secs / 3600), Math.floor(secs / 60) % 60, secs % 60]
    .map((n) => String(n).padStart(2, '0'))
    .join(':')
}
export function useNow() {
  const [now, set] = useState(Date.now)
  useEffect(() => {
    const id = setInterval(() => set(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])
  return now
}
export function Timer({ start, end }) {
  const now = useNow()
  return elapsed(start, end || now)
}
export function matches(text, query) {
  const norm = (s) =>
    s
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/g, 'd')
      .replace(/[\s-]/g, '')
  return norm(text).includes(norm(query))
}
export async function request(path, body, method = body ? 'POST' : 'GET') {
  const token = sessionStorage.getItem('token')
  const res = await fetch('/api/' + path, {
    method,
    signal: AbortSignal.timeout(15000),
    headers: {
      ...(token ? { Authorization: 'Bearer ' + token } : {}),
      ...(body ? { 'Content-Type': 'application/json' } : {}),
    },
    body: body ? JSON.stringify(body) : undefined,
  }).catch(() => {
    throw Error('Không kết nối được máy chủ. Vui lòng thử lại.')
  })
  const value = await res.text()
  let json
  try {
    json = value ? JSON.parse(value) : null
  } catch {
    if (res.ok) throw Error('Máy chủ trả về dữ liệu không hợp lệ.')
  }
  if (!res.ok) {
    if (res.status === 401 && token && token === sessionStorage.getItem('token'))
      window.dispatchEvent(new Event('expired'))
    const error = Error(
      json?.message ||
        {
          401: 'Tên đăng nhập hoặc mật khẩu chưa đúng.',
          403: 'Bạn không có quyền thực hiện thao tác này.',
          409: 'Dữ liệu vừa thay đổi. Hãy thử lại.',
          400: 'Vui lòng kiểm tra thông tin đã nhập.',
        }[res.status] ||
        'Dịch vụ chưa sẵn sàng. Hãy thử lại sau.',
    )
    error.status = res.status
    throw error
  }
  return json
}

export function SearchBox({ value, set, placeholder = 'Tìm kiếm…' }) {
  return (
    <label className="search">
      <Search size={17} />
      <input
        aria-label={placeholder}
        placeholder={placeholder}
        value={value}
        onChange={(e) => set(e.target.value)}
      />
      {value && (
        <button type="button" aria-label="Xóa tìm kiếm" onClick={() => set('')}>
          <X size={16} />
        </button>
      )}
    </label>
  )
}
export function Field({ label, children, wide = false }) {
  return (
    <label className={'field ' + (wide ? 'wide' : '')}>
      <span>{label}</span>
      {children}
    </label>
  )
}
export function Empty({ title = 'Chưa có dữ liệu', children }) {
  return (
    <div className="empty">
      <SearchX size={29} />
      <b>{title}</b>
      {children}
    </div>
  )
}
export function Notice({ children }) {
  return children ? (
    <div className="notice" role="alert">
      <AlertCircle size={17} />
      <span>{children}</span>
    </div>
  ) : null
}
export function Table({ cols, children, empty }) {
  const rows = Children.map(
    children,
    (row) =>
      row &&
      cloneElement(
        row,
        {},
        Children.map(row.props.children, (cell, i) => cell && cloneElement(cell, { 'data-label': cols[i] })),
      ),
  )
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr>
            {cols.map((v, i) => (
              <th scope="col" key={i}>
                {v}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>{rows}</tbody>
      </table>
      {empty && <Empty title={empty === true ? undefined : empty} />}
    </div>
  )
}
export function Modal({
  title,
  children,
  submit,
  action = 'Lưu',
  danger = false,
  disabled = false,
  wide = false,
}) {
  const { close } = useHub(),
    ref = useRef()
  const [error, fail] = useState(''),
    [busy, wait] = useState(false)
  useLayoutEffect(() => {
    const dlg = ref.current
    const trigger = document.activeElement
    dlg.showModal()
    return () => {
      dlg.close()
      if (trigger?.isConnected) trigger.focus({ preventScroll: true })
    }
  }, [])
  async function send(e) {
    e.preventDefault()
    if (busy || !submit || disabled) return
    wait(true)
    fail('')
    try {
      await submit(Object.fromEntries(new FormData(e.currentTarget)))
    } catch (err) {
      fail(err.message)
    } finally {
      wait(false)
    }
  }
  return (
    <dialog
      aria-labelledby="dlg-title"
      className={wide ? 'large' : ''}
      ref={ref}
      onCancel={(e) => {
        e.preventDefault()
        if (!busy) close()
      }}
      onClick={(e) => {
        if (e.target === ref.current && !busy) close()
      }}
    >
      <form onSubmit={send}>
        <header>
          <h2 id="dlg-title">{title}</h2>
          <button disabled={busy} className="icon" aria-label="Đóng" type="button" onClick={close}>
            <X size={20} />
          </button>
        </header>
        <div className="dialog-body">
          {children}
          <Notice>{error}</Notice>
        </div>
        {submit && (
          <footer>
            <button className="btn" type="button" onClick={close} disabled={busy}>
              Hủy
            </button>
            <button className={'btn ' + (danger ? 'danger' : 'primary')} disabled={busy || disabled}>
              {busy && <LoaderCircle className="animate-spin" size={17} />}
              {action}
            </button>
          </footer>
        )}
      </form>
    </dialog>
  )
}
export function Toggle({ items, value, set }) {
  return (
    <div className="toggle">
      {items.map(([key, title]) => (
        <button type="button" aria-pressed={value === key} key={key} onClick={() => set(key)}>
          {title}
        </button>
      ))}
    </div>
  )
}
export function Info({ label, children }) {
  return (
    <div className="info">
      <span>{label}</span>
      <strong>{children}</strong>
    </div>
  )
}
export function MemberSelect({ value, set, all = false }) {
  const { members, staff, user, wallet } = useHub()
  const choices = members.filter((m) => all || m.role === 'Customer')
  return (
    <Field label="Thành viên">
      <select
        name="memberId"
        value={value ?? ''}
        onChange={(e) => set(Number(e.target.value))}
        disabled={!staff}
        required
      >
        {staff && <option value="">Chọn thành viên</option>}
        {(staff ? choices : [user]).map((m) => (
          <option key={m.id} value={m.id}>
            {m.name} (@{m.username}) · {money(wallet(m.id))}
          </option>
        ))}
      </select>
    </Field>
  )
}
