# Images, fonts and third-party scripts

*Deep dive for [`fe-react:performance`](../SKILL.md). Read it when a page gains an image, a font or a script from another company.*

**Contents:**

- The largest image, on Next.js
- Every other image, on Next.js
- The largest image, on Vite
- Fonts on Next.js
- Fonts on Vite
- Third-party scripts
- A heavy embed behind a click

## The largest image, on Next.js

One image per page is eager: the largest one above the fold. A static import brings `width` and `height` with it.

```tsx
import Image from 'next/image';
import hero from './hero.png';

export function ProductHero() {
  return (
    <Image
      src={hero}
      alt="A workshop bench with three finished chairs"
      sizes="(min-width: 1024px) 50vw, 100vw"
      loading="eager"
      fetchPriority="high"
      className="h-auto w-full"
    />
  );
}
```

- **`sizes` is the width the image takes in the layout**, per breakpoint. Left out, the browser assumes the full viewport and downloads a file far too large.
- `priority` is deprecated in Next 16. `loading="eager"` with `fetchPriority="high"` replaces it. `preload` is the alternative, for an image the browser would find late, and is not combined with `loading`.
- **An image shown only at some widths is not eager**: an eager image downloads even while CSS hides it. For a different picture on phones, use `getImageProps` with a `<picture>`, so the browser takes one.
- Where two images on the page compete for the largest on different screens, make both eager and give neither `fetchPriority`.

AVIF first, in `next.config.ts`:

```ts
images: { formats: ['image/avif', 'image/webp'] },
```

AVIF files are about 20% smaller than WebP and take about 50% longer to encode, so the first request for each size is slower. Without a CDN or a persistent cache in front of the optimizer, stay on WebP, the default. A CDN or proxy in front must forward the `Accept` header.

## Every other image, on Next.js

`loading` is lazy by default. A remote image states its size, and its host is listed under `images.remotePatterns`:

```tsx
import Image from 'next/image';
import type { Product } from './types';

export function ProductCard({ product }: { product: Product }) {
  return (
    <article>
      <Image
        src={product.imageUrl}
        alt={product.name}
        width={640}
        height={480}
        sizes="(min-width: 1024px) 25vw, (min-width: 640px) 50vw, 100vw"
        className="h-auto w-full"
      />
      <h3>{product.name}</h3>
    </article>
  );
}
```

## The largest image, on Vite

Vite resizes nothing. Export each image at two or three widths in AVIF and WebP, then let the browser choose:

```tsx
import hero800Avif from './hero-800.avif';
import hero1600Avif from './hero-1600.avif';
import hero800Webp from './hero-800.webp';
import hero1600Webp from './hero-1600.webp';

const sizes = '(min-width: 1024px) 50vw, 100vw';

export function ProductHero() {
  return (
    <picture>
      <source type="image/avif" srcSet={`${hero800Avif} 800w, ${hero1600Avif} 1600w`} sizes={sizes} />
      <img
        src={hero1600Webp}
        srcSet={`${hero800Webp} 800w, ${hero1600Webp} 1600w`}
        sizes={sizes}
        width={1600}
        height={900}
        alt="A workshop bench with three finished chairs"
        fetchPriority="high"
        className="h-auto w-full"
      />
    </picture>
  );
}
```

An image below the fold carries `loading="lazy"` and `decoding="async"` instead of `fetchPriority`, and always `width` and `height`. A small photo needs one WebP file and no `<picture>`. Many images from a CMS need a resizing CDN, not files in the repo.

## Fonts on Next.js

At most two families. `next/font` downloads the files at build time, serves them from the app's own origin and adds a fallback with matching metrics, so the text does not move when the font arrives:

```tsx
import type { ReactNode } from 'react';
import type { Metadata } from 'next';
import { Inter } from 'next/font/google';
import localFont from 'next/font/local';
import './globals.css';

const inter = Inter({ subsets: ['latin'], variable: '--font-body' });
const display = localFont({ src: './fonts/display-latin.woff2', weight: '400 700', variable: '--font-display' });

export const metadata: Metadata = { title: 'Orders' };

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" className={`${inter.variable} ${display.variable}`}>
      <body>{children}</body>
    </html>
  );
}
```

- A variable font is one file for every weight. For a static font, list only the weights in use.
- `subsets` decides what is preloaded: only the scripts the pages use.
- A font only one route uses is loaded in that route's file, with `preload: false` when it appears below the fold.

## Fonts on Vite

Subset the font to the scripts in use, convert it to `woff2` and self-host it:

```css
@font-face {
  font-family: 'Inter';
  src: url('./assets/fonts/inter-latin.woff2') format('woff2');
  font-weight: 100 900;
  font-display: swap;
}

@font-face {
  font-family: 'Inter Fallback';
  src: local('Arial');
  ascent-override: 90.44%;
  descent-override: 22.52%;
  line-gap-override: 0%;
  size-adjust: 107.12%;
}

:root {
  --font-body: 'Inter', 'Inter Fallback', system-ui, sans-serif;
}
```

```html
<link rel="preload" href="/src/assets/fonts/inter-latin.woff2" as="font" type="font/woff2" crossorigin />
```

- The fallback's four percentages belong to **this pair**, Inter over Arial. They are what `next/font` computes for it; another font needs its own, from a tool such as `fontaine`.
- Preload only the body font. `crossorigin` is required even on the same origin, or the file downloads twice. Vite replaces the path with the hashed one.

## Third-party scripts

Each script gets a row in the project's documentation **before** it is added. A script nobody owns is removed.

| Script | Owner | What it is for | Loads | Review on |
|---|---|---|---|---|
| Support chat | Customer care | live chat on the help pages | idle, help pages only | 2027-06-01 |

| Load it | When | Next.js | Vite |
|---|---|---|---|
| After the page is interactive | tag manager, analytics | `<Script strategy="afterInteractive">` (the default) | `<script async>` at the end of `index.html` |
| When the browser is idle | support chat, social widgets | `<Script strategy="lazyOnload">` | the effect below, in the component that needs it |
| Before everything | consent or bot protection that must run first, nothing else | `<Script strategy="beforeInteractive">` in the root layout | `<script>` in `<head>` |

Next.js, rendered in the help pages' layout and not in the root layout:

```tsx
import Script from 'next/script';

export function ChatWidget() {
  return <Script src="https://widget.example.com/chat.js" strategy="lazyOnload" />;
}
```

Vite:

```tsx
import { useEffect } from 'react';

export function ChatWidget() {
  useEffect(() => {
    const script = document.createElement('script');
    script.src = 'https://widget.example.com/chat.js';
    script.async = true;
    document.body.append(script);
    return () => script.remove();
  }, []);

  return null;
}
```

The page works when the script never arrives: what the user sees then belongs to [`error-handling`](../../error-handling/SKILL.md). The host goes into the content security policy.

## A heavy embed behind a click

A video player, a map or a chat window costs hundreds of kilobytes for visitors who never use it. Show a picture of it, and load the real one on click. For both lanes:

```tsx
'use client';

import { useState, type ReactNode } from 'react';

type VideoFacadeProps = { videoId: string; title: string; poster: ReactNode };

export function VideoFacade({ videoId, title, poster }: VideoFacadeProps) {
  const [isPlaying, setIsPlaying] = useState(false);

  if (isPlaying) {
    return (
      <iframe
        className="aspect-video w-full"
        src={`https://www.youtube-nocookie.com/embed/${encodeURIComponent(videoId)}?autoplay=1`}
        title={title}
        allow="autoplay; encrypted-media; picture-in-picture"
        allowFullScreen
        onLoad={(event) => event.currentTarget.focus()}
      />
    );
  }

  return (
    <button
      type="button"
      className="relative block aspect-video w-full"
      onClick={() => setIsPlaying(true)}
      data-testid="Help.Video.Play"
    >
      {poster}
      <span className="absolute bottom-4 left-4 rounded bg-black/80 px-3 py-2 text-white">Play video: {title}</span>
    </button>
  );
}
```

`poster` is the page's own lazy image, so the embed's company receives nothing before the click.
