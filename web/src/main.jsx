import React, { useCallback, useEffect, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import {
  PanelLeft,
  LayoutGrid,
  Wallet,
  CircleDollarSign,
  CalendarDays,
  Users,
  LogOut,
  Utensils,
  Bell,
  ListOrdered,
  Plus,
  ChartColumn,
  Clock3,
  Menu,
  Check,
  LoaderCircle,
  History,
  X,
  MonitorCog,
  BadgePercent,
} from 'lucide-react'
import '@fontsource-variable/sora'
import '@fontsource/be-vietnam-pro/latin-400.css'
import '@fontsource/be-vietnam-pro/vietnamese-400.css'
import '@fontsource/be-vietnam-pro/latin-500.css'
import '@fontsource/be-vietnam-pro/vietnamese-500.css'
import '@fontsource/be-vietnam-pro/latin-600.css'
import '@fontsource/be-vietnam-pro/vietnamese-600.css'
import '@fontsource/be-vietnam-pro/latin-700.css'
import '@fontsource/be-vietnam-pro/vietnamese-700.css'
import {
  Context,
  useHub,
  useNow,
  date,
  clock,
  roles,
  request,
  Notice,
  Field,
  money,
  Modal,
  Empty,
  when,
} from './core'
import { MapView, MachineDialogs, Bookings, Sessions, Equipment } from './Machines'
import { Orders, FoodDialogs, MenuPage } from './Food'
import { Members, Finance, Reports, AccountDialogs } from './Accounts'
import './style.css'
import './panels.css'

const nav = [
  [
    'Vận hành',
    [
      ['map', 'Sơ đồ máy', LayoutGrid],
      ['bookings', 'Đặt máy', CalendarDays],
      ['sessions', 'Phiên chơi', History],
      ['orders', 'Đơn hàng', ListOrdered],
      ['menu', 'Thực đơn', Utensils],
    ],
  ],
  [
    'Quản lý',
    [
      ['members', 'Thành viên', Users, 'staff'],
      ['finance', 'Ví & giao dịch', Wallet],
      ['reports', 'Doanh thu', ChartColumn, 'admin'],
      ['equipment', 'Quản lý máy', MonitorCog, 'admin'],
    ],
  ],
]
const pages = {
  map: MapView,
  bookings: Bookings,
  sessions: Sessions,
  orders: Orders,
  menu: MenuPage,
  members: Members,
  finance: Finance,
  reports: Reports,
  equipment: Equipment,
}
const titles = Object.fromEntries(nav.flatMap(([, links]) => links.map(([key, label]) => [key, label])))
function Brand() {
  return (
    <div className="brand">
      <img src="/mark.svg" width="40" height="40" alt="" />
      <span>
        <b>36</b>HUB
      </span>
    </div>
  )
}
function Login({ enter, problem, retry }) {
  const [create, flip] = useState(false),
    [busy, setBusy] = useState(false),
    [error, setError] = useState('')
  useEffect(() => {
    document.title = (create ? 'Tạo tài khoản' : 'Đăng nhập') + ' · 36HUB'
  }, [create])
  async function send(e) {
    e.preventDefault()
    setBusy(true)
    setError('')
    try {
      enter(
        await request(
          'auth/' + (create ? 'register' : 'login'),
          Object.fromEntries(new FormData(e.currentTarget)),
        ),
      )
    } catch (err) {
      setError(err.message)
    } finally {
      setBusy(false)
    }
  }
  return (
    <main className="login">
      <div className="venue">
        <img src="/gaming.webp" width="1122" height="1402" alt="" fetchPriority="high" />
      </div>
      <form onSubmit={send}>
        <Brand />
        <h1>{create ? 'Tạo tài khoản' : 'Đăng nhập'}</h1>
        {create && (
          <>
            <Field label="Họ và tên">
              <input name="name" autoComplete="name" required maxLength={80} />
            </Field>
            <Field label="Điện thoại">
              <input name="phone" type="tel" autoComplete="tel" required maxLength={13} />
            </Field>
          </>
        )}
        <Field label="Tên đăng nhập">
          <input name="username" autoComplete="username" minLength={3} maxLength={32} required />
        </Field>
        <Field label="Mật khẩu">
          <input
            name="password"
            type="password"
            autoComplete={create ? 'new-password' : 'current-password'}
            required
            minLength={create ? 8 : 1}
            maxLength={128}
            placeholder={create ? 'Tối thiểu 8 ký tự' : undefined}
          />
        </Field>
        <Notice>{error || problem}</Notice>
        <button className="btn primary" disabled={busy}>
          {create ? 'Đăng ký' : 'Đăng nhập'}
        </button>
        <button
          type="button"
          className="link"
          onClick={() => {
            flip(!create)
            setError('')
          }}
        >
          {create ? 'Quay lại đăng nhập' : 'Đăng ký thành viên'}
        </button>
        {problem && (
          <button type="button" className="btn" onClick={retry}>
            Kết nối lại
          </button>
        )}
      </form>
    </main>
  )
}
function Clock() {
  const now = useNow()
  return (
    <div className="clock">
      <Clock3 size={16} />
      <b>{clock(now)}</b>
      <span>{date(now)}</span>
    </div>
  )
}
function Header() {
  const { staff, user, open, orders, bookings, wallet, drawer, compact, small, go } = useHub()
  const alerts = orders.some((o) => o.status === 'Pending') || bookings.some((b) => b.status === 'Reserved')
  return (
    <header className="topbar">
      <button
        id="nav-open"
        className="icon mobile"
        aria-label="Mở menu"
        aria-controls="sidebar"
        onClick={() => drawer(true)}
      >
        <Menu size={22} />
      </button>
      <button
        className="icon desktop"
        title={small ? 'Mở rộng thanh bên' : 'Thu gọn thanh bên'}
        onClick={() => compact((c) => !c)}
      >
        <PanelLeft size={19} />
      </button>
      <span className="mobile location">36HUB</span>
      <span className="grow" />
      {!staff && (
        <button className="link" onClick={() => go('finance')}>
          <Wallet size={16} />
          {money(wallet(user.id))}
        </button>
      )}
      <Clock />
      <button className="icon notify" aria-label="Thông báo" onClick={() => open('alerts')}>
        <Bell size={20} />
        {alerts && <i />}
      </button>
      <span className="divider" />
      <button className="account-btn" aria-label="Tài khoản" onClick={() => open('profile')}>
        <span className="avatar">
          {user.name
            .trim()
            .split(/\s+/)
            .slice(-2)
            .map((n) => n[0])
            .join('')
            .toUpperCase()}
        </span>
        <span>
          <b>{user.name}</b>
          <small>{roles[user.role]}</small>
        </span>
      </button>
    </header>
  )
}
function Sidebar() {
  const { current, go, orders, staff, admin, drawer, showDrawer, logout } = useHub()
  const count = orders.filter((o) => o.status === 'Pending' || o.status === 'Preparing').length
  const sidebar = useRef(null)
  useEffect(() => {
    if (!showDrawer) return
    const panel = sidebar.current
    const trigger = document.getElementById('nav-open')
    const desktop = matchMedia('(min-width: 981px)')
    const hide = () => drawer(false)
    const first = panel.querySelector('button')
    const last = panel.querySelector('.signout')
    first.focus()
    function keyboard(e) {
      if (e.key === 'Escape') hide()
      if (e.key !== 'Tab') return
      if (document.activeElement === (e.shiftKey ? first : last)) {
        e.preventDefault()
        ;(e.shiftKey ? last : first).focus()
      }
    }
    window.addEventListener('keydown', keyboard)
    desktop.addEventListener('change', hide)
    return () => {
      window.removeEventListener('keydown', keyboard)
      desktop.removeEventListener('change', hide)
      trigger?.focus({ preventScroll: true })
    }
  }, [drawer, showDrawer])
  return (
    <>
      {showDrawer && <div aria-hidden="true" className="veil" onClick={() => drawer(false)} />}
      <aside
        id="sidebar"
        ref={sidebar}
        aria-label="Điều hướng chính"
        role={showDrawer ? 'dialog' : undefined}
        aria-modal={showDrawer || undefined}
        className={showDrawer ? 'show' : ''}
      >
        <div className="brandrow">
          <Brand />
          <button className="mobile icon" aria-label="Đóng" onClick={() => drawer(false)}>
            <X />
          </button>
        </div>
        <nav aria-label="Điều hướng chính">
          {nav.map(([group, links]) => (
            <div key={group} role="group" aria-label={group}>
              {links
                .filter(([, , , gate]) => !gate || (gate === 'staff' ? staff : admin))
                .map(([key, label, Icon]) => (
                  <a
                    key={key}
                    title={label}
                    href={'#' + key}
                    aria-current={current === key ? 'page' : undefined}
                    onClick={(e) => {
                      e.preventDefault()
                      go(key)
                    }}
                  >
                    <Icon size={19} />
                    <span>{label}</span>
                    {key === 'orders' && count > 0 && <b>{count}</b>}
                  </a>
                ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-bottom">
          <button className="signout" title="Đăng xuất" onClick={logout}>
            <LogOut size={18} />
            <span>Đăng xuất</span>
          </button>
        </div>
      </aside>
    </>
  )
}
function Alerts() {
  const { orders, bookings, go, destination } = useHub()
  const pending = orders.filter((o) => o.status === 'Pending')
  const upcoming = bookings.filter((b) => b.status === 'Reserved')
  return (
    <Modal title="Thông báo">
      {!pending.length && !upcoming.length && <Empty title="Không có thông báo mới" />}
      {pending.map((o) => (
        <button className="rowlink" key={o.id} onClick={() => go('orders')}>
          <Utensils />
          Đơn #{o.id} · {destination(o)} · Chờ nhận
        </button>
      ))}
      {upcoming.map((b) => (
        <button className="rowlink" key={b.id} onClick={() => go('bookings')}>
          <CalendarDays />
          Lịch đặt {b.computerId} lúc {when(b.start)}
        </button>
      ))}
    </Modal>
  )
}
function Actions() {
  const { current, open, staff, admin, demo } = useHub()
  const topup = staff || demo ? [['topup', 'Nạp tiền', Wallet]] : []
  const choices =
    {
      map: [...topup, ['book', 'Đặt máy', Plus]],
      bookings: [['book', 'Đặt máy', Plus]],
      sessions: staff ? [['start', 'Mở phiên', Plus]] : [],
      orders: [['order', 'Gọi món', Plus]],
      menu: [...(admin ? [['product', 'Thêm món', Plus]] : []), ['order', 'Gọi món', Utensils]],
      members: [
        ...(admin ? [['tiers', 'Hạng thành viên', BadgePercent]] : []),
        ['topup', 'Nạp tiền', Wallet],
      ],
      equipment: [
        ['rates', 'Đơn giá', CircleDollarSign],
        ['computer', 'Thêm máy', Plus],
      ],
      finance: topup,
    }[current] || []
  return (
    <div className="actions">
      {choices.map(([key, label, Icon], i) => (
        <button
          className={'btn ' + (i === choices.length - 1 ? 'primary' : '')}
          key={key}
          onClick={() => open(key)}
        >
          <Icon size={18} />
          {label}
        </button>
      ))}
    </div>
  )
}
function Dashboard({ user, setUser, logout, demo }) {
  const staff = user.role !== 'Customer',
    admin = user.role === 'Admin'
  const [data, store] = useState(null),
    [error, warn] = useState(''),
    [modal, dialog] = useState(null),
    [message, toast] = useState('')
  const [current, navigate] = useState(location.hash.slice(1) || 'map'),
    [showDrawer, drawer] = useState(false),
    [small, compact] = useState(false)
  const last = useRef(0),
    timer = useRef(0),
    loading = useRef(false)
  const refresh = useCallback(async () => {
    const id = ++last.current
    loading.current = true
    const endpoints = [
      'auth/me',
      'computers',
      'bookings',
      'sessions',
      'orders',
      'products',
      'wallets',
      'transactions',
      'invoices',
      ...(staff ? ['members'] : []),
      ...(admin ? ['tiers', 'zones', 'categories'] : []),
    ]
    try {
      const result = await Promise.all(endpoints.map((p) => request(p)))
      if (id !== last.current) return
      setUser(result[0])
      store(Object.fromEntries(endpoints.map((key, i) => [key, result[i]])))
      warn('')
    } catch (e) {
      if (id === last.current) warn(e.message)
    } finally {
      if (id === last.current) loading.current = false
    }
  }, [admin, staff])
  useEffect(() => {
    refresh()
    const interval = setInterval(() => {
      if (!document.hidden && !loading.current) refresh()
    }, 12000)
    const hash = () => {
      navigate(location.hash.slice(1) || 'map')
      drawer(false)
      dialog(null)
      window.scrollTo(0, 0)
    }
    window.addEventListener('hashchange', hash)
    return () => {
      last.current++
      clearInterval(interval)
      clearTimeout(timer.current)
      window.removeEventListener('hashchange', hash)
    }
  }, [refresh])
  const go = (key) => {
    dialog(null)
    drawer(false)
    location.hash = key
  }
  const open = (type, item, extra) => {
    toast('')
    dialog({ type, item, extra })
  }
  function success(text) {
    dialog(null)
    toast(text)
    clearTimeout(timer.current)
    timer.current = setTimeout(() => toast(''), 3800)
    refresh()
  }
  const write = async (path, body, msg, method) => {
    const result = await request(path, body, method)
    success(typeof msg === 'function' ? msg(result) : msg)
    return result
  }
  const screen =
    nav
      .flatMap(([, links]) => links)
      .find(([k, , , gate]) => current === k && (!gate || (gate === 'staff' ? staff : admin)))?.[0] || 'map'
  const Page = pages[screen]
  useEffect(() => {
    document.title = titles[screen] + ' · 36HUB'
  }, [screen])
  if (!data)
    return (
      <div className="splash">
        <Brand />
        {error ? (
          <>
            <Notice>{error}</Notice>
            <button className="btn" onClick={refresh}>
              Thử lại
            </button>
            <button className="btn" onClick={logout}>
              Đăng xuất
            </button>
          </>
        ) : (
          <LoaderCircle className="animate-spin" />
        )}
      </div>
    )
  const members = staff ? data.members : [user]
  const ctx = {
    ...data,
    user,
    staff,
    admin,
    logout,
    demo,
    members,
    current: screen,
    small,
    go,
    open,
    close: () => dialog(null),
    modal,
    write,
    refresh,
    success,
    drawer,
    showDrawer,
    compact,
    setUser,
    destination: (o) =>
      ['Pending', 'Preparing'].includes(o.status)
        ? data.sessions.find((s) => !s.endedAt && s.id === o.sessionId)?.computerId || 'Đã đóng phiên'
        : o.computerId,
    member: (id) => members.find((m) => m.id === id)?.name || 'Thành viên #' + id,
    wallet: (id) => data.wallets.find((w) => w.memberId === id)?.balance || 0,
    active: data.sessions.filter((s) => !s.endedAt),
    reserved: data.bookings
      .filter((b) => b.status === 'Reserved')
      .sort((a, b) => new Date(a.start) - new Date(b.start)),
  }
  return (
    <Context.Provider value={ctx}>
      <div className={'shell ' + (small ? 'compact' : '')}>
        {!showDrawer && (
          <a
            className="skip"
            href="#content"
            onClick={(e) => {
              e.preventDefault()
              document.getElementById('content').focus()
            }}
          >
            Đến nội dung chính
          </a>
        )}
        <Sidebar />
        <div className="work" inert={showDrawer}>
          <Header />
          <main id="content" tabIndex={-1} data-page={screen} className="content">
            {error && (
              <Notice>
                {error}{' '}
                <button className="link" onClick={refresh}>
                  Tải lại
                </button>
              </Notice>
            )}
            <div className="page-heading">
              <h1>{titles[screen]}</h1>
              <Actions />
            </div>
            <Page />
          </main>
        </div>
      </div>
      {modal && (
        <React.Fragment key={modal.type}>
          {modal.type === 'alerts' ? (
            <Alerts />
          ) : (
            <>
              <MachineDialogs />
              <FoodDialogs />
              <AccountDialogs />
            </>
          )}
        </React.Fragment>
      )}
      {message && (
        <div role="status" className="toast">
          <Check size={18} />
          {message}
        </div>
      )}
    </Context.Provider>
  )
}
function App() {
  const [user, set] = useState(),
    [demo, setDemo] = useState(false),
    [error, fail] = useState('')
  function enter({ token, user }) {
    sessionStorage.setItem('token', token)
    sessionStorage.removeItem('out')
    set(user)
    fail('')
  }
  function logout() {
    sessionStorage.removeItem('token')
    sessionStorage.setItem('out', '1')
    set(null)
    location.hash = ''
    fail('')
  }
  async function init() {
    set(undefined)
    fail('')
    try {
      const config = await request('auth/config')
      setDemo(config.demo)
      if (sessionStorage.getItem('token')) set(await request('auth/me'))
      else if (config.demo && !sessionStorage.getItem('out'))
        enter(await request('auth/login', { username: 'admin', password: '36HUB@123' }))
      else set(null)
    } catch (e) {
      fail(e.message)
      set(null)
    }
  }
  useEffect(() => {
    window.addEventListener('expired', logout)
    init()
    return () => window.removeEventListener('expired', logout)
  }, [])
  if (user === undefined)
    return (
      <div className="splash">
        <Brand />
        <LoaderCircle className="animate-spin" />
      </div>
    )
  return user ? (
    <Dashboard user={user} setUser={set} demo={demo} logout={logout} />
  ) : (
    <Login enter={enter} problem={error} retry={init} />
  )
}
createRoot(document.getElementById('root')).render(<App />)
