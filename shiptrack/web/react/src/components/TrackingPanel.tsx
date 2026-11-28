import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { trackingApi } from '../api/endpoints'
import type { ShipmentView } from '../api/types'
import { useTrackingHub } from '../hooks/useTrackingHub'
import { ShipmentMap } from './ShipmentMap'
import { Card, ErrorNote, fmt, Spinner, StatusBadge } from './ui'

const RISK_CLASS = { Low: 'ok', Medium: 'warn', High: 'bad' } as const

/** Map, progress, weather and timeline for one shipment, kept live via SignalR. */
export function TrackingPanel({ trackingNumber }: { trackingNumber: string }) {
  const queryClient = useQueryClient()
  const key = ['tracking', trackingNumber]

  const shipment = useQuery({
    queryKey: key,
    queryFn: () => trackingApi.get(trackingNumber),
    // The tracking document is created asynchronously from the OrderCreated event: retry 404s briefly.
    retry: (count, err) => err instanceof ApiError && err.status === 404 && count < 5,
    retryDelay: 1500,
  })

  const weather = useQuery({
    queryKey: ['weather', trackingNumber],
    queryFn: () => trackingApi.refreshWeather(trackingNumber),
    enabled: shipment.isSuccess,
    staleTime: 10 * 60_000,
    retry: false,
  })

  const hub = useTrackingHub({
    trackingNumber,
    onPosition: (u) =>
      queryClient.setQueryData<ShipmentView>(key, (s) =>
        s ? { ...s, currentPosition: { latitude: u.latitude, longitude: u.longitude }, progressPercent: u.progressPercent } : s,
      ),
    onStatus: (u) =>
      queryClient.setQueryData<ShipmentView>(key, (s) =>
        s ? { ...s, status: u.status, events: [{ status: u.status, description: u.description, point: null, at: u.at }, ...s.events] } : s,
      ),
  })

  if (shipment.isPending) return <Spinner label="Locating shipment…" />
  if (shipment.error) {
    return <ErrorNote error={shipment.error instanceof ApiError && shipment.error.status === 404 ? new Error('No shipment found with that tracking number.') : shipment.error} />
  }

  const s = shipment.data
  const w = weather.data ?? s.destinationWeather

  return (
    <div className="stack">
      <Card
        title={
          <>
            <code>{s.trackingNumber}</code> <StatusBadge status={s.status} />
          </>
        }
        actions={<span className={`live live-${hub}`}>{hub === 'live' ? '● Live' : hub}</span>}
      >
        <ShipmentMap
          shipments={[{ trackingNumber: s.trackingNumber, status: s.status, origin: s.origin.point, destination: s.destination.point, current: s.currentPosition }]}
        />
        <div className="progress" aria-label="Route progress">
          <div className="progress-bar" style={{ width: `${s.progressPercent}%` }} />
        </div>
        <div className="route-meta">
          <span>
            <strong>From</strong> {s.origin.address}
          </span>
          <span>
            <strong>To</strong> {s.destination.address}
          </span>
          <span>
            {Math.round(s.progressPercent)}% of {s.distanceKm.toLocaleString()} km
          </span>
        </div>
      </Card>

      <div className="grid-2">
        <Card title="Destination weather">
          {w ? (
            <div className="weather">
              <span className="weather-temp">{Math.round(w.temperatureC)}°C</span>
              <span>{w.summary}</span>
              <span className="muted">
                Wind {Math.round(w.windKph)} km/h · Rain {w.precipitationMm} mm
              </span>
              <span className={`pill ${RISK_CLASS[w.delayRisk]}`}>Delay risk: {w.delayRisk}</span>
              <small className="muted">Open-Meteo · {fmt.date(w.fetchedAt)}</small>
            </div>
          ) : (
            <p className="muted">{weather.isFetching ? 'Fetching forecast…' : 'Weather provider unavailable.'}</p>
          )}
        </Card>

        <Card title="Timeline">
          <ol className="timeline">
            {s.events.map((e, i) => (
              <li key={`${e.at}-${i}`}>
                <StatusBadge status={e.status} />
                <span>{e.description}</span>
                <time className="muted">{fmt.date(e.at)}</time>
              </li>
            ))}
          </ol>
        </Card>
      </div>
    </div>
  )
}
