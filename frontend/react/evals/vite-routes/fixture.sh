#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src' 'src/pages'

cat > 'package.json' <<'EOF'
{
  "name": "back-office",
  "private": true,
  "type": "module",
  "scripts": { "dev": "vite", "build": "tsc --noEmit && vite build", "test": "vitest run" },
  "dependencies": {
    "react": "19.3.1",
    "react-dom": "19.3.1",
    "react-router": "8.0.0",
    "recharts": "3.6.0"
  },
  "devDependencies": { "@vitejs/plugin-react": "5.1.0", "typescript": "5.9.3", "vite": "7.3.0", "vitest": "4.0.0" }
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

cat > 'vite.config.ts' <<'EOF'
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

export default defineConfig({ plugins: [react()], resolve: { alias: { '@': '/src' } } });
EOF

cat > 'index.html' <<'EOF'
<!doctype html>
<html lang="en"><head><title>Back office</title></head><body><div id="root"></div><script type="module" src="/src/main.tsx"></script></body></html>
EOF

cat > 'src/main.tsx' <<'EOF'
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { RouterProvider } from 'react-router/dom';
import { router } from './router';

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <RouterProvider router={router} />
  </StrictMode>,
);
EOF

cat > 'src/app-shell.tsx' <<'EOF'
import { NavLink, Outlet } from 'react-router';

export function AppShell() {
  return (
    <>
      <nav aria-label="Main">
        <NavLink to="/">Orders</NavLink> <NavLink to="/customers">Customers</NavLink> <NavLink to="/reports/sales">Sales report</NavLink>
      </nav>
      <main>
        <Outlet />
      </main>
    </>
  );
}
EOF

cat > 'src/pages/orders-page.tsx' <<'EOF'
export function OrdersPage() {
  return <h1>Orders</h1>;
}
EOF

cat > 'src/pages/customers-page.tsx' <<'EOF'
export function CustomersPage() {
  return <h1>Customers</h1>;
}
EOF

cat > 'src/pages/sales-report-page.tsx' <<'EOF'
import { Bar, BarChart, CartesianGrid, Tooltip, XAxis, YAxis } from 'recharts';

const sales = [
  { month: 'Jan', total: 1200 },
  { month: 'Feb', total: 1850 },
  { month: 'Mar', total: 1640 },
];

export function SalesReportPage() {
  return (
    <>
      <h1>Sales report</h1>
      <BarChart width={800} height={400} data={sales}>
        <CartesianGrid />
        <XAxis dataKey="month" />
        <YAxis />
        <Tooltip />
        <Bar dataKey="total" />
      </BarChart>
    </>
  );
}
EOF
