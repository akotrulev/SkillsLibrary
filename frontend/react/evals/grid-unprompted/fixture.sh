#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/app/orders' 'src/features/orders'

cat > 'package.json' <<'EOF'
{
  "name": "orders-app",
  "private": true,
  "scripts": { "dev": "next dev", "build": "next build", "lint": "eslint", "typecheck": "tsc --noEmit", "test": "vitest run" },
  "dependencies": {
    "@tanstack/react-query": "5.90.0",
    "@tanstack/react-table": "9.0.0",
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
import { Providers } from './providers';
import './globals.css';

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body className="mx-auto max-w-4xl p-6">
        <nav aria-label="Main" className="mb-6 flex gap-4">
          <Link href="/">Home</Link>
        </nav>
        <main>
          <Providers>{children}</Providers>
        </main>
      </body>
    </html>
  );
}
EOF

cat > 'src/features/orders/api.ts' <<'EOF'
export type Order = { id: string; reference: string; customer: string; placedAt: string; totalMinor: number; currency: string };
export type SortColumn = 'reference' | 'customer' | 'placedAt' | 'totalMinor';
export type OrdersQuery = { page?: number; pageSize?: number; sortBy?: SortColumn; descending?: boolean };
export type OrdersPage = { items: Order[]; totalCount: number };

/** Pages count from 1. Without `pageSize` the server returns every order. */
export async function fetchOrders(query: OrdersQuery = {}): Promise<OrdersPage> {
  const params = new URLSearchParams(
    Object.entries(query).filter(([, value]) => value !== undefined).map(([name, value]) => [name, String(value)]),
  );
  const response = await fetch(`/api/orders?${params}`);
  if (!response.ok) throw new Error(`GET /api/orders answered ${response.status}`);
  return response.json();
}
EOF

cat > 'src/app/providers.tsx' <<'EOF'
'use client';

import { useState, type ReactNode } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';

export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(() => new QueryClient());
  return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
}
EOF

cat > 'src/app/orders/page.tsx' <<'EOF'
export default function OrdersPage() {
  return <h1>Orders</h1>;
}
EOF
