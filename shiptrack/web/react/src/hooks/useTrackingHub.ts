import { useEffect, useRef, useState } from 'react'
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { getSession } from '../api/client'
import type { PositionUpdate, StatusUpdate } from '../api/types'

export type HubState = 'connecting' | 'live' | 'reconnecting' | 'offline'

interface Options {
  /** Follow one shipment (public). */
  trackingNumber?: string
  /** Follow every active shipment (Dispatcher/Admin only). */
  fleet?: boolean
  onPosition?: (u: PositionUpdate) => void
  onStatus?: (u: StatusUpdate) => void
}

/** Subscribes to live tracking pushes over SignalR (WebSockets through the YARP gateway). */
export function useTrackingHub({ trackingNumber, fleet, onPosition, onStatus }: Options): HubState {
  const [state, setState] = useState<HubState>('connecting')
  // Refs let callers pass inline callbacks without reconnecting on every render.
  const positionRef = useRef(onPosition)
  const statusRef = useRef(onStatus)
  useEffect(() => {
    positionRef.current = onPosition
    statusRef.current = onStatus
  })

  useEffect(() => {
    if (!trackingNumber && !fleet) return

    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/tracking', { accessTokenFactory: () => getSession()?.accessToken ?? '' })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()

    const subscribe = () =>
      fleet ? connection.invoke('FollowFleet') : connection.invoke('Follow', trackingNumber)

    connection.on('PositionUpdated', (u: PositionUpdate) => positionRef.current?.(u))
    connection.on('StatusChanged', (u: StatusUpdate) => statusRef.current?.(u))
    connection.onreconnecting(() => setState('reconnecting'))
    connection.onreconnected(() => {
      setState('live')
      void subscribe()
    })
    connection.onclose(() => setState('offline'))

    let cancelled = false
    connection
      .start()
      .then(() => (cancelled ? undefined : subscribe()))
      .then(() => !cancelled && setState('live'))
      .catch(() => !cancelled && setState('offline'))

    return () => {
      cancelled = true
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop()
    }
  }, [trackingNumber, fleet])

  return state
}
