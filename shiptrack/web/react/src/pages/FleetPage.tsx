import { Link } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { trackingApi } from '../api/endpoints'
import type { ShipmentView } from '../api/types'
import { useTrackingHub } from '../hooks/useTrackingHub'
import { ShipmentMap } from '../components/ShipmentMap'
import { Card, ErrorNote, Spinner, StatusBadge } from '../components/ui'

/** Dispatcher view of every active shipment, updated live over SignalR. */
export function FleetPage() {
  const queryClient = useQueryClient()
  const fleet = useQuery({ queryKey: ['tracking', 'fleet'], queryFn: trackingApi.active, refetchInterval: 60_000 })

  const hub = useTrackingHub({
    fleet: true,
    onPosition: (u) =>
      queryClient.setQueryData<ShipmentView[]>(['tracking', 'fleet'], (list) =>
        list?.map((s) =>
          s.trackingNumber === u.trackingNumber
            ? { ...s, currentPosition: { latitude: u.latitude, longitude: u.longitude }, progressPercent: u.progressPercent }
            : s,
        ),
      ),
    onStatus: (u) => {
      if (u.status === 'Delivered' || u.status === 'Cancelled') void fleet.refetch()
      else
        queryClient.setQueryData<ShipmentView[]>(['tracking', 'fleet'], (list) =>
          list?.map((s) => (s.trackingNumber === u.trackingNumber ? { ...s, status: u.status } : s)),
        )
    },
  })

  if (fleet.isPending) return <Spinner />
  if (fleet.error) return <ErrorNote error={fleet.error} />

  return (
    <>
      <h1>Fleet map</h1>
      <Card title={`${fleet.data.length} active shipments`} actions={<span className={`live live-${hub}`}>{hub === 'live' ? '● Live' : hub}</span>}>
        <ShipmentMap
          height={480}
          shipments={fleet.data.map((s) => ({
            trackingNumber: s.trackingNumber,
            status: s.status,
            origin: s.origin.point,
            destination: s.destination.point,
            current: s.currentPosition,
          }))}
        />
      </Card>
      <Card title="Active shipments">
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Tracking #</th>
                <th>Status</th>
                <th>Destination</th>
                <th className="num">Progress</th>
              </tr>
            </thead>
            <tbody>
              {fleet.data.map((s) => (
                <tr key={s.trackingNumber}>
                  <td data-label="Tracking #">
                    <Link to={`/track/${s.trackingNumber}`}>
                      <code>{s.trackingNumber}</code>
                    </Link>
                  </td>
                  <td data-label="Status">
                    <StatusBadge status={s.status} />
                  </td>
                  <td data-label="Destination">{s.destination.address}</td>
                  <td data-label="Progress" className="num">
                    {Math.round(s.progressPercent)}%
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </>
  )
}
