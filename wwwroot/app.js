const el = id => document.getElementById(id);
const count = n => n.toLocaleString();
const date = time => time ? new Date(time).toLocaleString() : 'Never';
let pageVersion = 0;

async function request(path, options) {
    const response = await fetch(path, options);
    if (response.status === 429) throw new Error('Too many requests. Try again in a minute.');
    if (response.status === 404) throw new Error('No link found. Check the path and try again.');
    const data = await response.json().catch(() => null);
    if (!response.ok || !data) throw new Error(data?.detail || 'Request failed. Please try again.');
    return data;
}

el('create').onsubmit = async event => {
    event.preventDefault();
    const button = event.currentTarget.querySelector('button');
    button.disabled = true;
    el('issue').textContent = '';
    el('result').hidden = true;
    try {
        const data = await request('/api/shorten', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                url: el('url').value.trim(), customAlias: el('alias').value.trim() || null,
                expiresInHours: Number(el('expires').value) || null
            })
        });
        el('short').href = el('short').textContent = data.shortUrl;
        el('details').href = '#links' + new URL(data.shortUrl).pathname;
        el('expiry').textContent = data.expiresAt ? 'Expires ' + date(data.expiresAt) : 'No expiration';
        el('result').hidden = false;
        el('copy').textContent = 'Copy';
    } catch (error) {
        el('issue').textContent = error.message;
    } finally {
        button.disabled = false;
    }
};

el('copy').onclick = async () => {
    try {
        await navigator.clipboard.writeText(el('short').href);
        el('copy').textContent = 'Copied';
    } catch {
        el('issue').textContent = 'Clipboard unavailable. Select the link and copy it manually.';
    }
};

function metrics(id, values) {
    el(id).replaceChildren();
    for (const [label, value] of Object.entries(values)) {
        const pair = document.createElement('div');
        for (const [tag, text] of [['dt', label], ['dd', value]]) {
            const item = document.createElement(tag);
            item.textContent = text;
            pair.append(item);
        }
        el(id).append(pair);
    }
}

function chart(days) {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    const step = window.innerWidth < 560 ? 50 : 80;
    const peak = Math.max(1, ...days.map(day => day.clicks));
    svg.setAttribute('viewBox', '0 0 ' + step * 7 + ' 204');
    svg.setAttribute('role', 'img');
    svg.setAttribute('aria-label', days.map(d => d.day + ': ' + d.clicks).join(', '));
    function draw(tag, attrs, label) {
        const element = document.createElementNS(ns, tag);
        for (const [key, value] of Object.entries(attrs)) element.setAttribute(key, value);
        if (label !== undefined) element.textContent = label;
        svg.append(element);
    }
    draw('rect', { x: 0, y: 166, width: step * 7, height: 1 });
    days.forEach(({ day, clicks }, i) => {
        const x = (i + .5) * step;
        const h = Math.round(clicks / peak * 139);
        const label = new Date(day).toLocaleDateString('en', { weekday: 'short', timeZone: 'UTC' });
        draw('rect', { x: x - step * .28, y: 166 - h, width: step * .56, height: h });
        draw('text', { x, y: 157 - h, 'text-anchor': 'middle', 'font-size': 14 },
            Intl.NumberFormat('en', { notation: 'compact' }).format(clicks));
        draw('text', { x, y: 190, 'text-anchor': 'middle', 'font-size': 14 }, label);
    });
    el('chart').replaceChildren(svg);
}

function showLink(data) {
    el('path').textContent = data.alias ? '/' + data.alias : '/r/' + data.shortCode;
    el('linkNav').href = '#links' + el('path').textContent;
    metrics('linkMetrics', { 'Total clicks': count(data.hitCount), Status: data.expired ? 'Expired' : 'Active',
        'Last 7 days': count(data.daily.reduce((total, day) => total + day.clicks, 0)) });
    metrics('dates', { Created: date(data.createdAt), Expires: date(data.expiresAt), 'Last accessed': date(data.lastAccessedAt) });
    chart(data.daily);
    el('report').hidden = false;
}

function showSystem(data) {
    el('cacheTitle').textContent = data.enabled ? 'Destination cache' : 'Cache disabled';
    metrics('metrics', {
        'Cache hits': count(data.cacheHits), 'Cache misses': count(data.cacheMisses),
        'Hit rate': data.enabled ? data.hitRatePercent + '%' : '—',
        'Cached links': count(data.cachedLinks), 'Database reads': count(data.databaseReads),
        Redirects: count(data.redirects)
    });
    el('fill').style.width = data.hitRatePercent + '%';
    el('saved').textContent = count(data.cacheHits) + ' destination lookups served from memory.';
}

async function render() {
    const version = ++pageVersion;
    const [, view, path] = location.hash.match(/^#(links|system)(\/.*)?$/) || [];
    const system = view === 'system';
    el('shorten').hidden = !!view;
    el('analytics').hidden = !view;
    el('links').hidden = system;
    el('system').hidden = !system;
    document.title = 'QuickRoute · ' + (view ? 'Analytics' : 'Shorten');
    for (const [id, selected] of Object.entries({ homeNav: !view, analyticsNav: !!view, systemNav: system, linkNav: !system })) {
        if (selected) el(id).setAttribute('aria-current', 'page');
        else el(id).removeAttribute('aria-current');
    }
    el('status').textContent = '';
    el('report').hidden = true;
    el('empty').hidden = !!path;
    if (!view || (!system && !path)) return;
    el('status').textContent = 'Loading…';
    try {
        const generated = path?.startsWith('/r/');
        if (!system) {
            if (!/^\/(r\/)?[a-zA-Z0-9-]{1,30}$/.test(path)) throw new Error('Enter a valid short link.');
            el('lookup').value = path;
        }
        const data = await request(system ? '/api/cache/stats' :
            '/api/links/' + path.split('/').pop() + '/stats?alias=' + !generated);
        if (version !== pageVersion) return;
        if (system) showSystem(data);
        else showLink(data);
        el('status').textContent = '';
    } catch (error) {
        if (version === pageVersion) el('status').textContent = error.message;
    }
}

el('find').onsubmit = event => {
    event.preventDefault();
    try {
        const url = new URL(el('lookup').value.trim(), location.origin);
        if (url.origin !== location.origin) throw new Error();
        const hash = '#links' + url.pathname;
        if (location.hash === hash) render();
        else location.hash = hash;
    } catch {
        el('status').textContent = 'Use a link from this QuickRoute site.';
        el('report').hidden = true;
    }
};
el('refresh').onclick = render;
window.onhashchange = render;
render();
