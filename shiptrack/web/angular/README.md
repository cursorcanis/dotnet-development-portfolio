# ShipTrack · Angular client

Angular 21 version of the ShipTrack UI. It has the same features, API contract and styles as `../react`. See the [project README](../../README.md).

```powershell
npm install
npx ng serve          # http://localhost:4200, proxies /api and /hubs to the gateway on :8080
npx ng test --watch=false
npx ng build --configuration production
```

Highlights: standalone components, signals and `linkedSignal`, a functional `HttpInterceptorFn` that does token refresh, `CanActivateFn` guards, reactive forms with `FormArray`, lazy-loaded routes, route params bound as component inputs, and SignalR live tracking.

> Built with Angular 21 because Angular 22 requires Node ≥ 24.15. Upgrade with `npx ng update @angular/core@22 @angular/cli@22` once Node is updated.
