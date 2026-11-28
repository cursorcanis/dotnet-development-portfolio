# 0004 – Two frontends sharing one API contract

**Status:** Accepted

## Context
.NET teams commonly pair with either Angular or React. The portfolio should show both, without the API drifting toward either client.

## Decision
- Build **feature-identical** React and Angular clients against the same gateway, with the same TypeScript API types (`api.types.ts` mirrors the C# DTOs) and the same CSS design tokens.
- Each client uses its own framework's idioms:

| Concern | React | Angular |
|---|---|---|
| Server state | TanStack Query (cache, polling, retries) | Signals + RxJS (`switchMap`, `debounceTime`) |
| Auth header + refresh | `fetch` wrapper with de-duplicated refresh | Functional `HttpInterceptorFn` with `shareReplay` |
| Route protection | `<RequireAuth>` wrapper route | `CanActivateFn` guards |
| Forms | Controlled inputs | Reactive forms (`FormArray` for line items) |
| Live updates | `useTrackingHub` hook | `TrackingHubService` tied to `DestroyRef` |
| Maps | `react-leaflet` | Leaflet used directly, redrawn by an `effect` |
| Code splitting | Vite | Lazy `loadComponent` routes |

- Both are served by nginx, which proxies `/api` and `/hubs` to the gateway. In containers the browser therefore sees a single origin and needs no CORS.

## Consequences
- **Good:** the two clients can be compared side by side, and the API is proven framework-agnostic.
- **Trade-off:** each feature has to be built twice. In a real product you'd pick one.
