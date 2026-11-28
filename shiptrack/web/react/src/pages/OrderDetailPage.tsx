import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { ordersApi } from '../api/endpoints'
import type { ShipmentStatus } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { TrackingPanel } from '../components/TrackingPanel'
import { Card, ErrorNote, fmt, Spinner, StatusBadge, statusLabel } from '../components/ui'

export function OrderDetailPage() {
  const { id = '' } = useParams()
  const { isOperations } = useAuth()
  const queryClient = useQueryClient()
  const [note, setNote] = useState('')

  const order = useQuery({ queryKey: ['orders', id], queryFn: () => ordersApi.get(id) })

  const onDone = () => {
    setNote('')
    void queryClient.invalidateQueries({ queryKey: ['orders'] })
    void queryClient.invalidateQueries({ queryKey: ['tracking'] })
  }
  const advance = useMutation({
    mutationFn: (status: ShipmentStatus) => ordersApi.updateStatus(id, status, note || undefined, order.data!.eTag),
    onSuccess: onDone,
    // On 409 (stale ETag) pull the latest version so the next click uses a fresh ETag.
    onError: () => void queryClient.invalidateQueries({ queryKey: ['orders', id] }),
  })
  const cancel = useMutation({ mutationFn: () => ordersApi.cancel(id), onSuccess: onDone })

  if (order.isPending) return <Spinner />
  if (order.error) return <ErrorNote error={order.error} />
  const o = order.data
  const actionError = advance.error ?? cancel.error

  return (
    <>
      <div className="page-header">
        <div>
          <Link to="/" className="muted">
            ← Back to dashboard
          </Link>
          <h1>
            Shipment <code>{o.trackingNumber}</code>
          </h1>
        </div>
        <StatusBadge status={o.status} />
      </div>

      <div className="grid-2 wide-left">
        <TrackingPanel trackingNumber={o.trackingNumber} />

        <div className="stack">
          <Card title="Order">
            <dl className="details">
              <dt>Customer</dt>
              <dd>
                {o.customerName} <span className="muted">{o.customerEmail}</span>
              </dd>
              <dt>Service</dt>
              <dd>{o.serviceLevel}</dd>
              <dt>Weight</dt>
              <dd>{o.totalWeightKg} kg</dd>
              <dt>Price</dt>
              <dd>{fmt.money(o.price)}</dd>
              <dt>Booked</dt>
              <dd>{fmt.date(o.createdAt)}</dd>
            </dl>
            <ul className="items">
              {o.items.map((i, idx) => (
                <li key={idx}>
                  {i.quantity} × {i.description} <span className="muted">({i.weightKg} kg)</span>
                </li>
              ))}
            </ul>
          </Card>

          {isOperations && o.allowedNextStatuses.length > 0 && (
            <Card title="Dispatcher actions">
              <label className="form">
                Note (optional)
                <input value={note} onChange={(e) => setNote(e.target.value)} maxLength={500} placeholder="e.g. Left with reception" />
              </label>
              <div className="actions">
                {o.allowedNextStatuses.map((s) => (
                  <button
                    key={s}
                    className={s === 'Cancelled' ? 'btn danger' : 'btn primary'}
                    disabled={advance.isPending}
                    onClick={() => advance.mutate(s)}
                  >
                    Mark {statusLabel(s)}
                  </button>
                ))}
              </div>
            </Card>
          )}

          {!isOperations && o.status === 'Pending' && (
            <Card title="Changed your mind?">
              <button className="btn danger" disabled={cancel.isPending} onClick={() => cancel.mutate()}>
                Cancel shipment
              </button>
            </Card>
          )}

          {actionError && (
            <p className="error" role="alert">
              {actionError instanceof ApiError && actionError.status === 409
                ? 'Someone else updated this order. Reloaded the latest version — please try again.'
                : actionError.message}
            </p>
          )}

          <Card title="Status history">
            <ol className="timeline">
              {[...o.history].reverse().map((h, i) => (
                <li key={i}>
                  <StatusBadge status={h.status} />
                  <span>{h.note}</span>
                  <time className="muted">{fmt.date(h.at)}</time>
                </li>
              ))}
            </ol>
          </Card>
        </div>
      </div>
    </>
  )
}
