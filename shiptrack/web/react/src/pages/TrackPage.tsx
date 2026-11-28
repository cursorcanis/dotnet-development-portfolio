import { useState, type FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router'
import { TrackingPanel } from '../components/TrackingPanel'
import { Card } from '../components/ui'

/** Public tracking lookup: no sign-in needed, just like a courier website. */
export function TrackPage() {
  const { trackingNumber } = useParams()
  const navigate = useNavigate()
  const [value, setValue] = useState(trackingNumber ?? '')

  function submit(e: FormEvent) {
    e.preventDefault()
    const tn = value.trim().toUpperCase()
    if (tn) navigate(`/track/${tn}`)
  }

  return (
    <>
      <h1>Track a shipment</h1>
      <Card>
        <form className="search-bar" onSubmit={submit}>
          <input
            aria-label="Tracking number"
            placeholder="e.g. ST2611284K7QZP2M"
            value={value}
            onChange={(e) => setValue(e.target.value)}
            pattern="[A-Za-z0-9]{16}"
            title="16 characters, starting with ST"
          />
          <button className="btn primary">Track</button>
        </form>
      </Card>
      {trackingNumber && <TrackingPanel key={trackingNumber} trackingNumber={trackingNumber.toUpperCase()} />}
    </>
  )
}
