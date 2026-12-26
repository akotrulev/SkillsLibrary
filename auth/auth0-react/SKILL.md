---
name: auth0
description: Use when adding or fixing Auth0 login in a React or Next.js app (nextjs-auth0 session, or auth0-react SPA with PKCE). Triggers "add Auth0 login". Not for tenant setup or OIDC theory (auth0-concepts).
disable-model-invocation: true
---

# Auth — Auth0 in React

Wires Auth0 into a React + TypeScript app. **The render target picks the lane; it is not a preference:**

| Render target | SDK | Where the session lives | Read |
|---|---|---|---|
| **Next.js App Router** | `@auth0/nextjs-auth0` 4 | An encrypted, HTTP-only cookie, read on the server | [`references/app-router.md`](references/app-router.md), when the project has `next` in `package.json` |
| **Vite SPA** | `@auth0/auth0-react` 2 | In memory in the browser, with refresh-token rotation | [`references/spa.md`](references/spa.md), for every other app |

The SPA SDK does not work on the App Router: a Server Component cannot call `useAuth0()`, so the whole tree becomes client code and the server cannot check the session.

**Both lanes also need [`references/session-recovery.md`](references/session-recovery.md)**: what happens when a session ends while someone is working. Read it before the first call to the API is written.

Tokens, tenants, Actions and OIDC itself are [`_shared/auth0-concepts`](../_shared/auth0-concepts/SKILL.md)'s.

## Inputs needed

1. **Tenant domain**, **client id** and **API audience** for each environment
2. **Callback and logout URLs**, registered in the Auth0 application
3. **The API** the app calls, and the permissions it checks
4. **Organizations**: one tenant for all, or a sign-in per organization

## When a session ends

A 401 in the middle of work must not cost the user their work. The order, in both lanes:

1. **Silent refresh**, once, forced.
2. **One replay** of the same request.
3. **Sign in in place**: a dialog over the page opens the login in its own window; the request is then sent again. The form, the filters and the scroll position stay.
4. **Redirect last**: at the first entry to a private page, or when the user picks it in the dialog.

| | Next.js | Vite SPA |
|---|---|---|
| Refresh | `proxy.ts`, where the renewed cookie can be written | `getAccessTokenSilently({ cacheMode: 'off' })` |
| The 401 reaches the page as | JSON from `/api`, or `signed-out` from a Server Action | an `AppError` with status 401 |
| Login window | `/auth/login` in a window that reports back on a `BroadcastChannel` | `loginWithPopup` |
| First entry | the proxy redirects with `returnTo` | `RequireAuth` calls `loginWithRedirect` with `returnTo` |

**A 403 never starts this.** The user is signed in and may not do it: say so on the page.

## Rules

- **Authorization Code with PKCE.** Never the Implicit Flow, never a client secret in a browser bundle. No name that starts with `VITE_` or `NEXT_PUBLIC_` holds a secret.
- **The API decides.** A hidden button or a gated route is a hint. On Next.js every page, action and handler that returns private data checks the session itself, not only the proxy. *blocker*
- **One `proxy.ts`**, [`fe-react:routing`](../../frontend/react/skills/routing/SKILL.md)'s, with Auth0 composed in it. When its response is merged into another one, **copy the cookies with `cookies.set`, never the headers**: `x-middleware-next` among them lets a refused request through. *blocker*
- **With `cacheComponents`, the session is read inside `<Suspense>`**, or the segment exports `instant = false`. At the top of a page it fails the build.
- **Every call has a time limit and a schema.** `requestJson` does both ([`fe-react:data-fetching`](../../frontend/react/skills/data-fetching/SKILL.md)); a cast does neither.
- **A return path goes through `safeReturnPath`** ([`fe-react:routing`](../../frontend/react/skills/routing/SKILL.md)). A check with `startsWith` lets another site in.
- **Logout clears what belongs to the user, then leaves**: the query cache and stored keys (`clearUserData()`), the service worker's caches (`clearWorkerCaches()`, where there is one), then Auth0's logout, which also ends the single sign-on session.
- **Another account in the login window is a logout**, not a recovery: the first user's data goes, and nothing is replayed.
- **The SDK owns the tokens.** No copy in `localStorage`, no own call to `/oauth/token`, no second refresh lock. Tokens stay in memory in the SPA; another choice is written down with its reason.
- **On Next.js the access token never reaches the browser.** Fetch on the server and pass data as props.
- **Send the access token, never the ID token**, with an `audience`: without it the token is opaque and the API cannot check it.
- **Custom claims carry their full name** (`https://yourco.com/tenant_id`). On Next.js `beforeSessionSaved` has to keep them.
- **One Auth0 tenant per environment.**

## Auth0 dashboard settings

| Setting | Next.js | Vite SPA |
|---|---|---|
| Application type | Regular Web Application | Single Page Application |
| Allowed Callback URLs | `<app>/auth/callback` | `<app>/callback` and `<app>` |
| Allowed Logout URLs | `<app>` | `<app>` |
| Allowed Web Origins | not needed | `<app>`, for the silent request and the login window |
| Grant types | Authorization Code, Refresh Token | the same |
| Refresh token rotation and reuse detection | on, with absolute and inactivity lifetimes | the same |
| API: allow offline access | on | on |
| API: add permissions in the access token | on, for role checks in the API | the same |

`<app>` is each environment's own address, `http://localhost:3000` or `http://localhost:5173` included in the development tenant only.

## What NOT to do

- No `loginWithRedirect` from an error handler, an interceptor or a failed `getAccessTokenSilently`: it unmounts the page with the unsaved work in it.
- No `withAuthenticationRequired` around a page people type in. It redirects as soon as a silent refresh fails.
- No spinner for the whole app on `isLoading`. It is true again while the login window is open.
- No `try/catch` as the test of `loginWithPopup`: it does not reject when the window is closed.
- No `auth0.middleware` exported as the proxy: it mounts the login routes and leaves every page open.
- No `<Link>` or `router.push` to `/auth/login`: it is a server route, so a plain `<a href>`.
- No longer-lived access tokens to avoid refreshing. Raise the refresh token's lifetime.

## Generation steps

1. Confirm the inputs above, for every environment.
2. List the dashboard settings for the owner, or set them where the project manages its tenant as code.
3. Read the lane's reference and write its files. Merge with the project's own `proxy.ts`, router and `env.ts`.
4. Write the recovery from `session-recovery.md`, and send every API call through it.
5. Wire the logout, with everything the app stores about the user.
6. Copy the tests of both references and make them pass.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- The build and the type check pass. On Next.js the build proves that no page reads the session outside `<Suspense>`.
- The ladder is tested: refresh and replay, the dialog after a second 401, no fourth send, and nothing of it on a 403.
- A test types into a form, ends the session, signs in again and finds the text still there.
- A test signs in as someone else and finds no replay.
- A visitor's private page redirects once, with the full return path; a failed login does not redirect again.
- The proxy is tested without a session (redirect for a page, 401 in JSON for `/api`), with one, and with a refresh that is refused.
- A test of the logout button proves that the stored data goes before the navigation.
- Reported as unverified: a real login, the login window in Safari and Firefox, and the end of the single sign-on session. They need the tenant and belong to the `qa-ui-<stack>` peer.
