import { useQuery } from '@tanstack/react-query'
import { statusApi } from '../api/endpoints'
import { Card, ErrorNote, fmt, Spinner } from '../components/ui'

const CLASS: Record<string, string> = { Healthy: 'ok', Degraded: 'warn' }

/** Aggregated /health/ready of every microservice, via the gateway's /api/status endpoint. */
export function StatusPage() {
  const status = useQuery({ queryKey: ['status'], queryFn: statusApi.get, refetchInterval: 10_000 })

  if (status.isPending) return <Spinner />
  if (status.error) return <ErrorNote error={new Error('Gateway unreachable — is the stack running? (docker compose up)')} />

  const r = status.data
  return (
    <>
      <div className="page-header">
        <h1>System status</h1>
        <span className={`pill ${CLASS[r.status] ?? 'bad'}`}>{r.status}</span>
      </div>
      <p className="muted">Checked {fmt.date(r.checkedAt)} · refreshes every 10 s · full traces at http://localhost:18888</p>
      <div className="status-grid">
        {r.services.map((s) => (
          <Card
            key={s.name}
            title={s.name}
            actions={<span className={`pill ${CLASS[s.status] ?? 'bad'}`}>{s.status}</span>}
          >
            <p className="muted">{s.durationMs.toFixed(0)} ms</p>
            <ul className="checks">
              {s.details?.checks?.map((c) => (
                <li key={c.name}>
                  <span className={`dot ${CLASS[c.status] ?? 'bad'}`} aria-hidden /> {c.name}
                  <span className="muted"> · {c.durationMs.toFixed(0)} ms</span>
                  {c.error && <div className="error small">{c.error}</div>}
                </li>
              ))}
            </ul>
          </Card>
        ))}
      </div>
    </>
  )
}
