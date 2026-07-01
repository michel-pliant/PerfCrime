// PerfCrime — k6 load-voorbeeld (optioneel alternatief voor de C# load generator).
//
// Installeren:  https://k6.io/docs/get-started/installation/
//   winget install k6                     # Windows
//   brew install k6                       # macOS
//
// Draaien (kies je verdachte via de BASE/PATH env vars):
//   k6 run k6/load.js
//   $env:PATH_="/suspects/cpu"; k6 run k6/load.js          # PowerShell
//   PATH_=/suspects/threadpool k6 run k6/load.js           # bash
//
// Draai dotnet-counters ernaast om het patroon per verdachte te zien.

import http from 'k6/http';
import { check } from 'k6';

const BASE = __ENV.BASE || 'http://localhost:5080';
const PATH_ = __ENV.PATH_ || '/suspects/threadpool';

export const options = {
  scenarios: {
    steady_load: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 50),
      duration: __ENV.DURATION || '30s',
    },
  },
  thresholds: {
    // Puur informatief — we willen het probleem juist zien, niet afkeuren.
    http_req_duration: ['p(95)<10000'],
  },
};

export default function () {
  const res = http.get(`${BASE}${PATH_}`);
  check(res, { 'status 200': (r) => r.status === 200 });
}
