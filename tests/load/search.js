import http from 'k6/http';
import { check, sleep } from 'k6';

const baseUrl = (__ENV.BASE_URL || 'http://localhost:5067').replace(/\/$/, '');
const query = __ENV.SEARCH_QUERY || 'зручний товар для дому';
const topK = Number(__ENV.TOP_K || 10);
const vus = Number(__ENV.VUS || 5);
const duration = __ENV.DURATION || '1m';
const pauseSeconds = Number(__ENV.PAUSE_SECONDS || 0.1);

export const options = {
  scenarios: {
    semantic: { executor: 'constant-vus', exec: 'semanticSearch', vus, duration },
    bm25: { executor: 'constant-vus', exec: 'bm25Search', vus, duration },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{engine:semantic}': ['p(95)<2000'],
    'http_req_duration{engine:bm25}': ['p(95)<2000'],
  },
};

export function semanticSearch() {
  search('semantic');
}

export function bm25Search() {
  search('bm25');
}

function search(engine) {
  const url = `${baseUrl}/api/search?query=${encodeURIComponent(query)}&engine=${engine}&topK=${topK}`;
  const response = http.get(url, { tags: { engine } });
  let isArray = false;
  try {
    isArray = Array.isArray(response.json());
  } catch (_) {
    isArray = false;
  }
  check(response, {
    [`${engine}: HTTP 200`]: (r) => r.status === 200,
    [`${engine}: JSON array response`]: () => isArray,
  });
  sleep(pauseSeconds);
}
