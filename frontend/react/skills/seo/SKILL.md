---
name: seo
description: Use when public React/Next.js pages must rank and preview well (static rendering, metadata, OG tags, 404, sitemap). Triggers "make these pages crawlable". Not for the tab-title convention (ui-rules).
disable-model-invocation: true
---

# React — SEO & Discoverability

Owns making **public, crawlable** pages rank and preview correctly: the render strategy that emits real HTML, the per-route `<head>` metadata a crawler and a social unfurl read, a truthful 404, and the site-level discovery files. Internal/authenticated app screens don't need this — it's for marketing, content, docs, product/landing, and any route a search engine or a shared link should resolve.

**The seam with siblings.** [`ui-rules`](../ui-rules/SKILL.md) owns the *convention* that every page has a title (tab title, one-name-one-concept); [`component-writer`](../component-writer/SKILL.md) *emits* the `metadata`/`generateMetadata` scaffold. **This skill owns the SEO *content*** hung off it: `description`, `canonical`, Open Graph / Twitter Card, and JSON-LD — the parts a crawler and an unfurl read, not the browser-tab string. No overlap.

**Version rule:** Next.js 16. `params` is a Promise in `generateMetadata` too. The **Vite SPA** lane has **no server render**: a client-rendered page is blank to a bot that runs no JavaScript. SEO there needs prerendering or an SSR framework (React Router in framework mode), and React 19 hoists a `<title>` or `<meta>` rendered anywhere into `<head>`.

## Crawlability = render strategy. Public pages default to server rendering

A crawler reads the **HTTP response body**. Whatever a page needs client JS to render **is not in that body** on first paint — so a client-only component (a `'use client'` tree that fetches after hydration, or `next/dynamic` with `ssr:false`) is blank to a crawler and to a social unfurl bot (which never runs JS at all).

| Public route type | Render strategy | Why |
|---|---|---|
| Marketing / landing / content / docs / blog | **Static** — Server Component that reads nothing from the request; its data is cached | Full HTML in the response; fastest first paint; served from the edge |
| Content that changes but is cacheable | **Refreshed static** — `'use cache'` with `cacheLife` and `cacheTag`; `revalidate` and tags without `cacheComponents` | Static HTML, refreshed on a schedule / on demand |
| Per-request public page (personalized-but-crawlable, fresh data) | **Dynamic SSR** — Server Component that reads request data | Full HTML per request; still crawlable |
| Public page with an interactive widget | **Server Component + a `'use client'` island** | Content crawlable; only the widget hydrates |

**Rule:** default every public route to **server rendering** (a Server Component — static where possible), and add interactivity **per-island** only where a feature needs it. Never make a page's core content depend on a client render or an `ssr:false` dynamic import. (Render-strategy selection in general is [`project-setup`](../project-setup/SKILL.md)'s; this is its public-page corollary; keeping the payload small for *speed* is [`performance`](../performance/SKILL.md)'s.)

## Per-route head metadata (Metadata API)

On the App Router, export `metadata` (static) or `generateMetadata` (from route data) from a `page.tsx` or `layout.tsx`:

```tsx
// src/app/products/[slug]/page.tsx
import { Suspense } from 'react';
import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { JsonLd } from '@/components/JsonLd';
import { ProductDetails, productJsonLd } from '@/features/products';
import { getProduct, getProductSlugs } from '@/features/products/server';

type ProductPageProps = PageProps<'/products/[slug]'>;

export async function generateStaticParams() {
  const slugs = await getProductSlugs();
  return slugs.map((slug) => ({ slug }));
}

export async function generateMetadata({ params }: ProductPageProps): Promise<Metadata> {
  const { slug } = await params;
  const product = await getProduct(slug);
  if (!product) return { robots: { index: false } };

  const path = `/products/${product.slug}`;
  return {
    title: product.name,
    description: product.summary,
    alternates: { canonical: path },
    openGraph: { title: product.name, description: product.summary, url: path, type: 'website', images: [product.imageUrl] },
    twitter: { card: 'summary_large_image', title: product.name, description: product.summary },
  };
}

export default function ProductPage({ params }: ProductPageProps) {
  return (
    <Suspense fallback={<p data-testid="Product.Loading">Loading the product…</p>}>
      <ProductFromUrl params={params} />
    </Suspense>
  );
}

async function ProductFromUrl({ params }: Pick<ProductPageProps, 'params'>) {
  const { slug } = await params;
  const product = await getProduct(slug);
  if (!product) notFound();

  return (
    <>
      <JsonLd data={productJsonLd(product)} />
      <ProductDetails product={product} />
    </>
  );
}
```

`getProduct` is a cached read (`'use cache'`), so the page and its metadata share one call and the known slugs are prerendered with everything in the HTML.

- **`metadataBase` goes in the root layout**, from the configured public host: `metadataBase: new URL(env.APP_URL)`. Relative canonical, Open Graph and image URLs then become absolute. A `localhost` fallback for it ends up in production.
- **Metadata read per request is streamed** after the shell, into `<body>`. Google runs the script that reads it, and Next makes link-preview bots wait for it; a bot on neither list misses it. Cached metadata has no such gap.
- **Description** is per-page and unique — no boilerplate site description repeated on every page.
- **Open Graph + Twitter Card** drive the link preview. Provide title, description, image, url and type at minimum; the image URL ends up **absolute**. Prefer the **`opengraph-image.tsx`/`twitter-image.tsx`** file conventions (Next generates the tags + can render the image with `ImageResponse`) for dynamic social cards.
- Set everything from **route/model data**, not hardcoded — the route knows its own product/article.
- `metadata` in a `layout.tsx` provides defaults; a page's `metadata` **merges over** them (title templates via `title.template`).
- **Vite/SPA fallback:** no Metadata API — render `<title>`/`<meta>`/`<link rel="canonical">` from the component (React 19 hoists them to `<head>`), but remember these only help crawlers if the page is **server-rendered/prerendered** (see the version rule).

## Streaming without breaking crawlers

RSC streaming (the shell first, the data later in the **same response**) is crawler-safe **as long as the content is server-rendered, not client-injected**:

- **Server-streamed content is crawlable** — the streamed HTML arrives in the response body; a crawler reading the full response sees the final content.
- **Client-fetched-after-hydration content is not** — if the real content only appears after a `'use client'` `useEffect`/query, the crawler sees the fallback. That's the anti-pattern: don't hide crawlable content behind a client render.
- Keep the Suspense fallback semantically empty (a skeleton) and ensure the final streamed markup carries the real `<h1>`/text/links.

## A truthful 404

A wrong URL, or a valid route with no data (`/products/nonexistent`), should answer **HTTP 404**, not a 200 that says "not found". `notFound()` renders the nearest `not-found.tsx`, but **the status depends on when it runs**:

| `notFound()` runs | Status |
|---|---|
| while the page is prerendered, or before anything was sent | 404 |
| after the response started: under a `<Suspense>` or a `loading.tsx`, and with `cacheComponents` in every check made at request time | **200**, with a `noindex` tag that Next adds |

- **The `noindex` keeps the page out of the index**, though a crawler may still report a soft 404. For most pages that is enough.
- **Where the status itself matters** (a large catalogue, a migration, a partner that checks it), decide before the render: `proxy.ts` looks the slug up in a fast store and rewrites an unknown one to a path that does not exist ([`routing`](../routing/SKILL.md) owns that file). Look up only the slug there, never the content.
- Add **`app/not-found.tsx`** and per-segment ones where the message differs, each with a way out. An unmatched URL reaches the global one and answers 404 by itself.
- **Vite SPA:** a client-side "404" screen answers 200. Only the host or the SSR framework can send the status.

## Site-level discovery: canonical, sitemap, robots

- **Canonical** — `alternates.canonical` per page, made absolute by `metadataBase`. It dedupes trailing-slash, query and casing variants.
- **`sitemap.ts`** — a `MetadataRoute.Sitemap` export; static array for small sites, or fetch the slugs for data-driven URLs. Include only **canonical, indexable, public** URLs; keep `lastModified` honest:
  ```ts
  // src/app/sitemap.ts
  import type { MetadataRoute } from 'next';
  import { getPublicProducts } from '@/features/products/server';
  import { env } from '@/lib/env';

  export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
    const products = await getPublicProducts();
    return products.map(({ slug, updatedAt }) => ({
      url: `${env.APP_URL}/products/${slug}`,
      lastModified: updatedAt,
    }));
  }
  ```
- **`robots.ts`** — a `MetadataRoute.Robots` export: allow public areas, `disallow` app/auth paths, and point to the sitemap. Don't `disallow: '/'` in production by accident (a classic launch-day de-indexing):
  ```ts
  // src/app/robots.ts
  import type { MetadataRoute } from 'next';
  import { env } from '@/lib/env';

  export default function robots(): MetadataRoute.Robots {
    return {
      rules: { userAgent: '*', allow: '/', disallow: ['/api/', '/account/'] },
      sitemap: `${env.APP_URL}/sitemap.xml`,
    };
  }
  ```

## Structured data (JSON-LD)

Emit `schema.org` JSON-LD in a `<script type="application/ld+json">` rendered **from a Server Component** (so it's in the response body a crawler reads). Serialize from the model; use the right `@type` (`Article`, `Product`, `BreadcrumbList`, `Organization`, `FAQPage`). Keep it **consistent with the visible content** — Google penalizes JSON-LD describing content not on the page.

**`JSON.stringify` alone is an injection.** The browser ends a `<script>` at the first `</script>`, also inside a JSON string, so a product named `</script><script>…` runs as code on your page. Escape every `<`; `\u003c` means the same to a JSON parser.

```ts
// src/lib/json-ld.ts
/** Serializes data for a `<script>` element. Escaping `<` keeps stored text from closing the element. */
export function serializeJsonLd(data: Record<string, unknown>): string {
  return JSON.stringify(data).replaceAll('<', String.raw`\u003c`);
}
```

```tsx
// src/components/JsonLd.tsx
import { serializeJsonLd } from '@/lib/json-ld';

export function JsonLd({ data }: { data: Record<string, unknown> }) {
  return <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: serializeJsonLd(data) }} />;
}
```

```ts
// src/features/products/product-json-ld.ts
import type { Product } from './product.schema';

export function productJsonLd({ name, summary, imageUrl, price }: Product) {
  return {
    '@context': 'https://schema.org',
    '@type': 'Product',
    name,
    description: summary,
    image: imageUrl,
    offers: { '@type': 'Offer', price: price.amount, priceCurrency: price.currency },
  };
}
```

`price.amount` is the decimal string the API sends (`"19.90"`), not minor units. This is the one place that writes the script element: every page passes data to `JsonLd`.

```tsx
// src/components/JsonLd.test.tsx
import { render } from '@testing-library/react';
import { expect, test } from 'vitest';
import { serializeJsonLd } from '@/lib/json-ld';
import { JsonLd } from './JsonLd';

const HOSTILE = { name: 'Mug</script><script>alert(1)</script><!--' };

test('Should_NotCloseTheScript_When_ANameContainsAClosingTag', () => {
  expect(serializeJsonLd(HOSTILE)).not.toContain('<');
});

test('Should_ReadBackTheSameData_When_Parsed', () => {
  expect(JSON.parse(serializeJsonLd(HOSTILE))).toEqual(HOSTILE);
});

test('Should_RenderOneScript_When_ANameContainsAClosingTag', () => {
  const { container } = render(<JsonLd data={HOSTILE} />);
  const html = new DOMParser().parseFromString(container.innerHTML, 'text/html');

  expect(html.scripts).toHaveLength(1);
});
```

## Rules

The general standards (the RSC boundary, a title on every route) are the fe-react rule file `react.md`. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). These are the SEO-specific ones:

- **Public routes default to server rendering** (Server Component, static/ISR where possible); interactivity per-island only — never make core content depend on a client render or `ssr:false`.
- **Per-route unique `title` + `description`** via `metadata`/`generateMetadata`, set from route/model data.
- **Open Graph + Twitter Card** on shareable pages; `og:image` absolute (or the `opengraph-image` file convention).
- **One canonical per page** (`alternates.canonical`), absolute through `metadataBase`.
- **Streamed content stays server-rendered** (in the response), never client-fetched-after-hydration — else it's invisible to crawlers.
- **An honest 404**: `notFound()` with `not-found.tsx`; a real status where it matters, decided before the response starts.
- **Ship `sitemap.ts` (canonical, indexable URLs only) + `robots.ts`** (allow public, disallow app/auth, link the sitemap).
- **JSON-LD goes through `JsonLd`**, which escapes `<`; it matches the visible page and is emitted on the server. *blocker when unescaped*

## What NOT to do

- No public page whose content only renders after hydration / behind `ssr:false` (blank to crawlers + unfurl bots).
- No shared/boilerplate `description` repeated across pages; no missing OG tags on shareable pages; no `og:image` that stays relative.
- No content hidden behind a *client* render that a crawler needs (RSC streaming is fine; client-fetch-after-hydration is not).
- No indexable 404 or error page, and no claim that `notFound()` always sends a 404.
- No missing/wrong canonical; no `disallow: '/'` shipped to production; no sitemap listing non-canonical or authed URLs.
- No JSON-LD describing content that isn't on the page.
- **Don't** re-own the tab-title convention (ui-rules) or its scaffold emission (generator) — only the SEO metadata content.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- The build's route table shows each public route as static or refreshed static where the rendering plan says so.
- For a prerendered page, the HTML file in `.next/server/app/` holds the `<h1>`, the title, the description, the canonical link and the JSON-LD.
- `generateMetadata` is tested as a function: every field for a known slug, `noindex` for an unknown one.
- `sitemap()` and `robots()` are tested as functions: absolute URLs, only public paths, production not disallowed.
- The JSON-LD serializer is tested with `</script>` in a name.
- The status of an unknown URL and of a known route without data is an end-to-end test (`qa-ui-<stack>`), and is reported as unverified until it runs.
- For the owner after the deploy: a rich-results check and a link-preview check of one page per type.
