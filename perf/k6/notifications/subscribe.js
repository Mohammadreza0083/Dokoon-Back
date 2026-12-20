import http from 'k6/http';
import { check } from 'k6';

export const options = {
    vus: 1,
    iterations: Number(__ENV.ITERATIONS || '10'),
    thresholds: {
        http_req_duration: ['p(95)<400'],
        checks: ['rate==1'],
    },
};

export default function () {
    const baseUrl = __ENV.BASE_URL || 'http://localhost:8080';
    const payload = JSON.stringify({ provider: 'fcm', token: 'synthetic-k6-subscription' });
    const response = http.post(`${baseUrl}/v1/r/push/subscribe`, payload, {
        headers: { Authorization: `Bearer ${__ENV.RESTAURANT_TOKEN}`, 'Content-Type': 'application/json' },
    });
    check(response, { 'push subscription registered': (result) => result.status === 204 });
}
