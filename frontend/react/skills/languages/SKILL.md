---
name: i18n
description: Use when a React UI ships in several languages (next-intl or react-i18next, locale routing, Intl formats, RTL). Triggers "add multi-language support". Not for display-format policy (ui-rules).
disable-model-invocation: true
---

# React — Localization & Globalization

Owns the **mechanics** of running a React UI in multiple languages and cultures: message catalogs and the translation function, how the *current locale* is established (which differs by meta-framework and render environment), letting a user switch language, and culture-correct formatting of numbers/dates/money. It does **not** decide the app's canonical display formats — that policy (one date/money/percent format app-wide, timezone labeled, through shared helpers) is [`ui-rules`](../ui-rules/SKILL.md)'; this skill makes those helpers *locale-aware*.

**Two words that are not the same:** **globalization** = formatting values for a locale (the `Intl` API — always relevant, even in a single-language app); **localization** = swapping *text* per locale (translation function + message catalog). You can need one without the other.

**Library rule.** On the **App Router (primary)** use **`next-intl`** — it is built for RSC, handles locale routing, and exposes both a server (`getTranslations`) and client (`useTranslations`) API. On the **Vite SPA fallback** use **`react-i18next`** — the mature client-only choice (there's no server to negotiate locale, so the SSR/RSC split below collapses to "set it at startup, like Blazor WASM"). Don't mix them. `next-i18next` is the pre-App-Router package — do not reach for it on the App Router.

**Version rule.** next-intl **4** with Next.js 16. An older project may carry `requestLocale` and `setRequestLocale`: they still work and are the legacy way to a static page. New code reads the locale with `next/root-params` (Next 16.3).

## The shared half: message catalogs + the translation function

Same idea in every setup. Keys map to translated text, one catalog per locale, resolved through a `t` function. **Keys are stable identifiers, not English sentences** — a literal in JSX is invisible to translation, exactly like a hardcoded string.

```
messages/
  en.json   → { "Home": { "greeting": "Hello", "itemCount": "{count, plural, one {# item} other {# items}}" } }
  fr.json   → { "Home": { "greeting": "Bonjour", "itemCount": "{count, plural, one {# article} other {# articles}}" } }
```

- **ICU message syntax** (`{count, plural, ...}`, `{name}`, `{date, date, long}`) is how you handle pluralization, gender, and interpolation *inside the catalog* — never build a sentence by string-concatenating fragments in code (word order differs per language).
- **Namespace by feature** (`Home`, `Checkout`) so a component loads only the messages it needs — this is also the lazy-loading seam ([`performance`](../performance/SKILL.md)).
- A missing key should **fall back visibly** (to the key or a default), not crash — you want to *see* untranslated strings, then translate them.
- Localize **validation messages** (Zod/RHF) through the same catalog so form errors translate — see [`forms`](../forms/SKILL.md).

## The split half: establishing the current locale

| Lane | Where the locale comes from |
|---|---|
| App Router | the URL (`/en/orders`), negotiated by `proxy.ts`, read on the server from the `[locale]` segment |
| Vite SPA | the browser at startup: the stored choice, then `navigator.language` |

### App Router — next-intl

```ts
// src/i18n/routing.ts
import { defineRouting } from 'next-intl/routing';

export const routing = defineRouting({ locales: ['en', 'fr', 'ar'], defaultLocale: 'en' });
```

**The proxy is not written here.** An app has one `proxy.ts`, and [`routing`](../routing/SKILL.md) composes next-intl in it before the session check: read its `references/proxy.md`. The library's own setup page exports a proxy that would replace that one and drop the sign-in gate.

```ts
// src/i18n/request.ts
import { hasLocale, type AbstractIntlMessages } from 'next-intl';
import { getRequestConfig } from 'next-intl/server';
import { notFound } from 'next/navigation';
import * as rootParams from 'next/root-params';
import { routing } from './routing';

export default getRequestConfig(async ({ locale: explicitLocale }) => {
  const locale = explicitLocale ?? (await rootParams.locale());
  if (!hasLocale(routing.locales, locale)) notFound();

  const catalog = (await import(`../../messages/${locale}.json`)) as { default: AbstractIntlMessages };
  return { locale, messages: catalog.default, timeZone: 'Europe/Sofia' };
});
```

```tsx
// src/app/[locale]/layout.tsx
import type { ReactNode } from 'react';
import { NextIntlClientProvider } from 'next-intl';
import { getLocale } from 'next-intl/server';
import { directionOf } from '@/i18n/direction';
import { routing } from '@/i18n/routing';

export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

export default async function LocaleLayout({ children }: { children: ReactNode }) {
  const locale = await getLocale();

  return (
    <html lang={locale} dir={directionOf(locale)}>
      <body>
        <NextIntlClientProvider>{children}</NextIntlClientProvider>
      </body>
    </html>
  );
}
```

- `next.config.ts` is wrapped by `createNextIntlPlugin()` from `next-intl/plugin`, which finds `src/i18n/request.ts`.
- **`app/[locale]/layout.tsx` is the root layout**, with `<html>`. A pass-through `app/layout.tsx` above it becomes the root instead, and `rootParams.locale()` no longer exists.
- **`generateStaticParams` keeps every localized page static.** Without it the locale is only known per request.
- **A Route Handler or a Server Action has no root params.** Pass the locale: `getTranslations({ locale, namespace: 'Orders' })`.
- An `async` Server Component reads text with `await getTranslations('Home')`. A component that is not `async`, server or client, uses `useTranslations('Home')`.

```tsx
// src/app/[locale]/page.tsx
import { getTranslations } from 'next-intl/server';
import { ItemCount } from '@/features/home';

export default async function HomePage() {
  const t = await getTranslations('Home');

  return (
    <main>
      <h1>{t('greeting')}</h1>
      <ItemCount count={2} />
    </main>
  );
}
```

```tsx
// src/features/home/ItemCount.tsx
'use client';
import { useTranslations } from 'next-intl';

export function ItemCount({ count }: { count: number }) {
  const t = useTranslations('Home');
  return <p data-testid="Home.ItemCount">{t('itemCount', { count })}</p>;
}
```

Each locale needs its own `alternates.languages` (hreflang) in `generateMetadata`: [`seo`](../seo/SKILL.md).

### Vite SPA — react-i18next

No server negotiates the locale, so it is a startup value. Each catalog is its own chunk, and only the active one is loaded.

```ts
// src/i18n/index.ts
import i18next from 'i18next';
import LanguageDetector from 'i18next-browser-languagedetector';
import resourcesToBackend from 'i18next-resources-to-backend';
import { initReactI18next } from 'react-i18next';

export const startI18n = () =>
  i18next
    .use(LanguageDetector)
    .use(resourcesToBackend((language: string, namespace: string) => import(`../locales/${language}/${namespace}.json`)))
    .use(initReactI18next)
    .init({
      supportedLngs: ['en', 'fr', 'ar'],
      fallbackLng: 'en',
      nonExplicitSupportedLngs: true,
      defaultNS: 'common',
      detection: { order: ['localStorage', 'navigator'], caches: ['localStorage'] },
      interpolation: { escapeValue: false },
    });
```

`await startI18n()` before `createRoot(…).render(…)`, and set `<html lang dir>` on the `languageChanged` event. React escapes text itself, so the library's own escaping would show `&amp;`.

## Switching language at runtime

- **App Router:** switching = **navigating to the same route under a new locale prefix** with the locale-aware `Link` from `createNavigation(routing)` in `src/i18n/navigation.ts`: `<Link href={pathname} locale="fr">Français</Link>`. Every in-app link uses that `Link`, not `next/link`. next-intl persists the choice in a cookie so a bare `/` visit re-resolves to it. No full reload needed — it's a normal client navigation.
- **Vite SPA:** call `i18n.changeLanguage('fr')` and persist to `localStorage`; the tree re-renders in the new language in place (a SPA has no locale in the URL by default, though you can add one via the router).
- Persist the choice so returning users keep their language; default from `Accept-Language`/`navigator.language` on first visit.

## Culture-aware formatting — the `Intl` API, free once locale is set

Once you know the locale, format through the **built-in `Intl` API**, never by hand.

### Money

An amount is stored in minor units, and **how many digits that is depends on the currency**: 2 for USD, 0 for JPY, 3 for KWD. Dividing by 100 shows ¥1,234 as ¥12.

```ts
// src/lib/format-money.ts
/** Currencies whose minor unit in our API has other digits than `Intl` displays. List the ones this app uses. */
const API_DIGITS: Partial<Record<string, number>> = { HUF: 2, IDR: 2 };

export function formatMoney(amountMinor: number, currency: string, locale: string): string {
  const formatter = new Intl.NumberFormat(locale, { style: 'currency', currency });
  const digits = API_DIGITS[currency] ?? formatter.resolvedOptions().maximumFractionDigits ?? 2;
  return formatter.format(amountMinor / 10 ** digits);
}
```

```ts
// src/lib/format-money.test.ts
import { expect, test } from 'vitest';
import { formatMoney } from './format-money';

test.each([
  { currency: 'USD', amountMinor: 123_456, expected: '$1,234.56' },
  { currency: 'JPY', amountMinor: 1_234, expected: '¥1,234' },
  { currency: 'KWD', amountMinor: 1_234_567, expected: 'KWD\u00a01,234.567' },
  { currency: 'HUF', amountMinor: 1_234_567, expected: 'HUF\u00a012,346' },
])('Should_Show$expected_When_TheAmountIs$amountMinor$currency', ({ currency, amountMinor, expected }) => {
  expect(formatMoney(amountMinor, currency, 'en-US')).toBe(expected);
});
```

- **`Intl` says how a currency is shown, the API says what its number means.** They agree for most. Node 22 shows no decimals for HUF, IDR, COP, PKR, IQD and a dozen more, whose ISO 4217 minor unit has two or three. Ask the API's owner which one it sends, and test every currency the app sells in.
- The currency *code* is data, not locale: a French user still sees USD as USD. The locale moves the symbol and the separators.

### Dates and numbers

```ts
new Intl.DateTimeFormat(locale, { dateStyle: 'long', timeZone: 'Europe/Sofia' }).format(date);
new Intl.NumberFormat(locale).format(1234.5);          // 1,234.5 (en) · 1 234,5 (fr)
```

- next-intl wraps `Intl` (`useFormatter()`, or `await getFormatter()` on the server) and reads the active locale and the `timeZone` of `request.ts`: prefer it on the App Router.
- **Always state the time zone.** The server and the browser are in different ones, so an unqualified date differs between the HTML and the hydrated page ([`basics`](../basics/SKILL.md)).
- Route all display formatting through the **shared helpers** [`ui-rules`](../ui-rules/SKILL.md) mandates; this skill makes them see the right locale.

## RTL

- `<html dir>` is derived from the locale in the root layout:

  ```ts
  // src/i18n/direction.ts
  const RTL_LANGUAGES = new Set(['ar', 'fa', 'he', 'ur']);

  export function directionOf(locale: string): 'ltr' | 'rtl' {
    return RTL_LANGUAGES.has(new Intl.Locale(locale).language) ? 'rtl' : 'ltr';
  }
  ```
- The layout must already use **logical CSS properties** (`margin-inline-start`, not `margin-left`) so it mirrors automatically — that mechanics work lives in [`styling`](../styling/SKILL.md)/[`responsive-design`](../responsive-design/SKILL.md); this skill owns *deriving* `dir` from locale.
- Mirror directional icons (chevrons, back arrows); leave logos/brand marks unmirrored.

## Rules

The general standards (no browser reads in render, logical properties for RTL) are the fe-react rule files `react.md` and `react-styling.md`. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). These are the i18n-specific ones:

- **Distinguish globalization (formatting via `Intl`, always relevant) from localization (text swap via catalogs).**
- **next-intl on the App Router, react-i18next on the Vite SPA** — never `next-i18next` on App Router, never two libraries at once.
- **Keys are stable ids**, catalogs are the source of truth, never hardcode UI strings; pluralization/interpolation via ICU syntax *in the catalog*, never string concatenation in code.
- **An `async` component → `await getTranslations()`; any other → `useTranslations()`.**
- **`next/root-params` + `generateStaticParams`** keep localized pages static; otherwise they render per request.
- **One `proxy.ts`**, [`routing`](../routing/SKILL.md)'s, with next-intl composed in it. A second one is never added for locales.
- **Language switch = navigate under the new locale prefix** (App Router) or `changeLanguage` + persist (SPA), remembered for return visits.
- **Money divides by the currency's own digits**, never by 100.
- **Format via `Intl`** (or next-intl's `useFormatter`) with an explicit `timeZone` — never hand-roll separators; watch for the SSR/hydration date mismatch.
- **`dir` derives from locale**; logical-property mirroring is `styling`'s job. Emit `lang` + hreflang alternates for SEO.

## What NOT to do

- No hardcoded UI strings once localization is enabled — invisible to translators.
- No string-concatenated sentences for plurals/interpolation — word order and plural rules differ per language; use ICU syntax.
- No hand-formatted dates/money with fixed separators — breaks in every other locale.
- No unqualified `toLocaleDateString()`/`Intl` without a `timeZone` in SSR — server and client zones differ → hydration mismatch.
- No `next-i18next` on the App Router — it predates RSC.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- The build passes, and its route table lists the localized pages as static (`○` or `●`) where they should be.
- A test per currency the app uses, one without decimals and one with three included.
- The proxy's tests ([`routing`](../routing/SKILL.md)): a path without a locale gets one, and the sign-in gate still answers.
- A test that every catalog has the same keys as the default one, so a missing translation fails CI and not the page.
- A component test per language-dependent form: its validation messages come from the catalog.
- A test that a date formats the same with `TZ=UTC` and with another zone.
- `directionOf` tested for one RTL and one LTR locale.
- Reported as unverified: how the mirrored layout looks, and that the choice survives a return visit. Both belong to the `qa-ui-<stack>` peer.
