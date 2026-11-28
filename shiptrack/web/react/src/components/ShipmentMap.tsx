import { Fragment, useEffect } from 'react'
import { CircleMarker, MapContainer, Polyline, TileLayer, Tooltip, useMap } from 'react-leaflet'
import type { LatLngBoundsExpression, LatLngTuple } from 'leaflet'
import 'leaflet/dist/leaflet.css'
import type { GeoPoint, ShipmentStatus } from '../api/types'

export interface MapShipment {
  trackingNumber: string
  status: ShipmentStatus
  origin: GeoPoint
  destination: GeoPoint
  current: GeoPoint | null
}

const toTuple = (p: GeoPoint): LatLngTuple => [p.latitude, p.longitude]

function FitBounds({ bounds }: { bounds: LatLngBoundsExpression | null }) {
  const map = useMap()
  const key = JSON.stringify(bounds)
  useEffect(() => {
    if (bounds) map.fitBounds(bounds, { padding: [32, 32], maxZoom: 10 })
    // Only refit when the set of points changes, not on every live position update.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, map])
  return null
}

/** OpenStreetMap tiles + circle markers (no image assets, so no bundler icon issues). */
export function ShipmentMap({ shipments, height = 360 }: { shipments: MapShipment[]; height?: number }) {
  const routePoints = shipments.flatMap((s) => [toTuple(s.origin), toTuple(s.destination)])
  const bounds = routePoints.length ? (routePoints as LatLngBoundsExpression) : null

  return (
    <div className="map" style={{ height }}>
      <MapContainer center={[39.5, -98.35]} zoom={4} scrollWheelZoom={false} style={{ height: '100%' }}>
        <TileLayer
          attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
          url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
        />
        <FitBounds bounds={bounds} />
        {shipments.map((s) => (
          <Fragment key={s.trackingNumber}>
            <Polyline positions={[toTuple(s.origin), toTuple(s.destination)]} pathOptions={{ color: '#64748b', dashArray: '6 8', weight: 2 }} />
            <CircleMarker center={toTuple(s.origin)} radius={6} pathOptions={{ color: '#0f4c81', fillOpacity: 1 }}>
              <Tooltip>Origin</Tooltip>
            </CircleMarker>
            <CircleMarker center={toTuple(s.destination)} radius={6} pathOptions={{ color: '#16a34a', fillOpacity: 1 }}>
              <Tooltip>Destination</Tooltip>
            </CircleMarker>
            {s.current && (
              <CircleMarker center={toTuple(s.current)} radius={9} pathOptions={{ color: '#f97316', fillColor: '#f97316', fillOpacity: 0.9 }}>
                <Tooltip permanent={shipments.length === 1} direction="top">
                  {s.trackingNumber}
                </Tooltip>
              </CircleMarker>
            )}
          </Fragment>
        ))}
      </MapContainer>
    </div>
  )
}
