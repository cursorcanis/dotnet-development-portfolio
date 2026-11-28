# ShipTrack · React client

React 19 + Vite version of the ShipTrack UI. It has the same features, API contract and styles as `../angular`. See the [project README](../../README.md).

```powershell
npm install
npm run dev        # http://localhost:5173, proxies /api and /hubs to the gateway on :8080
npm test
npm run build
```

Highlights: TanStack Query for server state (polling, retries, cache updates from SignalR pushes), a typed `fetch` client with de-duplicated token refresh, React Router 8 nested and protected routes, react-leaflet maps, and Vitest + Testing Library tests.
