import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { ordersApi } from '../api/endpoints'
import { SERVICE_LEVELS, type Address, type OrderItem, type ServiceLevel } from '../api/types'
import { Card, fmt } from '../components/ui'
import { useDebounced } from '../hooks/useDebounced'

const emptyAddress: Address = { line1: '', city: '', postalCode: '', country: 'USA' }

function AddressFields({ legend, value, onChange }: { legend: string; value: Address; onChange: (a: Address) => void }) {
  const set = (k: keyof Address) => (e: React.ChangeEvent<HTMLInputElement>) => onChange({ ...value, [k]: e.target.value })
  return (
    <fieldset>
      <legend>{legend}</legend>
      <label>
        Street
        <input value={value.line1} onChange={set('line1')} required maxLength={200} />
      </label>
      <div className="row">
        <label>
          City
          <input value={value.city} onChange={set('city')} required maxLength={100} />
        </label>
        <label>
          Postal code
          <input value={value.postalCode} onChange={set('postalCode')} required maxLength={20} />
        </label>
        <label>
          Country
          <input value={value.country} onChange={set('country')} required maxLength={60} />
        </label>
      </div>
    </fieldset>
  )
}

export function NewOrderPage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [origin, setOrigin] = useState<Address>({ line1: '55 Trinity Ave SW', city: 'Atlanta', postalCode: '30303', country: 'USA' })
  const [destination, setDestination] = useState<Address>(emptyAddress)
  const [serviceLevel, setServiceLevel] = useState<ServiceLevel>('Standard')
  const [items, setItems] = useState<OrderItem[]>([{ description: '', quantity: 1, weightKg: 1 }])

  const totalWeight = items.reduce((sum, i) => sum + (Number(i.weightKg) || 0) * (Number(i.quantity) || 0), 0)
  const debouncedWeight = useDebounced(totalWeight, 250)
  const quote = useQuery({
    queryKey: ['quote', serviceLevel, debouncedWeight],
    queryFn: () => ordersApi.quote(serviceLevel, debouncedWeight),
    enabled: debouncedWeight > 0,
  })

  const create = useMutation({
    mutationFn: ordersApi.create,
    onSuccess: (order) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      navigate(`/orders/${order.id}`)
    },
  })

  const updateItem = (i: number, patch: Partial<OrderItem>) => setItems((list) => list.map((it, idx) => (idx === i ? { ...it, ...patch } : it)))

  function submit(e: FormEvent) {
    e.preventDefault()
    create.mutate({ origin, destination, serviceLevel, items })
  }

  const errors = create.error instanceof ApiError ? create.error.validationMessages : []

  return (
    <>
      <h1>Book a shipment</h1>
      <form className="grid-2" onSubmit={submit}>
        <Card title="Addresses">
          <div className="form">
            <AddressFields legend="Pick up from" value={origin} onChange={setOrigin} />
            <AddressFields legend="Deliver to" value={destination} onChange={setDestination} />
          </div>
        </Card>

        <div className="stack">
          <Card title="Parcel contents">
            <div className="form">
              {items.map((item, i) => (
                <div className="row item-row" key={i}>
                  <label className="grow">
                    Description
                    <input value={item.description} onChange={(e) => updateItem(i, { description: e.target.value })} required maxLength={200} />
                  </label>
                  <label>
                    Qty
                    <input type="number" min={1} max={1000} value={item.quantity} onChange={(e) => updateItem(i, { quantity: Number(e.target.value) })} />
                  </label>
                  <label>
                    kg each
                    <input type="number" min={0.01} step={0.01} max={1000} value={item.weightKg} onChange={(e) => updateItem(i, { weightKg: Number(e.target.value) })} />
                  </label>
                  {items.length > 1 && (
                    <button type="button" className="btn icon" aria-label="Remove item" onClick={() => setItems((l) => l.filter((_, idx) => idx !== i))}>
                      ✕
                    </button>
                  )}
                </div>
              ))}
              <button type="button" className="btn" onClick={() => setItems((l) => [...l, { description: '', quantity: 1, weightKg: 1 }])}>
                + Add item
              </button>
            </div>
          </Card>

          <Card title="Service & price">
            <div className="segmented" role="radiogroup" aria-label="Service level">
              {SERVICE_LEVELS.map((level) => (
                <label key={level} className={serviceLevel === level ? 'active' : ''}>
                  <input type="radio" name="serviceLevel" value={level} checked={serviceLevel === level} onChange={() => setServiceLevel(level)} />
                  {level}
                </label>
              ))}
            </div>
            <div className="quote">
              <span>{totalWeight.toFixed(2)} kg total</span>
              <strong>{quote.data ? fmt.money(quote.data.price) : '—'}</strong>
              {quote.data && <span className="muted">~{quote.data.estimatedTransitDays} day(s) in transit</span>}
            </div>
            {errors.map((m) => (
              <p className="error" key={m}>
                {m}
              </p>
            ))}
            {create.error && !errors.length && <p className="error">{create.error.message}</p>}
            <button className="btn primary wide" disabled={create.isPending}>
              {create.isPending ? 'Booking…' : 'Book shipment'}
            </button>
          </Card>
        </div>
      </form>
    </>
  )
}
