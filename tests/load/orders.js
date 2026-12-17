import http from 'k6/http';
import { check } from 'k6';

const baseUrl = (__ENV.BASE_URL || 'http://localhost:5067').replace(/\/$/, '');
const productId = __ENV.PRODUCT_ID;
const quantity = Number(__ENV.QUANTITY || 1);
const vus = Number(__ENV.VUS || 1);
const iterations = Number(__ENV.ITERATIONS || 1);

if (!productId) {
  throw new Error('Set PRODUCT_ID to an in-stock product GUID before running the order load test.');
}

export const options = {
  scenarios: {
    order_flow: {
      executor: 'per-vu-iterations',
      vus,
      iterations,
      maxDuration: __ENV.MAX_DURATION || '2m',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{endpoint:orders}': ['p(95)<2000'],
  },
};

export default function () {
  const customerId = customerIdForVu(__VU);
  const customerHeaders = {
    headers: { 'Content-Type': 'application/json', 'X-Customer-Id': customerId },
    tags: { endpoint: 'orders' },
  };

  const initialize = http.post(
    `${baseUrl}/api/cart/anonymous`,
    JSON.stringify({ customerId }),
    customerHeaders,
  );
  if (!check(initialize, { 'anonymous cart initialized': (r) => r.status === 200 })) return;

  const addItem = http.post(
    `${baseUrl}/api/cart/items`,
    JSON.stringify({ productId, quantity }),
    customerHeaders,
  );
  if (!check(addItem, { 'item added to cart': (r) => r.status === 200 })) return;

  const order = http.post(`${baseUrl}/api/orders`, null, customerHeaders);
  check(order, {
    'order created': (r) => r.status === 201,
    'order response has an id': (r) => {
      try {
        return Boolean(r.json('id'));
      } catch (_) {
        return false;
      }
    },
  });
}

function customerIdForVu(vu) {
  return `00000000-0000-4000-8000-${String(vu).padStart(12, '0')}`;
}
