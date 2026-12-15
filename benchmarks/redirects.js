import http from 'k6/http';
import { check } from 'k6';
import { scenario } from 'k6/execution';
import { Trend } from 'k6/metrics';

const lookup = new Trend('destination_lookup', true);
const analytics = new Trend('analytics_write', true);

const base = __ENV.BASE_URL || 'http://localhost:5111';
export const options = {
    vus: Number(__ENV.VUS || 50), duration: __ENV.DURATION || '30s',
    thresholds: { checks: ['rate==1'], http_req_failed: ['rate==0'] },
    summaryTrendStats: ['avg', 'med', 'p(95)', 'p(99)']
};

export default function () {
    // Repeatable sequence. Every tenth request uses the long tail.
    const i = scenario.iterationInTest;
    const n = __ENV.UNIFORM === '1' ? (i * 7919) % 10000
        : i % 10 === 9 ? 100 + (Math.floor(i / 10) * 7919) % 9900
        : (Math.floor(i / 10) * 9 + i % 10) % 100;
    const response = http.get(base + '/bench' + n, {
        redirects: 0, tags: { name: 'redirect' }
    });
    const timing = response.headers['Server-Timing'];
    if (timing) {
        const parts = timing.match(/lookup;dur=([\d.]+), analytics;dur=([\d.]+)/);
        if (parts) {
            lookup.add(Number(parts[1]));
            analytics.add(Number(parts[2]));
        }
    }
    check(response, { 'correct redirect': r =>
        r.status === 302 && r.headers.Location === 'https://example.org/' + n });
}
