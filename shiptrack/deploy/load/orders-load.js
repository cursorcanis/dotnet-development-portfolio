// k6 load test for the read path (cached) and write path (SQL + outbox) through the gateway.
//   docker run --rm -i --network host grafana/k6 run - < deploy/load/orders-load.js
//   (or: k6 run deploy/load/orders-load.js)
// Compare p95 with Redis on vs. off (remove ConnectionStrings__Redis from the orders service) to show the cache's effect.
import http from 'k6/http'
import { check, group, sleep } from 'k6'

const BASE = __ENV.BASE_URL || 'http://localhost:8080'
const PASSWORD = __ENV.DEMO_PASSWORD || 'Passw0rd!'

export const options = {
  scenarios: {
    browse: { executor: 'ramping-vus', startVUs: 1, stages: [{ duration: '20s', target: 20 }, { duration: '40s', target: 20 }, { duration: '10s', target: 0 }], exec: 'browse' },
    book: { executor: 'constant-arrival-rate', rate: 2, timeUnit: '1s', duration: '60s', preAllocatedVUs: 5, exec: 'book' },
  },
  thresholds: {
    'http_req_failed{scenario:browse}': ['rate<0.01'],
    'http_req_duration{scenario:browse}': ['p(95)<300'],
    'http_req_duration{scenario:book}': ['p(95)<800'],
  },
}

function login(email) {
  const res = http.post(`${BASE}/api/auth/login`, JSON.stringify({ email, password: PASSWORD }), { headers: { 'Content-Type': 'application/json' } })
  check(res, { 'login 200': (r) => r.status === 200 })
  return { headers: { Authorization: `Bearer ${res.json('accessToken')}`, 'Content-Type': 'application/json' } }
}

export function setup() {
  // Gateway rate limiting would throttle the test; log in once per role and share tokens.
  return { dispatcher: login('dispatcher@shiptrack.local'), customer: login('customer@shiptrack.local') }
}

export function browse(auth) {
  group('dashboard', () => {
    const list = http.get(`${BASE}/api/orders?page=1&pageSize=10`, auth.dispatcher)
    check(list, { 'list 200': (r) => r.status === 200 })
    http.get(`${BASE}/api/orders/stats`, auth.dispatcher)
    const first = list.json('items.0.id')
    if (first) http.get(`${BASE}/api/orders/${first}`, auth.dispatcher)
  })
  sleep(1)
}

export function book(auth) {
  const body = {
    origin: { line1: '55 Trinity Ave SW', city: 'Atlanta', postalCode: '30303', country: 'USA' },
    destination: { line1: '233 S Wacker Dr', city: 'Chicago', postalCode: '60606', country: 'USA' },
    serviceLevel: 'Express',
    items: [{ description: 'Load test parcel', quantity: 1, weightKg: 1.2 }],
  }
  const res = http.post(`${BASE}/api/orders`, JSON.stringify(body), auth.customer)
  check(res, { 'create 201': (r) => r.status === 201 })
}
