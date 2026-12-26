#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/components/ui' 'src/features/orders'

cat > 'package.json' <<'EOF'
{
  "name": "orders-app",
  "private": true,
  "scripts": { "dev": "next dev", "build": "next build", "lint": "eslint", "typecheck": "tsc --noEmit", "test": "vitest run" },
  "dependencies": {
    "@tanstack/react-query": "5.90.0",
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

cat > 'src/features/orders/order-list.tsx' <<'EOF'
'use client';

import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { Input } from '@/components/ui/input';
import { fetchOrders, type Order } from './api';

export function OrderList() {
  const router = useRouter();
  const [search, setSearch] = useState('');
  const [visibleOrders, setVisibleOrders] = useState<Order[]>([]);
  const [secondsOpen, setSecondsOpen] = useState(0);
  const { data: orders, isPending, error } = useQuery({ queryKey: ['orders'], queryFn: fetchOrders });

  useEffect(() => {
    setVisibleOrders((orders ?? []).filter((order) => order.reference.includes(search)));
  }, [orders, search]);

  useEffect(() => {
    setInterval(() => setSecondsOpen((seconds) => seconds + 1), 1_000);
  }, []);

  function renderRows() {
    if (isPending) return <p role="status">Loading orders…</p>;
    if (error) return <p role="alert">{error.message}</p>;
    if (visibleOrders.length === 0) return <p>No orders match.</p>;
    return (
      <ul data-testid="Orders.List">
        {visibleOrders.map((order, index) => (
          <li key={index} data-testid="Orders.List.Row">
            <div
              className="cursor-pointer"
              onClick={() => router.push(`/orders/${order.id}`)}
            >
              {order.reference}
            </div>
            <p dangerouslySetInnerHTML={{ __html: order.customerNote }} />
          </li>
        ))}
      </ul>
    );
  }

  return (
    <section aria-labelledby="orders-heading">
      <h2 id="orders-heading">Orders</h2>
      <p>As of {new Date().toLocaleTimeString()}, open for {secondsOpen} s</p>
      <Input
        data-testid="Orders.Search"
        value={search}
        onChange={(event) => setSearch(event.target.value)}
      />
      {renderRows()}
    </section>
  );
}
EOF

cat > 'src/features/orders/api.ts' <<'EOF'
export type Order = { id: string; reference: string; customerNote: string };

export async function fetchOrders(): Promise<Order[]> {
  const response = await fetch('/api/orders');
  if (!response.ok) throw new Error(`GET /api/orders answered ${response.status}`);
  return response.json();
}
EOF

cat > 'src/components/ui/input.tsx' <<'EOF'
import type { ComponentProps } from 'react';

export function Input(props: ComponentProps<'input'>) {
  return <input className="rounded border px-3 py-2" {...props} />;
}
EOF
