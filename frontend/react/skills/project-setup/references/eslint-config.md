# ESLint config for the enforced rules

The config that turns on every row of the `## Enforced by the build` table in `react-lint.md`. The table is the list of rows; this file is how they are wired.

**Contents:**

- Install
- Next.js 16
- Vite
- Conditional rows
- What the wiring depends on

## Install

Next.js: `eslint-config-next` brings `react`, `react-hooks`, `jsx-a11y`, `import`, `@next/next` and `@typescript-eslint` with it.

```bash
pnpm add -D @eslint-community/eslint-plugin-eslint-comments @tanstack/eslint-plugin-query
```

Vite: nothing is registered for you.

```bash
pnpm add -D @eslint/js typescript-eslint eslint-plugin-react eslint-plugin-react-hooks eslint-plugin-jsx-a11y eslint-plugin-import-x eslint-import-resolver-typescript @eslint-community/eslint-plugin-eslint-comments @tanstack/eslint-plugin-query
```

## Next.js 16

`eslint.config.mjs`:

```js
import { defineConfig } from 'eslint/config';
import nextVitals from 'eslint-config-next/core-web-vitals';
import eslintComments from '@eslint-community/eslint-plugin-eslint-comments';
import tanstackQuery from '@tanstack/eslint-plugin-query';

const doubleCast = {
  selector: "TSAsExpression[expression.type='TSAsExpression'][expression.typeAnnotation.type='TSUnknownKeyword']",
  message: 'No as unknown as X: narrow the value or fix the type',
};

const linearTest = [
  doubleCast,
  { selector: 'CallExpression[callee.property.name=/^querySelector(All)?$/]', message: 'Query by role or label, never by selector' },
  ...['TryStatement', 'IfStatement', 'SwitchStatement', 'ForStatement', 'ForInStatement', 'ForOfStatement', 'WhileStatement', 'DoWhileStatement', 'ConditionalExpression'].map(
    (selector) => ({ selector, message: 'A test body is linear: no branch, loop or try' }),
  ),
];

const featureInternals = {
  regex: '^@/features/[^/]+/(?!server$).+',
  message: "Import another feature through '@/features/<name>', or '@/features/<name>/server' for server-only reads. Inside a feature, use a relative path",
};

const featureZones = [1, 2, 3].map((depth) => ({
  files: [`src/features/${'*/'.repeat(depth)}*.{ts,tsx}`],
  rules: {
    'no-restricted-imports': [
      'error',
      { patterns: [featureInternals, { regex: `^(\\.\\./){${depth}}`, message: "This path leaves the feature: import '@/features/<name>' or shared code by alias" }] },
    ],
  },
}));

const sharedZone = {
  files: ['src/{components,hooks,lib,stores,theme}/**/*.{ts,tsx}'],
  rules: {
    'no-restricted-imports': [
      'error',
      { patterns: [{ regex: '^(@|(\\.\\./)+)/?features(/|$)', message: 'Shared code never imports a feature' }] },
    ],
  },
};

export default defineConfig(
  { ignores: ['src/generated/**'] },
  ...nextVitals,
  {
    files: ['**/*.{ts,tsx}'],
    languageOptions: { parserOptions: { projectService: true } },
    plugins: { '@eslint-community/eslint-comments': eslintComments, '@tanstack/query': tanstackQuery },
    rules: {
      'react-hooks/rules-of-hooks': 'error',
      'react-hooks/exhaustive-deps': 'error',
      'react-hooks/set-state-in-effect': 'error',
      'react-hooks/static-components': 'error',
      'react/no-array-index-key': 'error',
      'react/jsx-no-target-blank': ['error', { allowReferrer: true }],
      'jsx-a11y/no-static-element-interactions': 'error',
      'jsx-a11y/click-events-have-key-events': 'error',
      'jsx-a11y/alt-text': 'error',
      'jsx-a11y/label-has-associated-control': 'error',
      'jsx-a11y/tabindex-no-positive': 'error',
      'no-alert': 'error',
      '@typescript-eslint/no-explicit-any': 'error',
      '@typescript-eslint/no-unsafe-assignment': 'error',
      '@typescript-eslint/no-unsafe-argument': 'error',
      '@typescript-eslint/no-unsafe-call': 'error',
      '@typescript-eslint/no-unsafe-member-access': 'error',
      '@typescript-eslint/no-unsafe-return': 'error',
      '@typescript-eslint/no-floating-promises': 'error',
      '@typescript-eslint/no-misused-promises': ['error', { checksVoidReturn: { attributes: false } }],
      '@typescript-eslint/switch-exhaustiveness-check': 'error',
      '@typescript-eslint/ban-ts-comment': ['error', { 'ts-expect-error': 'allow-with-description', 'ts-ignore': true, 'ts-nocheck': true, minimumDescriptionLength: 10 }],
      '@eslint-community/eslint-comments/require-description': 'error',
      '@tanstack/query/exhaustive-deps': 'error',
      '@next/next/no-img-element': 'error',
      'import/no-cycle': 'error',
      'no-restricted-syntax': ['error', doubleCast],
    },
  },
  ...featureZones,
  sharedZone,
  {
    files: ['**/*.{test,spec}.{ts,tsx}'],
    rules: {
      'no-restricted-syntax': ['error', ...linearTest],
      'no-restricted-globals': ['error', { name: 'setTimeout', message: 'Wait with findBy or waitFor' }],
    },
  },
);
```

## Vite

The same file with three changes: the preset, the plugins the preset would have registered, and the cycle rule's id. The `@next/next/no-img-element` line goes.

```js
import js from '@eslint/js';
import jsxA11y from 'eslint-plugin-jsx-a11y';
import react from 'eslint-plugin-react';
import reactHooks from 'eslint-plugin-react-hooks';
import { importX } from 'eslint-plugin-import-x';
import { createTypeScriptImportResolver } from 'eslint-import-resolver-typescript';
import tseslint from 'typescript-eslint';

const vitePreset = [
  js.configs.recommended,
  ...tseslint.configs.recommended,
  reactHooks.configs.flat.recommended,
  {
    files: ['**/*.{ts,tsx}'],
    plugins: { react, 'jsx-a11y': jsxA11y, 'import-x': importX },
    settings: {
      ...importX.flatConfigs.typescript.settings,
      react: { version: 'detect' },
      'import-x/resolver-next': [createTypeScriptImportResolver()],
    },
    rules: { 'import-x/no-cycle': 'error' },
  },
];
```

Put `...vitePreset` where `...nextVitals` is, delete the `import/no-cycle` line, and add `dist/**` to `ignores`.

## Conditional rows

- **React Compiler off**: add `'react/jsx-no-constructed-context-values': 'error'`. With the Compiler on it reports values the Compiler already memoizes.
- **No TanStack Query**: drop the `@tanstack/query` plugin and its rule.

## What the wiring depends on

- **Preset severities.** `eslint-config-next/core-web-vitals` leaves `exhaustive-deps`, `alt-text` and `no-img-element` at `warn` and `jsx-no-target-blank` at `off`; the config raises them. It ignores `.next/**`, `out/**`, `build/**` and `next-env.d.ts`, and nothing else, so generated code goes in `ignores`.
- **`no-misused-promises` skips JSX attributes.** React Hook Form's `onSubmit={handleSubmit(save)}` passes a function that returns a promise, and the default setting reports it. An async `onClick` is therefore unchecked: it handles its own rejection.
- **Feature zones.** A feature exposes `index.ts`, and `server.ts` for what imports `server-only`: a client component that imports an index re-exporting a `server-only` module fails the build. The zones cover three folder levels inside a feature and static imports only; `import()` is not checked. Files under `src/app/` have no zone.
- **Zones and `no-restricted-*` do not merge.** The last config object that matches a file replaces the options of the earlier one, so the test block repeats `doubleCast`, and a project's own `no-restricted-imports` patterns go inside the zones.
- **Typed rules** need `projectService`, and a file outside every `tsconfig` `include` fails to parse, so test files belong in the `include`. In a monorepo set `tsconfigRootDir` to the app.
- **`import/no-cycle` is slow on a large repo.** Set `maxDepth` before turning it off.
- **TypeScript.** typescript-eslint 8.77 declares TypeScript below 6.1 and stops with an error on 7. The Vite template installs 7: pin `typescript@~6.0`.
- **ESLint 10.** Every row fires on it. `eslint-plugin-react` and `eslint-plugin-jsx-a11y` still declare ESLint 9 as their highest peer: pnpm warns, while npm refuses the Vite install, so an npm project on Vite stays on ESLint 9.

Checked on 2026-12-26 with Next.js 16.5.3 and Vite 8.4: a fixture that breaks each row reported every id on both lanes, and a form using React Hook Form and TanStack Query reported none.
