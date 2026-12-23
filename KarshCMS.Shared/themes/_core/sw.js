// Keeps static files for offline starts. Pages and records always come from the server.
const CACHE = "karsh-3", SHELL = ["/theme/_core/karsh.css", "/theme/_core/karsh.js", "/app-icon.svg", "/app-splash.svg"];
self.addEventListener("install", e => e.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL)).then(() => self.skipWaiting())));
self.addEventListener("activate", e => e.waitUntil(caches.keys().then(k => Promise.all(k.filter(x => x !== CACHE).map(x => caches.delete(x)))).then(() => self.clients.claim())));
self.addEventListener("fetch", e => {
  const u = new URL(e.request.url);
  if (e.request.method !== "GET" || u.origin !== location.origin) return;
  if (u.pathname.startsWith("/theme/"))
    e.respondWith(caches.open(CACHE).then(async x => {
      // An address with ?v= never changes what it holds. All others are asked from the server first.
      if (u.searchParams.has("v")) { const hit = await x.match(e.request); if (hit) return hit; }
      try {
        const r = await fetch(e.request);
        if (r.ok && u.searchParams.has("v")) { const c = r.clone(); e.waitUntil(x.delete(e.request, { ignoreSearch: true }).then(() => x.put(e.request, c))); }
        return r;
      } catch (err) { const old = await x.match(e.request, { ignoreSearch: true }); if (old) return old; throw err; }
    }));
  else if (e.request.mode === "navigate")
    e.respondWith(fetch(e.request).catch(() => new Response("<meta name=viewport content='width=device-width'><body style='font:17px sans-serif;padding:3rem;max-width:30rem;margin:auto'><h1>You're offline</h1><p>Check your connection, then reload.</p>", { headers: { "Content-Type": "text/html" } })));
});
