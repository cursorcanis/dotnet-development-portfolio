import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { PositionUpdate, StatusUpdate } from './api.types';
import { SessionService } from './session.service';

export type HubState = 'connecting' | 'live' | 'reconnecting' | 'offline';

export interface HubSubscription {
  state: ReturnType<typeof signal<HubState>>;
  stop: () => void;
}

/** Thin wrapper over the SignalR client; each caller gets its own connection tied to its lifetime. */
@Injectable({ providedIn: 'root' })
export class TrackingHubService {
  private readonly session = inject(SessionService);

  connect(
    target: { trackingNumber: string } | { fleet: true },
    handlers: { position?: (u: PositionUpdate) => void; status?: (u: StatusUpdate) => void },
    destroyRef: DestroyRef,
  ): HubSubscription {
    const state = signal<HubState>('connecting');
    const connection: HubConnection = new HubConnectionBuilder()
      .withUrl('/hubs/tracking', { accessTokenFactory: () => this.session.session()?.accessToken ?? '' })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    const subscribe = () =>
      'fleet' in target ? connection.invoke('FollowFleet') : connection.invoke('Follow', target.trackingNumber);

    connection.on('PositionUpdated', (u: PositionUpdate) => handlers.position?.(u));
    connection.on('StatusChanged', (u: StatusUpdate) => handlers.status?.(u));
    connection.onreconnecting(() => state.set('reconnecting'));
    connection.onreconnected(() => {
      state.set('live');
      void subscribe();
    });
    connection.onclose(() => state.set('offline'));

    connection
      .start()
      .then(subscribe)
      .then(() => state.set('live'))
      .catch(() => state.set('offline'));

    const stop = () => {
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop();
    };
    destroyRef.onDestroy(stop);
    return { state, stop };
  }
}
