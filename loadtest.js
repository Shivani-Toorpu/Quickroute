import http from 'k6/http';
import { check, fail } from 'k6';

const base = __ENV.BASE_URL || 'http://localhost:5111';

export const options = {
    scenarios: {
        redirects: {
            executor: 'constant-arrival-rate',
            rate: 100, timeUnit: '1s', duration: '30s',
            preAllocatedVUs: 10, maxVUs: 30
        }
    },
    thresholds: {
        checks: ['rate==1'],
        dropped_iterations: ['count==0'],
        'http_req_duration{route:redirect}': ['p(95)<50', 'p(99)<100']
    }
};

// Run against a disposable local database. Setup creates up to 500 links.
export function setup() {
    const links = [];
    for (let i = 0; i < 500; i++) {
        const url = 'https://example.org/quickroute-test/' + i;
        const res = http.post(base + '/api/shorten', JSON.stringify({ url }), {
            headers: { 'Content-Type': 'application/json' }
        });
        if (res.status !== 201 || !res.json('shortCode')) fail('Setup failed at link ' + i);
        links.push({ url, code: res.json('shortCode') });
    }
    return { links, before: http.get(base + '/stats').json() };
}

export default function ({ links }) {
    // 80% of requests go to 20 popular links.
    const index = Math.random() < 0.8 ? Math.floor(Math.random() * 20)
        : 20 + Math.floor(Math.random() * 480);
    const link = links[index];
    const res = http.get(base + '/r/' + link.code, {
        redirects: 0, tags: { route: 'redirect', name: 'GET /r/{code}' }
    });
    check(res, { 'correct redirect': r => r.status === 302 && r.headers.Location === link.url });
}

export function teardown({ before }) {
    const after = http.get(base + '/stats').json();
    const hits = after.cacheHits - before.cacheHits;
    const misses = after.cacheMisses - before.cacheMisses;
    console.log('Cache hits=' + hits + ' misses=' + misses);
}
