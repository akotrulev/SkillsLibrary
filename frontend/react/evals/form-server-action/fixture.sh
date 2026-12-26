#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/app/orders' 'src/lib'

cat > 'package.json' <<'EOF'
{
  "name": "orders-app",
  "private": true,
  "scripts": { "dev": "next dev", "build": "next build", "lint": "eslint", "typecheck": "tsc --noEmit", "test": "vitest run" },
  "dependencies": {
    "zod": "4.3.0",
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

cat > 'next.config.ts' <<'EOF'
import type { NextConfig } from 'next';

const nextConfig: NextConfig = { cacheComponents: true };

export default nextConfig;
EOF

cat > 'src/lib/auth.ts' <<'EOF'
import 'server-only';
import { cookies } from 'next/headers';

export type Session = { userId: string };

/** Returns null when nobody is signed in. */
export async function getSession(): Promise<Session | null> {
  const userId = (await cookies()).get('session')?.value;
  return userId ? { userId } : null;
}
EOF

cat > 'src/lib/orders.ts' <<'EOF'
import 'server-only';
import { cacheTag } from 'next/cache';

export type NewOrder = { customerEmail: string; productCode: string; quantity: number; note?: string };
export type Order = NewOrder & { id: string; placedBy: string };

const apiUrl = process.env.ORDERS_API_URL;

export async function listOrders(): Promise<Order[]> {
  'use cache';
  cacheTag('orders');
  const response = await fetch(`${apiUrl}/orders`);
  if (!response.ok) throw new Error(`GET /orders answered ${response.status}`);
  return response.json();
}

export async function saveOrder(order: NewOrder, placedBy: string): Promise<Order> {
  const response = await fetch(`${apiUrl}/orders`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ ...order, placedBy }),
  });
  if (!response.ok) throw new Error(`POST /orders answered ${response.status}`);
  return response.json();
}
EOF

cat > 'src/app/orders/page.tsx' <<'EOF'
import { Suspense } from 'react';
import { listOrders } from '@/lib/orders';

async function OrderList() {
  const orders = await listOrders();
  return (
    <ul data-testid="Orders.List">
      {orders.map((order) => (
        <li key={order.id}>{order.productCode} × {order.quantity}</li>
      ))}
    </ul>
  );
}

export default function OrdersPage() {
  return (
    <>
      <h1>Orders</h1>
      <Suspense fallback={<p>Loading orders…</p>}>
        <OrderList />
      </Suspense>
    </>
  );
}
EOF
