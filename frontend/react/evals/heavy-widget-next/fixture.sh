#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/app' 'src/app/snippets' 'src/features/snippets' 'src/lib'

cat > 'package.json' <<'EOF'
{
  "name": "orders-app",
  "private": true,
  "scripts": { "dev": "next dev", "build": "next build", "lint": "eslint", "typecheck": "tsc --noEmit", "test": "vitest run" },
  "dependencies": {
    "@uiw/react-codemirror": "4.25.0",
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

cat > 'src/lib/snippets.ts' <<'EOF'
import 'server-only';

export type Snippet = { id: string; title: string; code: string };

export async function getSnippet(): Promise<Snippet> {
  return { id: 's1', title: 'Debounce', code: 'export const debounce = () => {};' };
}
EOF

cat > 'src/features/snippets/code-editor.tsx' <<'EOF'
'use client';

import CodeMirror from '@uiw/react-codemirror';

const modifierKey = window.navigator.platform.startsWith('Mac') ? '⌘' : 'Ctrl';

export function CodeEditor({ initialCode }: { initialCode: string }) {
  return (
    <section aria-label="Code editor">
      <CodeMirror value={initialCode} height="400px" />
      <p>{modifierKey}+S saves</p>
    </section>
  );
}
EOF

cat > 'src/app/snippets/page.tsx' <<'EOF'
import { getSnippet } from '@/lib/snippets';

export default async function SnippetPage() {
  const snippet = await getSnippet();
  return (
    <article>
      <h1>{snippet.title}</h1>
      <pre>{snippet.code}</pre>
    </article>
  );
}
EOF
