import { useState } from 'react'
import {
  Soup,
  Coffee,
  CupSoda,
  Beef,
  CookingPot,
  GlassWater,
  Minus,
  Plus,
  Trash2,
  Pencil,
  Utensils,
} from 'lucide-react'
import { useHub, Modal, Table, Field, Empty, Info, Toggle, Notice, orderState, money, when } from './core'

// Atlas order is independent of database IDs, categories and display sorting.
const photos = [
  'Mì trứng',
  'Combo mì + nước',
  'Cơm rang',
  'Xúc xích',
  'Nước suối',
  'Coca-Cola',
  'Sting',
  'Cà phê sữa',
]
function Dish({ p }) {
  const slot = photos.indexOf(p.name)
  if (slot !== -1)
    return (
      <span
        aria-hidden="true"
        className="dish-photo"
        style={{ backgroundPosition: ((slot % 4) * 100) / 3 + '% ' + (slot < 4 ? '0%' : '100%') }}
      />
    )
  const Icon = /cà phê/i.test(p.name)
    ? Coffee
    : /nước suối/i.test(p.name)
      ? GlassWater
      : /mì/i.test(p.name)
        ? Soup
        : /xúc xích/i.test(p.name)
          ? Beef
          : /cơm/i.test(p.name)
            ? CookingPot
            : /nước|uống/i.test(p.category)
              ? CupSoda
              : Utensils
  return (
    <span className={'dish ' + ([Coffee, GlassWater, CupSoda].includes(Icon) ? 'drink' : '')}>
      <Icon size={22} />
    </span>
  )
}
export function MenuPage() {
  const { products, open, admin } = useHub()
  const groups = [...new Set(products.map((p) => p.category))]
  return (
    <div className="panel">
      {admin && (
        <div className="panelhead">
          <h2>{products.length} món</h2>
          <button className="link" onClick={() => open('categories')}>
            Quản lý danh mục
          </button>
        </div>
      )}
      {!groups.length && <Empty title="Chưa có món nào" />}
      {groups.map((group) => (
        <section className="dish-group" key={group}>
          <h2>{group}</h2>
          <div className="dish-grid">
            {products
              .filter((p) => p.category === group)
              .map((p) => (
                <div key={p.id} className="dish-item">
                  <Dish p={p} />
                  <div className="grow min-w-0">
                    <b>{p.name}</b>
                    <p>
                      {money(p.price)} · {p.stock ? 'Còn ' + p.stock : 'Hết món'}
                    </p>
                  </div>
                  {admin ? (
                    <>
                      <button
                        aria-label={'Sửa ' + p.name}
                        className="icon"
                        onClick={() => open('product', p)}
                      >
                        <Pencil size={16} />
                      </button>
                      <button
                        aria-label={'Xóa ' + p.name}
                        className="icon red"
                        onClick={() => open('deleteProduct', p)}
                      >
                        <Trash2 size={16} />
                      </button>
                    </>
                  ) : (
                    <button className="btn" disabled={!p.stock} onClick={() => open('order', null, p)}>
                      <Plus size={16} />
                      Chọn
                    </button>
                  )}
                </div>
              ))}
          </div>
        </section>
      ))}
    </div>
  )
}
export function Orders() {
  const { orders, member, open, staff, destination } = useHub(),
    [all, mode] = useState(false)
  const items = orders
    .filter((o) => all || ['Pending', 'Preparing'].includes(o.status))
    .sort((a, b) => b.id - a.id)
  return (
    <div className="panel">
      <div className="panelhead">
        <Toggle
          items={[
            [false, 'Đang xử lý'],
            [true, 'Tất cả đơn'],
          ]}
          value={all}
          set={mode}
        />
      </div>
      <Table
        cols={['Đơn', 'Máy', 'Thành viên', 'Món', 'Tổng tiền', 'Trạng thái', '']}
        empty={!items.length && 'Chưa có đơn hàng'}
      >
        {items.map((o) => (
          <tr key={o.id}>
            <td>
              #{o.id}
              <small>{when(o.createdAt)}</small>
            </td>
            <td>
              <b>{destination(o)}</b>
            </td>
            <td>{member(o.memberId)}</td>
            <td className="wrap">
              {o.items.map((i, k) => (
                <div key={k}>
                  {i.quantity} × {i.name}
                </div>
              ))}
            </td>
            <td>{money(o.total)}</td>
            <td>
              <span className={'tag ' + o.status}>{orderState[o.status]}</span>
            </td>
            <td>
              {staff && ['Pending', 'Preparing'].includes(o.status) && (
                <div className="flex items-center justify-end gap-3">
                  <button className="link red" onClick={() => open('changeOrder', o, 'Cancelled')}>
                    Hủy
                  </button>
                  <button
                    className="btn small"
                    onClick={() => open('changeOrder', o, o.status === 'Pending' ? 'Preparing' : 'Delivered')}
                  >
                    {o.status === 'Pending' ? 'Nhận đơn' : 'Giao món'}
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
function NewOrder({ session, dish }) {
  const { products, active, write, wallet, member, staff, refresh } = useHub()
  const [sessionId, select] = useState(session?.id || (!staff && active[0]?.id) || '')
  const [cart, setCart] = useState(dish ? { [dish.id]: { quantity: 1, price: dish.price } } : {})
  const [retry, remember] = useState(null)
  const current = active.find((s) => s.id === sessionId)
  const items = products
    .filter((p) => cart[p.id]?.quantity > 0)
    .map((p) => ({
      productId: p.id,
      quantity: cart[p.id].quantity,
      expectedPrice: p.price,
    }))
  const total = items.reduce((t, i) => t + i.expectedPrice * i.quantity, 0)
  const changed =
    items.length !== Object.keys(cart).length ||
    products.some((p) => {
      const line = cart[p.id]
      return line && (line.price !== p.price || line.quantity > p.stock)
    })
  const insufficient = current && total + current.cost > wallet(current.memberId)
  function setQuantity(p, quantity) {
    const next = { ...cart }
    if (quantity) next[p.id] = { quantity, price: p.price }
    else delete next[p.id]
    setCart(next)
  }
  async function submit() {
    const payload = retry ?? { memberId: current.memberId, sessionId, items, requestId: crypto.randomUUID() }
    try {
      await write('orders', payload, (order) => 'Đã đặt món đến ' + order.computerId)
    } catch (err) {
      remember(!err.status || err.status >= 500 ? payload : null)
      refresh()
      throw err
    }
  }
  if (retry)
    return (
      <Modal title="Gọi món" action="Thử lại đơn" submit={submit}>
        <p>Chưa xác nhận kết quả đặt món. Thử lại sẽ dùng cùng đơn hàng.</p>
      </Modal>
    )
  if (!active.length)
    return (
      <Modal title="Gọi món">
        <Empty title="Chưa có phiên chơi" />
      </Modal>
    )
  return (
    <Modal
      wide
      title="Gọi món"
      action={'Đặt món · ' + money(total)}
      disabled={!current || current.pending || !total || insufficient || changed}
      submit={submit}
    >
      <Field label="Phiên chơi">
        <select required value={current?.id || ''} onChange={(e) => select(+e.target.value)}>
          <option value="">Chọn máy đang chơi</option>
          {active.map((s) => (
            <option key={s.id} value={s.id} disabled={s.pending}>
              {s.computerId} · {member(s.memberId)} · Ví {money(wallet(s.memberId))}
            </option>
          ))}
        </select>
      </Field>
      {!!sessionId && !current && <Notice>Phiên đã kết thúc. Hãy chọn lại phiên.</Notice>}
      {current?.pending && <Notice>Phiên đang được xử lý.</Notice>}
      {changed && (
        <Notice>
          Giá hoặc tồn kho đã đổi.{' '}
          <button type="button" className="link" onClick={() => setCart({})}>
            Chọn lại món
          </button>
        </Notice>
      )}
      <div>
        {products.map((p) => {
          const n = cart[p.id]?.quantity || 0
          return (
            <div key={p.id} className="dish-item">
              <Dish p={p} />
              <div className="grow">
                <b>{p.name}</b>
                <p>
                  {money(p.price)} <span className="stock">{p.stock ? 'Còn ' + p.stock : 'Hết món'}</span>
                </p>
              </div>
              <div className="counter">
                <button
                  aria-label={'Bớt ' + p.name}
                  className="icon"
                  type="button"
                  disabled={n === 0}
                  onClick={() => setQuantity(p, n - 1)}
                >
                  <Minus size={15} />
                </button>
                <b>{n}</b>
                <button
                  type="button"
                  aria-label={'Thêm ' + p.name}
                  className="icon"
                  disabled={n >= Math.min(p.stock, 10000)}
                  onClick={() => setQuantity(p, n + 1)}
                >
                  <Plus size={15} />
                </button>
              </div>
            </div>
          )
        })}
      </div>
      {insufficient && <Notice>Ví không đủ trả tiền món và tiền giờ.</Notice>}
    </Modal>
  )
}
function Categories() {
  const { categories, write, open } = useHub()
  return (
    <Modal title="Danh mục" action="Thêm danh mục" submit={(f) => write('categories', f, 'Đã tạo danh mục')}>
      {categories.map((c) => (
        <div key={c.id} className="info">
          <b>{c.name}</b>
          <div className="flex">
            <button
              type="button"
              className="icon"
              aria-label={'Đổi tên ' + c.name}
              onClick={() => open('category', c)}
            >
              <Pencil size={16} />
            </button>
            <button
              type="button"
              className="icon red"
              aria-label={'Xóa ' + c.name}
              onClick={() => open('deleteCategory', c)}
            >
              <Trash2 size={16} />
            </button>
          </div>
        </div>
      ))}
      <Field label="Danh mục mới">
        <input required name="name" maxLength={60} />
      </Field>
    </Modal>
  )
}
export function FoodDialogs() {
  const {
    modal: { type, item: p, extra },
    write,
    categories,
    destination,
  } = useHub()
  switch (type) {
    case 'categories':
      return <Categories />
    case 'category':
      return (
        <Modal
          title="Đổi tên danh mục"
          submit={(f) => write('categories/' + p.id, f, 'Đã đổi tên danh mục', 'PUT')}
        >
          <Field label="Tên danh mục">
            <input name="name" required defaultValue={p.name} />
          </Field>
        </Modal>
      )
    case 'deleteCategory':
      return (
        <Modal
          title="Xóa danh mục"
          danger
          action="Xóa"
          submit={() => write('categories/' + p.id, null, 'Đã xóa danh mục', 'DELETE')}
        >
          Xóa danh mục {p.name}?
        </Modal>
      )
    case 'order':
      return <NewOrder session={p} dish={extra} />
    case 'changeOrder':
      return (
        <Modal
          title={'Đơn hàng #' + p.id}
          action={
            extra === 'Cancelled'
              ? 'Hủy và hoàn tiền'
              : extra === 'Preparing'
                ? 'Nhận đơn'
                : 'Xác nhận đã giao'
          }
          danger={extra === 'Cancelled'}
          submit={() =>
            write(
              'orders/' + p.id + '/status',
              { status: extra },
              'Đơn #' + p.id + ' · ' + orderState[extra],
              'PATCH',
            )
          }
        >
          <Info label="Điểm giao">{destination(p)}</Info>
          {p.items.map((i, k) => (
            <Info key={k} label={i.quantity + ' × ' + i.name}>
              {money(i.price * i.quantity)}
            </Info>
          ))}
          {extra === 'Cancelled' && <p>Hoàn {money(p.total)} và nhập lại kho?</p>}
        </Modal>
      )
    case 'product':
      return (
        <Modal
          title={p ? 'Sửa món' : 'Thêm món'}
          submit={(f) =>
            write(
              'products' + (p ? '/' + p.id : ''),
              { ...f, price: +f.price, stock: +f.stock, expectedStock: p?.stock },
              'Đã lưu món',
              p ? 'PUT' : 'POST',
            )
          }
        >
          <Field label="Tên món">
            <input name="name" required maxLength={90} defaultValue={p?.name} />
          </Field>
          <Field label="Danh mục">
            <input list="cats" name="category" defaultValue={p?.category} required />
            <datalist id="cats">
              {categories.map((c) => (
                <option key={c.id}>{c.name}</option>
              ))}
            </datalist>
          </Field>
          <div className="form-grid">
            <Field label="Đơn giá (đ)">
              <input type="number" name="price" min={1} defaultValue={p?.price} required />
            </Field>
            <Field label="Tồn kho">
              <input type="number" min={0} name="stock" required defaultValue={p?.stock} />
            </Field>
          </div>
        </Modal>
      )
    case 'deleteProduct':
      return (
        <Modal
          title="Xóa món"
          danger
          action="Xóa món"
          submit={() => write('products/' + p.id, null, 'Đã xóa món', 'DELETE')}
        >
          Xóa {p.name} khỏi thực đơn?
        </Modal>
      )
    default:
      return null
  }
}
