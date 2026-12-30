const STATIC_CACHE = 'mvc-static-v1';
const API_CACHE = 'mvc-api-v1';

const SHORT_CACHE_PATHS = [
    '/dashboard/dashboard/',
    '/dashboard/dataproviders/getdataproviders',
    '/admin/masters/getactiveforms',
    '/admin/surveys/getsurveylist',
    '/admin/masters/getdistrictsjson',
    '/admin/masters/getdisabilitytypesjson',
    '/admin/masters/getblocksbydistrictidjson',
    '/admin/masters/getgpusbyblockidjson'
];

// Keep installation ultra-lightweight. No wildcards needed.
self.addEventListener('install', event => {
    self.skipWaiting(); // Force the updated service worker to take control immediately
});

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys().then(keys => Promise.all(
            keys.map(key => {
                if (key !== STATIC_CACHE && key !== API_CACHE) {
                    return caches.delete(key);
                }
            })
        )).then(() => self.clients.claim()) // Instantly control all open tabs
    );
});

self.addEventListener('fetch', event => {
    // Only intercept safe retrieval (GET) requests
    if (event.request.method !== 'GET') return;

    const url = new URL(event.request.url);
    const pathnameLower = url.pathname.toLowerCase();

    // ==========================================
    // STRATEGY 1: 1-Minute Cache-First for Dashboard API Calls
    // ==========================================
    const shouldShortCache = SHORT_CACHE_PATHS.some(path => pathnameLower.startsWith(path));

    if (shouldShortCache) {
        event.respondWith(
            caches.match(event.request).then(cachedResponse => {
                const now = Date.now();

                if (cachedResponse) {
                    const cachedTime = cachedResponse.headers.get('sw-cached-at');

                    // Serve instantly if fresher than 60 seconds
                    if (cachedTime && (now - parseInt(cachedTime, 10) < 60000)) {
                        return cachedResponse;
                    }
                }

                // Fetch from server if expired or missing
                return fetch(event.request)
                    .then(networkResponse => {
                        if (networkResponse.status === 200) {
                            const responseClone = networkResponse.clone();
                            const newHeaders = new Headers(responseClone.headers);
                            newHeaders.append('sw-cached-at', now.toString());

                            const responseToCache = new Response(responseClone.body, {
                                status: responseClone.status,
                                statusText: responseClone.statusText,
                                headers: newHeaders
                            });

                            caches.open(API_CACHE).then(cache => cache.put(event.request, responseToCache));
                        }
                        return networkResponse;
                    })
                    .catch(() => {
                        // Fallback to old cache data if offline/server error
                        return cachedResponse || Promise.reject('network-error');
                    });
            })
        );
        return;
    }

    // ==========================================
    // STRATEGY 2: Dynamic Cache-First for Heavy Static Assets (CSS, JS, Fonts, Images)
    // ==========================================
    if (
        pathnameLower.endsWith('.css') ||
        pathnameLower.endsWith('.js') ||
        pathnameLower.match(/\.(png|jpg|jpeg|gif|svg|woff2|woff|ttf)$/)
    ) {
        event.respondWith(
            caches.match(event.request).then(cachedResponse => {
                // If it's already in the cache, serve it instantly (0ms network delay)
                if (cachedResponse) return cachedResponse;

                // Otherwise, get it from the server once and store it forever
                return fetch(event.request).then(networkResponse => {
                    if (networkResponse.status === 200) {
                        const responseClone = networkResponse.clone();
                        caches.open(STATIC_CACHE).then(cache => cache.put(event.request, responseClone));
                    }
                    return networkResponse;
                });
            })
        );
        return;
    }
});
