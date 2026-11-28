import type { ReactNode } from 'react'
import type { ShipmentStatus } from '../api/types'

const STATUS_LABEL: Record<ShipmentStatus, string> = {
  Pending: 'Pending',
  PickedUp: 'Picked up',
  InTransit: 'In transit',
  OutForDelivery: 'Out for delivery',
  Delivered: 'Delivered',
  Cancelled: 'Cancelled',
}

// eslint-disable-next-line react-refresh/only-export-components
export const statusLabel = (s: ShipmentStatus) => STATUS_LABEL[s] ?? s

export function StatusBadge({ status }: { status: ShipmentStatus }) {
  return <span className={`badge badge-${status.toLowerCase()}`}>{statusLabel(status)}</span>
}

export function Card({ title, actions, children }: { title?: ReactNode; actions?: ReactNode; children: ReactNode }) {
  return (
    <section className="card">
      {(title || actions) && (
        <header className="card-header">
          {title && <h2>{title}</h2>}
          {actions && <div className="card-actions">{actions}</div>}
        </header>
      )}
      {children}
    </section>
  )
}

export function Spinner({ label = 'Loading…' }: { label?: string }) {
  return (
    <div className="spinner" role="status" aria-live="polite">
      <span className="spinner-dot" aria-hidden /> {label}
    </div>
  )
}

export function ErrorNote({ error }: { error: unknown }) {
  if (!error) return null
  const message = error instanceof Error ? error.message : String(error)
  return (
    <p className="error" role="alert">
      {message}
    </p>
  )
}

const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
const dateTime = new Intl.DateTimeFormat('en-US', { dateStyle: 'medium', timeStyle: 'short' })

// eslint-disable-next-line react-refresh/only-export-components
export const fmt = {
  money: (n: number) => money.format(n),
  date: (iso: string) => dateTime.format(new Date(iso)),
}
