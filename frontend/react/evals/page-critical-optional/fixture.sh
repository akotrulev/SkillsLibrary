#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/app/orders/[orderId]' 'src/lib'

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

cat > 'src/lib/api.ts' <<'EOF'
import 'server-only';

export type Order = { id: string; reference: string; status: 'open' | 'shipped' | 'cancelled'; totalMinor: number; currency: string };
export type Product = { id: string; name: string; href: string };

async function get<T>(path: string): Promise<T> {
  const response = await fetch(`${process.env.API_URL}${path}`, { cache: 'no-store' });
  if (!response.ok) throw new Error(`GET ${path} answered ${response.status}`);
  return response.json();
}

export const getOrder = (orderId: string) => get<Order>(`/orders/${orderId}`);

export const getRecommendations = (orderId: string) => get<Product[]>(`/orders/${orderId}/recommendations`);
EOF

cat > 'src/app/orders/[orderId]/page.tsx' <<'EOF'
import { OrderPage } from '@/features/orders/order-page';

export default async function Page({ params }: { params: Promise<{ orderId: string }> }) {
  const { orderId } = await params;
  return <OrderPage orderId={orderId} />;
}
EOF

cat > 'src/app/orders/[orderId]/loading.tsx' <<'EOF'
export default function Loading() {
  return <div role="status" className="h-40 animate-pulse rounded bg-neutral-200">Loading the order…</div>;
}
EOF

cat > 'src/app/orders/[orderId]/error.tsx' <<'EOF'
'use client';

export default function OrderError({ reset }: { error: Error; reset: () => void }) {
  return (
    <div role="alert">
      <h1>We could not load this order</h1>
      <button type="button" onClick={reset}>Try again</button>
    </div>
  );
}
EOF
