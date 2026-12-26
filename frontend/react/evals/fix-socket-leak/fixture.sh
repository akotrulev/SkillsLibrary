#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/app/prices' 'src/features/prices'

cat > 'package.json' <<'EOF'
{
  "name": "orders-app",
  "private": true,
  "scripts": { "dev": "next dev", "build": "next build", "lint": "eslint", "typecheck": "tsc --noEmit", "test": "vitest run" },
  "dependencies": {
    "next": "16.5.2",
    "react": "19.3.1",
    "react-dom": "19.3.1",
    "tailwindcss": "4.2.0"
  },
  "devDependencies": {
    "@testing-library/react": "16.3.0",
    "@testing-library/user-event": "14.6.1",
    "typescript": "5.9.3",
    "vitest": "4.0.0"
  }
}
EOF

cat > 'tsconfig.json' <<'EOF'
{
  "compilerOptions": {
    "target": "ES2022",
    "lib": ["dom", "dom.iterable", "esnext"],
    "module": "esnext",
    "moduleResolution": "bundler",
    "jsx": "react-jsx",
    "strict": true,
    "noEmit": true,
    "paths": { "@/*": ["./src/*"] }
  },
  "include": ["src"]
}
EOF

cat > 'src/app/globals.css' <<'EOF'
@import "tailwindcss";
EOF

cat > 'src/app/layout.tsx' <<'EOF'
import type { ReactNode } from 'react';
import Link from 'next/link';
import './globals.css';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body className="mx-auto max-w-4xl p-6">
        <nav aria-label="Main" className="mb-6 flex gap-4">
          <Link href="/">Home</Link>
        </nav>
        <main>{children}</main>
      </body>
    </html>
  );
}
EOF

cat > 'vitest.config.ts' <<'EOF'
import { defineConfig } from 'vitest/config';

export default defineConfig({ test: { environment: 'jsdom' }, resolve: { alias: { '@': '/src' } } });
EOF

cat > 'src/features/prices/use-price-feed.ts' <<'EOF'
'use client';

import { useEffect, useState } from 'react';

export type Price = { symbol: string; bid: number; ask: number };
export type FeedStatus = 'connecting' | 'open' | 'closed';

const FIRST_RETRY_MS = 1_000;
const LONGEST_RETRY_MS = 30_000;

export function usePriceFeed(url: string) {
  const [prices, setPrices] = useState<Record<string, Price>>({});
  const [status, setStatus] = useState<FeedStatus>('connecting');

  useEffect(() => {
    let socket: WebSocket;
    let retryDelay = FIRST_RETRY_MS;

    function connect() {
      setStatus('connecting');
      socket = new WebSocket(url);
      socket.onopen = () => {
        retryDelay = FIRST_RETRY_MS;
        setStatus('open');
      };
      socket.onmessage = (event: MessageEvent<string>) => {
        const price = JSON.parse(event.data) as Price;
        setPrices((current) => ({ ...current, [price.symbol]: price }));
      };
      socket.onclose = () => {
        setStatus('closed');
        setTimeout(connect, retryDelay);
        retryDelay = Math.min(retryDelay * 2, LONGEST_RETRY_MS);
      };
    }

    connect();
    return () => socket.close();
  }, [url]);

  return { prices, status };
}
EOF

cat > 'src/features/prices/price-table.tsx' <<'EOF'
'use client';

import { formatPrice } from './format-price';
import { usePriceFeed } from './use-price-feed';

export function PriceTable({ url }: { url: string }) {
  const { prices, status } = usePriceFeed(url);
  const rows = Object.values(prices);
  return (
    <>
      <p>{status}</p>
      <table>
        <tbody>
          {rows.map((row, index) => (
            <tr key={index}>
              <td>{row.symbol}</td>
              <td>{formatPrice(row.bid)}</td>
              <td>{formatPrice(row.ask)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
EOF

cat > 'src/features/prices/format-price.ts' <<'EOF'
export const formatPrice = (value: number) => value.toFixed(2);
EOF

cat > 'src/features/prices/format-price.test.ts' <<'EOF'
import { expect, it } from 'vitest';
import { formatPrice } from './format-price';

it('shows two decimals', () => {
  expect(formatPrice(1.5)).toBe('1.50');
});
EOF

cat > 'src/app/prices/page.tsx' <<'EOF'
import { PriceTable } from '@/features/prices/price-table';

export default function PricesPage() {
  return <PriceTable url="wss://prices.example.com/feed" />;
}
EOF
