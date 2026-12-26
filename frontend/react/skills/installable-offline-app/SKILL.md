---
name: pwa
description: Use when a React or Next.js app must be installable or work offline (manifest, Serwist or vite-plugin-pwa, updates). Triggers "make this installable". Not for live reconnection (realtime).
disable-model-invocation: true
---

# React — PWA & Offline

Owns making a React app **installable** (a PWA the OS treats like a native app) and **offline-capable** (it loads and runs with no network). These are two goals: a manifest gets you installable, a service worker gets you offline, and *real* offline for dynamic data takes more than the shell cache.

**Tooling.** Next.js: **Serwist** (`@serwist/next` with `@serwist/cli`). Vite: **`vite-plugin-pwa`**. Both build on Workbox's model: a worker with a content-hashed **precache manifest** injected at build time. Never hand-write a worker or its asset list. An older project may carry `next-pwa`, which is abandoned.

**What can work offline.** Static pages and a client-rendered shell can. A page rendered per request and a Server Action cannot: no server is there to run them, so they show the offline page. [`project-setup`](../project-setup/SKILL.md) owns the render strategy per route.

**The one security rule.** A browser is shared more often than an account. **The worker never stores a response that belongs to a signed-in user**, and logout clears what it did store.

## Installable: the web app manifest

On the App Router use the typed **`app/manifest.ts`** (Next serves it as `/manifest.webmanifest` and links it); on Vite, `vite-plugin-pwa` writes it from its `manifest` option. **Installing needs the manifest and HTTPS.** It needs no service worker, so an app that only wants an icon on the home screen stops here.

```ts
// src/app/manifest.ts
import type { MetadataRoute } from 'next';

export default function manifest(): MetadataRoute.Manifest {
  return {
    name: 'Contoso Field Ops',
    short_name: 'FieldOps',
    start_url: '/',
    display: 'standalone',
    background_color: '#ffffff',
    theme_color: '#0b5cff',
    icons: [
      { src: '/icon-192.png', sizes: '192x192', type: 'image/png' },
      { src: '/icon-512.png', sizes: '512x512', type: 'image/png' },
      { src: '/icon-512-maskable.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
    ],
  };
}
```

- Ship a **maskable** icon so Android doesn't letterbox your logo; `theme_color` should match your top bar (cross-check [`styling`](../styling/SKILL.md) tokens / dark mode).
- Icon/OG asset craft (sizes, safe zones) is [`design/iconography`](../../../../design/iconography/SKILL.md)'s domain — reuse it, don't re-derive. The manifest `theme_color` and the `<meta name="theme-color">` (from [`seo`](../seo/SKILL.md) metadata) should agree.

## Offline: the service worker

**[`references/service-worker.md`](references/service-worker.md) has the files for both lanes, with their tests. Read it when you add a worker or change what one stores.** What they decide:

| Request | What the worker does |
|---|---|
| Hashed scripts, styles and fonts, `public/`, the offline page | Precached at install; a new build replaces them |
| A page navigation | Network only; the precached `/offline` page when that fails |
| A listed **public** GET (`/api/catalog`) | Network first, the stored copy when offline, only if the server answered `Cache-Control: public` |
| Everything else, including every other `/api` call | Not touched |

- **The list is an allowlist.** Serwist's `defaultCache` stores every same-origin page and `/api` GET for a day, so the next person at that browser can read the last one's orders. Do not use it in an app with a login.
- **The response must say `public`.** A listed path whose response is `private`, `no-store` or says nothing is not stored. The list is a promise, the header is the proof.
- **Off in development.** A worker in `next dev` serves yesterday's code. Offline works in a built app only.
- **`proxy.ts` must let `/sw.js`, `/offline` and the icons through** ([`routing`](../routing/SKILL.md)). A redirect to the sign-in page breaks the registration, and precaching it stores the sign-in page as the offline page.

## The update problem — why "I redeployed and nothing changed"

This is the single most-reported PWA behavior, so encode it explicitly. A new service worker goes **installing → waiting → activated**. The new worker sits in **waiting** and does **not** take control while any tab running the old one is open — and **refreshing the tab is not enough**; the user must close the app in **every** tab. So a plain reload after deploy shows the *old* app.

Two acceptable resolutions — pick one and implement it, don't leave it to chance:

1. **Prompt the user (recommended).** Keep `skipWaiting: false`, show "A new version is available" when a worker waits, and on the click let it take over and reload. The user picks the moment, so no typed text is lost. `UpdatePrompt` in the reference does this.
2. **Auto-update on next launch.** Accept that updates land on the next cold start (all tabs closed). Simpler, but a long-lived tab can run a stale build for days — document that trade-off.

**One prompt for both causes.** A tab open across a deploy can also fail to load a chunk, with or without a worker ([`error-handling`](../error-handling/SKILL.md) owns that recovery). Show the same prompt for both signals.

Never pretend a redeploy is instantly live for installed users. If a change is **critical** (a broken API contract), you need the prompt path plus a server-side version check that forces it.

## Offline for *data*, not just the shell

The service worker precaches the **app shell** offline; it does **nothing** for your API/RSC data by default. A cache-first shell over a dead API is a UI that loads and then shows errors everywhere. Real offline is a deliberate data strategy:

- **Public read data** (a catalogue, opening hours): a line in the worker's allowlist.
- **A user's own data offline is a product decision, not a cache setting.** It leaves that data on the device. Where the product wants it, store it in **IndexedDB** under the user's id, name each record that is kept, show its age, and delete it at logout. Data fetched by a Server Component cannot be read this way; fetch it on the client ([`data-fetching`](../data-fetching/SKILL.md)).
- **Write data:** you can't POST offline. **Queue** the intent in IndexedDB under the user's id and replay it on reconnect, with an idempotency key so a replay that already arrived does nothing. Show the user their write is *pending*, not *done*.
- **Conflicts:** replayed writes can clash with server state — carry the optimistic-concurrency token ([`data-fetching`](../data-fetching/SKILL.md)) so a stale write is rejected, not silently lost.
- Be honest about scope: full offline-first (local-first sync) is a large commitment. Many apps only need the **shell installable + graceful read-only offline** — say which you're building.

## Offline UX

```ts
// src/lib/use-online.ts
import { useSyncExternalStore } from 'react';

function subscribe(onChange: () => void) {
  window.addEventListener('online', onChange);
  window.addEventListener('offline', onChange);
  return () => {
    window.removeEventListener('online', onChange);
    window.removeEventListener('offline', onChange);
  };
}

/** `false` is certain. `true` only means a network exists, not that the server can be reached. */
export function useOnline(): boolean {
  return useSyncExternalStore(subscribe, () => navigator.onLine, () => true);
}
```

- **The third argument is the server's answer.** The server has no `navigator`, and without this value the render fails there. React hydrates with `true` and corrects it right after.
- **`true` does not prove a connection** (a hotel's sign-in page also counts). A failed request decides what a region shows; this hook only drives the banner and the labels.
- Show a persistent **offline banner** so the user knows why writes are deferred — this pairs with [`error-handling`](../error-handling/SKILL.md)'s three-state/failed-region work: an offline read served from cache is a *loaded* state, a blocked write is a *deferred* state, neither is a blank screen.
- Disable or re-label actions that require the network (a queued "Save" reads "Will sync when online"), consistent with [`ui-rules`](../ui-rules/SKILL.md) disable-don't-hide + label-persists rules.

## Rules

The general standards are the fe-react rule files (`react.md`, `react-data.md`). Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). These are the PWA-specific ones:

- **Nothing of a signed-in user goes into the worker's caches.** An allowlist of public paths, plus `Cache-Control: public` on the response. *blocker*
- **Logout calls `clearWorkerCaches()`** beside `clearUserData()` ([`data-fetching`](../data-fetching/SKILL.md)), waits for it, and then leaves with a full document load. Unsent queued writes are shown first: send, or discard.
- **Offline pages are static or client-rendered.** Everything else shows the offline page.
- **Serwist on Next.js, `vite-plugin-pwa` on Vite.** No hand-written worker.
- **The worker is off in development.**
- **The update is a decision**: a prompt with `skipWaiting: false`, or the next launch, written down.
- **Queued writes say pending**, carry an idempotency key and a concurrency token, and replay on reconnect.
- **`useOnline` is `useSyncExternalStore` with a server snapshot.**
- **Precache little**: every entry is downloaded at the first visit ([`performance`](../performance/SKILL.md)).

## What NOT to do

- No `defaultCache` in an app with a login, and no rule that stores "every GET".
- No offline promise on a page rendered per request.
- No `skipWaiting: true` without a prompt: it swaps the code under an open form.
- No reload when the connection returns (`reloadOnOnline`): it throws away what the user typed while offline.
- No "redeployed, so everyone has it".
- No offline write that reports success.
- No manifest without a maskable icon and `theme_color`.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- The production build passes and writes the worker; its precache list holds `/offline` and no page of the signed-in area.
- The cache rule is tested: a public response of a listed path is stored; a `private` one, one without the header, a failed one and an unlisted path are not.
- `clearWorkerCaches` is tested: the stored data goes, the precache stays. A test of the logout button proves that it runs before the navigation.
- `useOnline` is tested for both events, and rendered with `renderToString` for the server's value.
- `UpdatePrompt` is tested with a fake worker: hidden, shown on `waiting`, and the reload only after the click.
- The proxy's test lets `/sw.js`, `/offline` and the icons through without a session.
- A queued write is tested: pending while offline, sent once after the reconnect, and a stale token shows the conflict.
- Reported as unverified, for the `qa-ui-<stack>` peer: installing on a device, opening with no network, and the prompt after a real deploy.
