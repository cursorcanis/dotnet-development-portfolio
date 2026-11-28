import { Routes } from '@angular/router';
import { authGuard, operationsGuard } from './core/guards';

// Every page is lazy-loaded into its own chunk.
export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login.page').then((m) => m.LoginPage), title: 'Sign in · ShipTrack' },
  { path: 'auth/callback', loadComponent: () => import('./pages/auth-callback.page').then((m) => m.AuthCallbackPage) },
  { path: 'track', loadComponent: () => import('./pages/track.page').then((m) => m.TrackPage), title: 'Track · ShipTrack' },
  { path: 'track/:trackingNumber', loadComponent: () => import('./pages/track.page').then((m) => m.TrackPage), title: 'Track · ShipTrack' },
  { path: 'status', loadComponent: () => import('./pages/status.page').then((m) => m.StatusPage), title: 'System status · ShipTrack' },
  { path: '', pathMatch: 'full', canActivate: [authGuard], loadComponent: () => import('./pages/dashboard.page').then((m) => m.DashboardPage), title: 'Dashboard · ShipTrack' },
  { path: 'orders/new', canActivate: [authGuard], loadComponent: () => import('./pages/new-order.page').then((m) => m.NewOrderPage), title: 'New shipment · ShipTrack' },
  { path: 'orders/:id', canActivate: [authGuard], loadComponent: () => import('./pages/order-detail.page').then((m) => m.OrderDetailPage), title: 'Shipment · ShipTrack' },
  { path: 'fleet', canActivate: [operationsGuard], loadComponent: () => import('./pages/fleet.page').then((m) => m.FleetPage), title: 'Fleet · ShipTrack' },
  { path: '**', redirectTo: '' },
];
