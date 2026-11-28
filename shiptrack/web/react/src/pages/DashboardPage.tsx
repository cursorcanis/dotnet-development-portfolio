import { useState } from 'react'
import { Link } from 'react-router'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ordersApi } from '../api/endpoints'
import { SHIPMENT_STATUSES, type ShipmentStatus } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Card, ErrorNote, fmt, Spinner, StatusBadge, statusLabel } from '../components/ui'
import { useDebounced } from '../hooks/useDebounced'

export function DashboardPage() {
  const { session, isOperations } = useAuth()
  const [status, setStatus] = useState<ShipmentStatus | ''>('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const debouncedSearch = useDebounced(search, 300)

  const stats = useQuery({ queryKey: ['orders', 'stats'], queryFn: ordersApi.stats, refetchInterval: 15_000 })
  const orders = useQuery({
    queryKey: ['orders', 'list', status, debouncedSearch, page],
    queryFn: () => ordersApi.list({ status: status || undefined, search: debouncedSearch || undefined, page, pageSize: 10 }),
    placeholderData: keepPreviousData,
    refetchInterval: 15_000,
  })

  return (
    <>
      <div className="page-header">
        <div>
          <h1>Welcome back, {session?.user.displayName}</h1>
          <p className="muted">{isOperations ? 'Operations view: every shipment in the network.' : 'Your shipments at a glance.'}</p>
        </div>
        <Link to="/orders/new" className="btn primary">
          + New shipment
        </Link>
      </div>

      <div className="stats">
        <div className="stat">
          <span className="stat-value">{stats.data?.total ?? '–'}</span>
          <span className="stat-label">Total orders</span>
        </div>
        {(['InTransit', 'OutForDelivery', 'Delivered'] as const).map((s) => (
          <div className="stat" key={s}>
            <span className="stat-value">{stats.data?.byStatus[s] ?? '–'}</span>
            <span className="stat-label">{statusLabel(s)}</span>
          </div>
        ))}
        <div className="stat">
          <span className="stat-value">{stats.data ? fmt.money(stats.data.revenue) : '–'}</span>
          <span className="stat-label">{isOperations ? 'Revenue' : 'Spent'}</span>
        </div>
      </div>

      <Card
        title="Shipments"
        actions={
          <div className="filters">
            <input
              type="search"
              placeholder="Search tracking #, name, city"
              aria-label="Search shipments"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setPage(1)
              }}
            />
            <select
              aria-label="Filter by status"
              value={status}
              onChange={(e) => {
                setStatus(e.target.value as ShipmentStatus | '')
                setPage(1)
              }}
            >
              <option value="">All statuses</option>
              {SHIPMENT_STATUSES.map((s) => (
                <option key={s} value={s}>
                  {statusLabel(s)}
                </option>
              ))}
            </select>
          </div>
        }
      >
        <ErrorNote error={orders.error} />
        {orders.isPending ? (
          <Spinner />
        ) : orders.data && orders.data.items.length === 0 ? (
          <p className="empty">
            No shipments yet. <Link to="/orders/new">Book your first one →</Link>
          </p>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Tracking #</th>
                  {isOperations && <th>Customer</th>}
                  <th>Route</th>
                  <th>Service</th>
                  <th>Status</th>
                  <th className="num">Price</th>
                  <th>Booked</th>
                </tr>
              </thead>
              <tbody>
                {orders.data?.items.map((o) => (
                  <tr key={o.id}>
                    <td data-label="Tracking #">
                      <Link to={`/orders/${o.id}`}>
                        <code>{o.trackingNumber}</code>
                      </Link>
                    </td>
                    {isOperations && <td data-label="Customer">{o.customerName}</td>}
                    <td data-label="Route">
                      {o.originCity} → {o.destinationCity}
                    </td>
                    <td data-label="Service">{o.serviceLevel}</td>
                    <td data-label="Status">
                      <StatusBadge status={o.status} />
                    </td>
                    <td data-label="Price" className="num">
                      {fmt.money(o.price)}
                    </td>
                    <td data-label="Booked">{fmt.date(o.createdAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {orders.data && orders.data.totalPages > 1 && (
          <div className="pager">
            <button className="btn" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
              ← Prev
            </button>
            <span>
              Page {orders.data.page} of {orders.data.totalPages} · {orders.data.totalCount} total
            </span>
            <button className="btn" disabled={page >= orders.data.totalPages} onClick={() => setPage((p) => p + 1)}>
              Next →
            </button>
          </div>
        )}
      </Card>
    </>
  )
}
