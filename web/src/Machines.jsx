import { useEffect, useState } from 'react'
import {
  Monitor,
  Headset,
  Crown,
  Gamepad2,
  MonitorCheck,
  MonitorPlay,
  CalendarClock,
  Wrench,
  LayoutGrid,
  List,
  ChevronDown,
  ChevronUp,
  Play,
  Clock3,
  ArrowRightLeft,
  Square,
  CalendarPlus,
  Utensils,
  Pencil,
  Trash2,
  Settings2,
  Check,
} from 'lucide-react'
import {
  useHub,
  request,
  Timer,
  Modal,
  SearchBox,
  Table,
  Field,
  Empty,
  Info,
  MemberSelect,
  Toggle,
  Notice,
  states,
  bookingState,
  zoneNames,
  money,
  hm,
  when,
  utc,
  dayInput,
  matches,
} from './core'

const metrics = {
  All: Monitor,
  Available: MonitorCheck,
  Playing: MonitorPlay,
  Reserved: CalendarClock,
  Maintenance: Wrench,
}
const zoneIcons = { Standard: Headset, VIP: Crown, Gaming: Gamepad2 }
function Rig({ state }) {
  return (
    <svg className="rig" viewBox="0 0 84 52" fill="none" aria-hidden="true">
      <ellipse cx="42" cy="46.5" rx="41" ry="3.3" fill="currentColor" opacity=".19" />
      <rect x="61" y="3" width="20" height="42" rx="2.4" fill="#172944" />
      <path d="M62 5h3v38h-3z" fill="#435777" />
      <path d="M68 7h6" stroke="white" strokeLinecap="round" />
      <circle cx="77.5" cy="7" r="1" fill="var(--display)" />
      {[18, 32].map((y) => (
        <g transform={'translate(72.5 ' + y + ')'} key={y}>
          <circle r="6.1" stroke="var(--display)" strokeWidth="1.55" />
          <circle r="3.65" stroke="currentColor" strokeWidth="3.8" strokeDasharray="2 1.83" />
          <circle r="1.6" fill="white" />
        </g>
      ))}
      <path d="M27 34h9l1 5 6 2H20l6-2Z" fill="#324967" />
      <rect x="3" y="3" width="56" height="33" rx="3.5" fill="#213857" stroke="#192c46" strokeWidth="1.6" />
      <rect x="5" y="5" width="52" height="27" rx="1.45" fill="var(--edge)" />
      <path fill="currentColor" d="M5 5h38L16 32H5Z" />
      <path fill="var(--display)" d="M5 5h24L5 28ZM57 32H38l19-19Z" />
      <path fill="#fff" opacity=".17" d="M5 5h13L5 18Z" />
      <path d="M6 32h50" stroke="white" opacity=".2" />
      <path d="M30 34h2" stroke="#fff" strokeLinecap="round" />
      {state === 'Playing' && (
        <path fill="white" d="M27 12.5q0-1.5 1.4-.75l10 6.1q1.4.9 0 1.8l-10 6q-1.4.8-1.4-.7Z" />
      )}
      {state === 'Available' && (
        <path
          d="m25 19 4 4 8-9"
          stroke="white"
          strokeWidth="3"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
      )}
      {state === 'Reserved' && (
        <g stroke="white" strokeWidth="2">
          <circle cx="31" cy="19" r="7" />
          <path d="M31 15v4l3 2" strokeLinecap="round" />
        </g>
      )}
      {state === 'Maintenance' && (
        <path d="m24 25 7-7a5 5 0 0 1 6-6l-3.5 3.5 2 2L39 14a5 5 0 0 1-6 6l-7 7Z" fill="white" />
      )}
      <path d="M12 43.5h34l3 5H9Z" fill="#253753" stroke="#253753" strokeLinejoin="round" />
      <path d="M13 45h32m-33 2h34" stroke="var(--display)" strokeDasharray="2 1" />
      <rect x="52" y="42" width="6" height="7" rx="3" fill="#213857" />
      <path d="M55 43v2" stroke="var(--display)" />
    </svg>
  )
}
function Details({ pc }) {
  const { active, reserved } = useHub()
  const session = active.find((s) => s.computerId === pc.id),
    booking = reserved.find((b) => b.computerId === pc.id)
  if (pc.status === 'Playing' && session)
    return (
      <>
        <Clock3 size={13} />
        <Timer start={session.startedAt} />
      </>
    )
  if (pc.status === 'Reserved' && booking)
    return (
      <>
        <CalendarClock size={14} />
        Đặt {hm(booking.start)}
      </>
    )
  return <>{states[pc.status]}</>
}
function MachineGrid({ zone, items }) {
  const { open, computers } = useHub(),
    [fold, set] = useState(false)
  const room = computers.filter((pc) => pc.zone === zone)
  const ZoneIcon = zoneIcons[zone] ?? Monitor
  return (
    <section className="zone">
      <button className="zone-head" onClick={() => set(!fold)} aria-expanded={!fold}>
        <strong>
          <ZoneIcon size={19} aria-hidden="true" /> {zone}
        </strong>
        <span className="rate">{money(items[0].rate)}/giờ</span>
        <span className="grow" />
        <span className="free">
          {room.filter((c) => c.status === 'Available').length}/{room.length} trống
        </span>
        {fold ? <ChevronDown size={17} /> : <ChevronUp size={17} />}
      </button>
      {!fold && (
        <div className="stations">
          {items.map((pc) => (
            <button
              className={'station ' + pc.status}
              key={pc.id}
              aria-label={pc.id + ' · ' + states[pc.status]}
              onClick={() => open('station', pc)}
            >
              <span className="pc-top">
                <b>{pc.id}</b>
                <i />
              </span>
              <Rig state={pc.status} />
              <span className="pc-time">
                <Details pc={pc} />
              </span>
            </button>
          ))}
        </div>
      )}
    </section>
  )
}
/* Vị trí máy trên bản đồ toàn cảnh (tọa độ % trong phòng). Máy thêm sau nằm ở hàng dự phòng phía dưới. */
const PLAN = {
  'PC-01': [11, 27],
  'PC-02': [19, 27],
  'PC-03': [27, 27],
  'PC-04': [11, 40],
  'PC-05': [19, 40],
  'PC-06': [27, 40],
  'PC-07': [12, 62],
  'PC-08': [20, 62],
  'PC-09': [28, 62],
  'PC-10': [12, 76],
  'PC-11': [20, 76],
  'PC-12': [28, 76],
  'VIP-01': [41, 27],
  'VIP-02': [49, 27],
  'VIP-03': [57, 27],
  'VIP-04': [41, 40],
  'VIP-05': [49, 40],
  'VIP-06': [57, 40],
  'GM-01': [71, 27],
  'GM-02': [79, 27],
  'GM-03': [87, 27],
  'GM-04': [71, 40],
  'GM-05': [79, 40],
  'GM-06': [87, 40],
}
const FLIPPED = new Set([
  'PC-04',
  'PC-05',
  'PC-06',
  'PC-10',
  'PC-11',
  'PC-12',
  'VIP-04',
  'VIP-05',
  'VIP-06',
  'GM-04',
  'GM-05',
  'GM-06',
])
function planPos(pc, fallback) {
  if (PLAN[pc.id]) return PLAN[pc.id]
  const i = fallback % 12
  return [8 + i * 7.6, 89 + Math.floor(fallback / 12) * 8]
}
const LEGEND = [
  ['Available', 'Có thể chọn'],
  ['selected', 'Đã chọn'],
  ['Playing', 'Đang sử dụng'],
  ['Reserved', 'Đang đặt'],
  ['Maintenance', 'Không thể chọn'],
]
function FloorPlan({ computers: all, visible, selectedId, choose }) {
  let spare = 0
  return (
    <div className="floor-scroll">
      <div className="floorplan" role="group" aria-label="Sơ đồ toàn cảnh phòng máy">
        <div className="fp-sign" aria-hidden="true">
          <b>36HUB</b>
          <span>E-SPORTS</span>
        </div>
        <span className="fp-zone" style={{ left: '19%' }} aria-hidden="true">
          Standard
        </span>
        <span className="fp-zone" style={{ left: '49%' }} aria-hidden="true">
          VIP
        </span>
        <span className="fp-zone" style={{ left: '79%' }} aria-hidden="true">
          Gaming
        </span>
        <div className="fp-counter" aria-hidden="true">
          <span>quầy thu ngân</span>
          <i />
        </div>
        <span className="fp-door" aria-hidden="true">
          Lối vào
        </span>
        <span className="fp-plant p1" aria-hidden="true" />
        <span className="fp-plant p2" aria-hidden="true" />
        <span className="fp-plant p3" aria-hidden="true" />
        {all.map((pc) => {
          const [x, y] = planPos(pc, spare++)
          const dim = !visible.has(pc.id)
          return (
            <button
              type="button"
              key={pc.id}
              className={
                'seat ' + pc.status + (pc.id === selectedId ? ' selected' : '') + (dim ? ' dim' : '')
              }
              style={{ left: x + '%', top: y + '%' }}
              aria-label={pc.id + ' · ' + states[pc.status]}
              aria-pressed={pc.id === selectedId}
              title={pc.id + ' · ' + states[pc.status] + ' · ' + money(pc.rate) + '/giờ'}
              disabled={dim}
              onClick={() => choose(pc.id === selectedId ? '' : pc.id)}
            >
              <span className={'seat-desk' + (FLIPPED.has(pc.id) ? ' flip' : '')}>
                <span className="seat-plate">{pc.id}</span>
                <span className="seat-chair" />
              </span>
            </button>
          )
        })}
      </div>
    </div>
  )
}
export function MapView() {
  const { computers, open } = useHub(),
    [state, filter] = useState('All'),
    [zone, select] = useState(''),
    [q, search] = useState(''),
    [table, switchView] = useState(false),
    [mode, setMode] = useState('panorama'),
    [selectedId, choose] = useState('')
  const filtered = computers.filter(
    (p) =>
      (!zone || zone === p.zone) &&
      (state === 'All' || p.status === state) &&
      matches(p.id + ' ' + p.zone, q),
  )
  const visible = new Set(filtered.map((p) => p.id))
  const selectedPc = computers.find((p) => p.id === selectedId && visible.has(p.id))
  const emptyState = (
    <Empty title="Không tìm thấy máy">
      <button
        className="link"
        onClick={() => {
          filter('All')
          select('')
          search('')
          choose('')
        }}
      >
        Xóa bộ lọc
      </button>
    </Empty>
  )
  return (
    <>
      <div className="map-mode" role="group" aria-label="Chế độ bản đồ">
        <div className="map-mode-box">
          <button onClick={() => setMode('panorama')} aria-pressed={mode === 'panorama'}>
            Bản đồ toàn cảnh
          </button>
          <button onClick={() => setMode('normal')} aria-pressed={mode === 'normal'}>
            Bản đồ thông thường
          </button>
        </div>
      </div>
      <div className="metrics">
        {Object.entries(metrics).map(([k, Icon]) => (
          <button
            key={k}
            className={'metric ' + k}
            onClick={() => filter(state === k ? 'All' : k)}
            aria-pressed={state === k}
          >
            <span className="metric-icon">
              <Icon size={23} />
            </span>
            <span>
              <small>{states[k] || 'Tổng máy'}</small>
              <b>
                {
                  computers.filter((p) => (!zone || p.zone === zone) && (k === 'All' || p.status === k))
                    .length
                }
              </b>
            </span>
          </button>
        ))}
      </div>
      <div className="toolbar map-tools">
        <div className="tabs">
          {['', ...zoneNames].map((z) => (
            <button key={z} onClick={() => select(z)} aria-pressed={z === zone}>
              {z || 'Tất cả khu'}
            </button>
          ))}
        </div>
        <div className="flex items-center gap-3">
          <SearchBox placeholder="Tìm máy..." value={q} set={search} />
          {mode === 'normal' && (
            <div className="views">
              <button
                aria-label="Dạng lưới"
                title="Dạng lưới"
                onClick={() => switchView(false)}
                aria-pressed={!table}
              >
                <LayoutGrid size={18} />
              </button>
              <button
                aria-label="Dạng bảng"
                title="Dạng bảng"
                onClick={() => switchView(true)}
                aria-pressed={table}
              >
                <List size={19} />
              </button>
            </div>
          )}
        </div>
      </div>
      {mode === 'panorama' ? (
        filtered.length ? (
          <>
            <FloorPlan computers={computers} visible={visible} selectedId={selectedId} choose={choose} />
            <div className="map-legend" aria-label="Chú thích trạng thái máy">
              {LEGEND.map(([key, label]) =>
                key === 'selected' ? (
                  <span className="map-legend-item" key={key} aria-disabled="true">
                    <i className="sw selected" />
                    {label}
                  </span>
                ) : (
                  <button
                    type="button"
                    className="map-legend-item"
                    key={key}
                    aria-pressed={state === key}
                    onClick={() => filter(state === key ? 'All' : key)}
                  >
                    <i className={'sw ' + key} />
                    {label}
                  </button>
                ),
              )}
            </div>
            <p className="map-pick" role="status">
              {selectedPc
                ? 'Đã chọn ' +
                  selectedPc.id +
                  ' · ' +
                  selectedPc.zone +
                  ' · ' +
                  money(selectedPc.rate) +
                  '/giờ · ' +
                  states[selectedPc.status]
                : computers.filter((p) => p.status === 'Available').length +
                  ' máy trống — chạm vào một máy để chọn chỗ'}
            </p>
            <button
              type="button"
              className="map-confirm"
              disabled={!selectedPc}
              onClick={() => selectedPc && open('station', selectedPc)}
            >
              <Check size={19} aria-hidden="true" />
              {selectedPc ? 'Xác nhận chọn chỗ · ' + selectedPc.id : 'Xác nhận chọn chỗ'}
            </button>
          </>
        ) : (
          emptyState
        )
      ) : !filtered.length ? (
        emptyState
      ) : table ? (
        <div className="panel mt-5">
          <Table cols={['Máy', 'Khu vực', 'Đơn giá', 'Trạng thái', 'Chi tiết', '']}>
            {filtered.map((p) => (
              <tr key={p.id}>
                <td>
                  <b>{p.id}</b>
                </td>
                <td>{p.zone}</td>
                <td>{money(p.rate)}/giờ</td>
                <td>
                  <span className={'tag ' + p.status}>{states[p.status]}</span>
                </td>
                <td>
                  <span className="inline-flex items-center gap-1">
                    <Details pc={p} />
                  </span>
                </td>
                <td>
                  <button className="link" onClick={() => open('station', p)}>
                    Xem máy
                  </button>
                </td>
              </tr>
            ))}
          </Table>
        </div>
      ) : (
        zoneNames.map((z) => {
          const items = filtered.filter((p) => p.zone === z)
          return items.length ? <MachineGrid zone={z} key={z} items={items} /> : null
        })
      )}
    </>
  )
}
function Eligibility({ session }) {
  const [result, set] = useState()
  useEffect(() => {
    let alive = true
    request('sessions/' + session.id + '/eligibility')
      .then((r) => {
        if (alive) set(r)
      })
      .catch((e) => {
        if (alive) set({ reason: e.message })
      })
    return () => {
      alive = false
    }
  }, [session])
  if (!result) return null
  return result.canContinue ? null : <Notice>{result.reason}</Notice>
}
const due = (b) => b && Date.parse(b.start) <= Date.now() + 15 * 60000
function canUse(pc, who, reserved) {
  if (pc.status === 'Available') return true
  if (pc.status !== 'Reserved') return false
  const next = reserved.find((b) => b.computerId === pc.id)
  return !!next && (!due(next) || next.memberId === who)
}
function Station({ pc }) {
  const { staff, admin, open, active, reserved, member, wallet, user } = useHub()
  const s = active.find((s) => s.computerId === pc.id),
    b = reserved.find((b) => b.computerId === pc.id)
  return (
    <Modal title={pc.id}>
      <div className={'machine-hero ' + pc.status}>
        <Rig state={pc.status} />
        <div>
          <b>{states[pc.status]}</b>
          <p>
            {pc.zone} · {money(pc.rate)}/giờ
          </p>
        </div>
      </div>
      <p className="muted">{pc.spec}</p>
      {pc.status === 'Maintenance' ? (
        pc.note && <p>{pc.note}</p>
      ) : (
        <>
          {s && (
            <div className="summary">
              <Info label="Thành viên">{member(s.memberId)}</Info>
              <Info label="Thời gian">
                <Timer start={s.startedAt} />
              </Info>
              <Info label="Tiền giờ tạm tính">{money(s.cost)}</Info>
              <Info label="Số dư ví">{money(wallet(s.memberId))}</Info>
            </div>
          )}
          {b && (
            <div className="summary">
              <Info label="Người đặt">{member(b.memberId)}</Info>
              <Info label="Bắt đầu">{when(b.start)}</Info>
              <Info label="Kết thúc">{when(b.end)}</Info>
            </div>
          )}
          {s && <Eligibility session={s} />}
          <div className="btn-stack">
            {staff && (pc.status === 'Available' || (pc.status === 'Reserved' && b)) && (
              <button
                type="button"
                className="btn primary"
                onClick={() => open('start', pc, due(b) ? b : null)}
              >
                <Play size={17} />
                Mở phiên
              </button>
            )}
            {s && (staff || s.memberId === user.id) && (
              <button type="button" className="btn primary" onClick={() => open('order', s)}>
                <Utensils size={17} />
                Gọi món
              </button>
            )}
            {staff && s && (
              <>
                <button type="button" className="btn" onClick={() => open('transfer', s)}>
                  <ArrowRightLeft size={17} />
                  Chuyển máy
                </button>
                <button type="button" className="btn end" onClick={() => open('stop', s)}>
                  <Square size={15} />
                  Kết thúc phiên
                </button>
              </>
            )}
            {pc.status !== 'Playing' && (
              <button
                type="button"
                className={'btn ' + (!staff ? 'primary' : '')}
                onClick={() => open('book', pc)}
              >
                <CalendarPlus size={17} />
                Đặt máy
              </button>
            )}
            {b && (
              <button type="button" className="btn end" onClick={() => open('cancelBooking', b)}>
                Hủy đặt máy
              </button>
            )}
          </div>
        </>
      )}
      {staff && ['Available', 'Maintenance'].includes(pc.status) && (
        <button className="link" type="button" onClick={() => open('maintenance', pc)}>
          <Wrench size={16} />
          {pc.status === 'Maintenance' ? 'Hoàn tất bảo trì' : 'Bảo trì máy'}
        </button>
      )}
      {admin && pc.status === 'Available' && (
        <button type="button" className="link" onClick={() => open('computer', pc)}>
          <Settings2 size={16} />
          Sửa cấu hình
        </button>
      )}
    </Modal>
  )
}
function UseMachine({ mode, pc, booking }) {
  const { staff, user, computers, reserved, active, write } = useHub()
  const book = mode === 'book'
  const [id, set] = useState(pc?.id || ''),
    [zone, choose] = useState(pc?.zone || ''),
    [who, select] = useState(staff ? booking?.memberId || '' : user.id)
  const [start, time] = useState(() => dayInput(Date.now() + 60000)),
    [length, duration] = useState(120)
  const valid = start && Number.isFinite(Date.parse(start)) && length >= 15 && length <= 1440
  const from = valid ? Date.parse(utc(start)) : 0,
    to = from + length * 60000
  const [slots, showSlots] = useState(null),
    [problem, fail] = useState('')
  useEffect(() => {
    if (!book || !valid) return
    let alive = true
    showSlots(null)
    fail('')
    const params = new URLSearchParams({
      start: new Date(from).toISOString(),
      end: new Date(to).toISOString(),
    })
    const task = setTimeout(
      () =>
        request('computers/available?' + params)
          .then((pcs) => {
            if (alive) showSlots(pcs)
          })
          .catch((e) => {
            if (alive) fail(e.message)
          }),
      160,
    )
    return () => {
      alive = false
      clearTimeout(task)
    }
  }, [book, valid, from, to])
  const pcs = (book ? slots || [] : computers).filter(
    (c) => (!zone || c.zone === zone) && (book || canUse(c, who, reserved)),
  )
  const selected = pcs.find((p) => p.id === id)
  const next = reserved.find((b) => b.computerId === id)
  async function submit(f) {
    const body = { computerId: id, memberId: who }
    if (book)
      await write(
        'bookings',
        { ...body, start: new Date(from).toISOString(), end: new Date(to).toISOString() },
        'Đã đặt ' + id + ' lúc ' + hm(from),
      )
    else await write('sessions/start', { ...body, plan: f.plan }, 'Đã mở phiên tại ' + id)
  }
  return (
    <Modal
      title={book ? 'Đặt máy' : 'Mở phiên chơi'}
      action={book ? 'Xác nhận đặt máy' : 'Mở phiên'}
      submit={submit}
      disabled={!selected || !who || (book ? !valid : active.some((s) => s.memberId === who))}
    >
      <MemberSelect value={who} set={select} />
      {book && (
        <div className="form-grid">
          <Field label="Bắt đầu (giờ Việt Nam)">
            <input
              type="datetime-local"
              required
              min={dayInput()}
              value={start}
              onChange={(e) => time(e.target.value)}
            />
          </Field>
          <Field label="Thời lượng (phút)">
            <input
              type="number"
              required
              min={15}
              max={1440}
              step={1}
              value={length}
              onChange={(e) => duration(e.target.value)}
            />
          </Field>
        </div>
      )}
      <div className="form-grid">
        <Field label="Khu vực">
          <select
            value={zone}
            onChange={(e) => {
              choose(e.target.value)
              set('')
            }}
          >
            <option value="">Tất cả khu</option>
            {zoneNames.map((z) => (
              <option key={z}>{z}</option>
            ))}
          </select>
        </Field>
        <Field label="Máy">
          <select value={selected?.id || ''} onChange={(e) => set(e.target.value)} required>
            <option value="">Chọn máy</option>
            {pcs.map((c) => (
              <option key={c.id} value={c.id}>
                {c.id} · {money(c.rate)}/giờ
              </option>
            ))}
          </select>
        </Field>
      </div>
      <Notice>{problem}</Notice>
      {book && valid && !slots && !problem && <p className="muted">Đang kiểm tra lịch máy…</p>}
      {!pcs.length && (!book || slots) && <Notice>Không có máy trống phù hợp.</Notice>}
      {!book && (
        <>
          <Field label="Gói chơi">
            <select name="plan">
              <option value="Hourly">Tính theo giờ</option>
              <option value="Night">Combo đêm · Giảm 30% từ 22h đến 6h</option>
            </select>
          </Field>
          {next && !due(next) && <p className="muted">Trả hoặc chuyển máy trước {when(next.start)}.</p>}
          {active.some((s) => s.memberId === who) && (
            <Notice>Khách đang chơi. Hãy chuyển máy hoặc đóng phiên.</Notice>
          )}
        </>
      )}
      {book && valid && selected && (
        <div className="summary">
          <Info label="Đến">{when(to)}</Info>
          <Info label="Tạm tính trước ưu đãi">{money(Math.round((length * selected.rate) / 60))}</Info>
        </div>
      )}
      {id && !selected && pcs.length > 0 && <Notice>Máy này đang bận.</Notice>}
    </Modal>
  )
}
function Stop({ s }) {
  const { write, member, wallet, demo, orders, active } = useHub(),
    [sim, change] = useState(false)
  const [quote, set] = useState(null),
    [error, fail] = useState('')
  const now = active.find((a) => a.id === s.id)
  const moved = now && now.segments.length !== s.segments.length
  const meals = orders
    .filter((o) => o.sessionId === s.id && o.status !== 'Cancelled')
    .reduce((sum, o) => sum + o.total, 0)
  const cost = sim ? quote?.cost : now?.cost
  const balance = wallet(s.memberId)
  useEffect(() => {
    if (!sim) return
    let alive = true
    request('sessions/' + s.id + '/cost?simulateMinutes=120')
      .then((q) => {
        if (alive) set(q)
      })
      .catch((e) => {
        if (alive) fail(e.message)
      })
    return () => {
      alive = false
    }
  }, [sim, s.id])
  const insufficient = cost > balance
  return (
    <Modal
      title={'Kết thúc phiên ' + (now?.computerId || s.computerId)}
      action="Thanh toán"
      disabled={!now || now.pending || moved || cost == null || insufficient || (sim && !!error)}
      submit={() =>
        write(
          'sessions/stop',
          {
            sessionId: s.id,
            expectedSegmentCount: s.segments.length,
            ...(sim ? { simulateMinutes: 120 } : {}),
          },
          (r) => 'Đã thu ' + money(r.cost) + ' · ' + r.computerId,
        )
      }
    >
      <Info label="Thành viên">{member(s.memberId)}</Info>
      {demo && s.minutes <= 120 && (
        <label className="check">
          <input
            type="checkbox"
            checked={sim}
            onChange={(e) => {
              set(null)
              fail('')
              change(e.target.checked)
            }}
          />{' '}
          Mô phỏng 2 giờ
        </label>
      )}
      {!now ? (
        <Notice>Phiên chơi đã đóng.</Notice>
      ) : moved ? (
        <Notice>Khách đã chuyển máy. Hãy mở lại phiên.</Notice>
      ) : now.pending ? (
        <Notice>Đang xử lý phiên.</Notice>
      ) : sim && error ? (
        <Notice>{error}</Notice>
      ) : cost == null ? (
        <p>Đang tính tiền giờ…</p>
      ) : (
        <>
          <div className="summary">
            <Info label="Thời lượng">{sim ? '02:00:00' : <Timer start={s.startedAt} />}</Info>
            <Info label={sim ? 'Tiền giờ' : 'Tiền giờ tạm tính'}>{money(cost)}</Info>
            {meals > 0 && (
              <>
                <Info label="Món đã trả">{money(meals)}</Info>
                <hr className="border-slate-200" />
                <Info label="Tổng phiên">{money(cost + meals)}</Info>
              </>
            )}
          </div>
          <Info label="Số dư hiện tại">{money(balance)}</Info>
          {meals > 0 && <Info label="Cần trả">{money(cost)}</Info>}
          {insufficient ? (
            <Notice>Cần nạp thêm {money(cost - balance)} để quyết toán.</Notice>
          ) : (
            <div className="balance-line">
              <Info label="Số dư sau thanh toán">{money(balance - cost)}</Info>
            </div>
          )}
        </>
      )}
    </Modal>
  )
}
export function MachineDialogs() {
  const {
    modal: { type, item: p, extra },
    computers,
    open,
    write,
    member,
    zones,
    reserved,
  } = useHub()
  switch (type) {
    case 'station':
      return <Station pc={computers.find((c) => c.id === p.id) || p} />
    case 'book':
    case 'start':
      return <UseMachine mode={type} pc={p} booking={extra} />
    case 'stop':
      return <Stop s={p} />
    case 'transfer':
      return (
        <Modal
          title={'Chuyển từ ' + p.computerId}
          action="Chuyển máy"
          submit={(f) =>
            write(
              'sessions/transfer',
              { sessionId: p.id, computerId: f.pc, expectedSegmentCount: p.segments.length },
              'Đã chuyển sang ' + f.pc,
            )
          }
        >
          <Field label="Máy có thể chuyển đến">
            <select name="pc" required defaultValue={extra?.computerId || ''}>
              <option value="">Chọn máy</option>
              {computers
                .filter((c) => canUse(c, p.memberId, reserved))
                .map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.id} · {money(c.rate)}/giờ{c.status === 'Reserved' ? ' · Có lịch hẹn' : ''}
                  </option>
                ))}
            </select>
          </Field>
        </Modal>
      )
    case 'cancelBooking':
      return (
        <Modal
          title={'Hủy đặt ' + p.computerId}
          action="Hủy đặt máy"
          danger
          submit={() => write('bookings/' + p.id, null, 'Đã hủy lịch đặt máy', 'DELETE')}
        >
          <p>
            Hủy chỗ của {member(p.memberId)} lúc {when(p.start)}?
          </p>
        </Modal>
      )
    case 'maintenance': {
      const done = p.status === 'Maintenance'
      return (
        <Modal
          title={'Bảo trì ' + p.id}
          action={done ? 'Mở lại máy' : 'Bắt đầu bảo trì'}
          submit={(f) =>
            write(
              'computers/' + p.id + '/status',
              { status: done ? 'Available' : 'Maintenance', note: f.note || '' },
              'Đã cập nhật ' + p.id,
              'PATCH',
            )
          }
        >
          {done ? (
            <p>Đưa {p.id} về trạng thái trống?</p>
          ) : (
            <Field label="Lý do bảo trì">
              <input required name="note" maxLength={180} />
            </Field>
          )}
        </Modal>
      )
    }
    case 'computer':
      return (
        <Modal
          title={p ? 'Sửa máy' : 'Thêm máy'}
          submit={(f) =>
            write('computers' + (p ? '/' + p.id : ''), f, 'Đã lưu máy ' + f.id, p ? 'PUT' : 'POST')
          }
        >
          <Field label="Mã máy">
            <input
              name="id"
              required
              pattern="[a-zA-Z0-9_\\-]{1,20}"
              defaultValue={p?.id}
              readOnly={!!p}
              placeholder="PC-13"
            />
          </Field>
          <Field label="Khu vực">
            <select name="zone" defaultValue={p?.zone}>
              {zoneNames.map((z) => (
                <option key={z}>{z}</option>
              ))}
            </select>
          </Field>
          <Field label="Cấu hình">
            <input name="spec" required maxLength={240} defaultValue={p?.spec} />
          </Field>
        </Modal>
      )
    case 'deleteComputer':
      return (
        <Modal
          title={'Xóa máy ' + p.id}
          danger
          action="Xóa máy"
          submit={() => write('computers/' + p.id, null, 'Đã xóa ' + p.id, 'DELETE')}
        >
          Xóa {p.id} khỏi sơ đồ phòng máy?
        </Modal>
      )
    case 'rates':
      return (
        <Modal
          title="Đơn giá theo khu"
          submit={(f) => write('zones/' + f.zone, { rate: +f.rate }, 'Đã lưu đơn giá', 'PUT')}
        >
          <Field label="Khu vực">
            <select name="zone">
              {zones.map((z) => (
                <option key={z.id} value={z.id}>
                  {z.id} · {money(z.rate)}/giờ
                </option>
              ))}
            </select>
          </Field>
          <Field label="Đơn giá mới (đ/giờ)">
            <input required type="number" name="rate" min={1000} max={1000000} />
          </Field>
        </Modal>
      )
    case 'segments':
      return (
        <Modal title={'Chi tiết phiên #' + p.id}>
          {p.segments.map((seg, i) => (
            <div key={i} className="summary">
              <Info label={seg.computerId + ' · ' + money(seg.rate) + '/giờ'}>{money(seg.cost)}</Info>
              <Info label={when(seg.startedAt)}>{seg.endedAt ? when(seg.endedAt) : 'Đang chơi'}</Info>
            </div>
          ))}
          <Info label="Gói chơi">{p.plan === 'Night' ? 'Combo đêm' : 'Theo giờ'}</Info>
          <Info label="Ưu đãi hạng">{p.discount}%</Info>
          <Info label="Tiền giờ">{money(p.cost)}</Info>
        </Modal>
      )
    default:
      return null
  }
}
export function Bookings() {
  const { bookings, member, open, staff, computers, active, reserved } = useHub(),
    [all, mode] = useState(false)
  function checkIn(b) {
    const pc = computers.find((c) => c.id === b.computerId)
    if (
      !staff ||
      !due(b) ||
      pc?.status !== 'Reserved' ||
      reserved.find((r) => r.computerId === b.computerId)?.id !== b.id
    )
      return null
    const current = active.find((s) => s.memberId === b.memberId)
    return current ? (
      <button className="link" onClick={() => open('transfer', current, b)}>
        Chuyển máy
      </button>
    ) : (
      <button className="link" onClick={() => open('start', pc, b)}>
        Nhận máy
      </button>
    )
  }
  const items = bookings
    .filter((b) => all || b.status === 'Reserved')
    .sort((a, b) => (all ? b.id - a.id : new Date(a.start) - new Date(b.start)))
  return (
    <div className="panel">
      <div className="panelhead">
        <Toggle
          items={[
            [false, 'Sắp tới'],
            [true, 'Tất cả'],
          ]}
          value={all}
          set={mode}
        />
      </div>
      <Table
        cols={['Máy', 'Thành viên', 'Bắt đầu', 'Kết thúc', 'Trạng thái', '']}
        empty={!items.length && 'Chưa có lịch đặt máy'}
      >
        {items.map((b) => (
          <tr key={b.id}>
            <td>
              <b>{b.computerId}</b>
            </td>
            <td>{member(b.memberId)}</td>
            <td>{when(b.start)}</td>
            <td>{when(b.end)}</td>
            <td>
              <span className={'tag ' + b.status}>{bookingState[b.status]}</span>
            </td>
            <td>
              {b.status === 'Reserved' && (
                <div className="flex gap-4 justify-end">
                  {checkIn(b)}
                  <button className="link red" onClick={() => open('cancelBooking', b)}>
                    Hủy đặt
                  </button>
                </div>
              )}
            </td>
          </tr>
        ))}
      </Table>
    </div>
  )
}
export function Sessions() {
  const { sessions, member, open, staff } = useHub(),
    [past, mode] = useState(false)
  const items = sessions.filter((s) => !!s.endedAt === past)
  return (
    <div className="panel">
      <div className="panelhead">
        <Toggle
          items={[
            [false, 'Đang chơi'],
            [true, 'Lịch sử'],
          ]}
          value={past}
          set={mode}
        />
      </div>
      <Table
        cols={['Máy', 'Thành viên', 'Bắt đầu', 'Thời lượng', 'Tiền giờ', '']}
        empty={!items.length && 'Chưa có phiên chơi'}
      >
        {items.map((s) => (
          <tr key={s.id}>
            <td>
              <button className="link" onClick={() => open('segments', s)}>
                {s.computerId}
              </button>
            </td>
            <td>{member(s.memberId)}</td>
            <td>{when(s.startedAt)}</td>
            <td>
              <Timer start={s.startedAt} end={s.endedAt} />
            </td>
            <td>{money(s.cost)}</td>
            <td>
              <div className="flex justify-end gap-4">
                {s.endedAt ? (
                  <button className="link" onClick={() => open('segments', s)}>
                    Chi tiết
                  </button>
                ) : (
                  <>
                    <button className="link" onClick={() => open('order', s)}>
                      Gọi món
                    </button>
                    {staff && (
                      <>
                        <button className="link" onClick={() => open('transfer', s)}>
                          Chuyển máy
                        </button>
                        <button className="link red" onClick={() => open('stop', s)}>
                          Kết thúc
                        </button>
                      </>
                    )}
                  </>
                )}
              </div>
            </td>
          </tr>
        ))}
      </Table>
    </div>
  )
}
export function Equipment() {
  const { computers, open } = useHub()
  return (
    <div className="panel">
      <Table cols={['Máy', 'Khu vực', 'Cấu hình', 'Trạng thái', '']}>
        {computers.map((p) => (
          <tr key={p.id}>
            <td>
              <b>{p.id}</b>
            </td>
            <td>{p.zone}</td>
            <td className="wrap">{p.spec}</td>
            <td>
              <span className={'tag ' + p.status}>{states[p.status]}</span>
            </td>
            <td>
              <div className="flex justify-end gap-2">
                {['Available', 'Maintenance'].includes(p.status) && (
                  <button className="link" onClick={() => open('maintenance', p)}>
                    {p.status === 'Maintenance' ? 'Mở lại' : 'Bảo trì'}
                  </button>
                )}
                <button className="icon" aria-label={'Sửa ' + p.id} onClick={() => open('computer', p)}>
                  <Pencil size={16} />
                </button>
                <button
                  className="icon red"
                  aria-label={'Xóa ' + p.id}
                  onClick={() => open('deleteComputer', p)}
                >
                  <Trash2 size={16} />
                </button>
              </div>
            </td>
          </tr>
        ))}
      </Table>
    </div>
  )
}
