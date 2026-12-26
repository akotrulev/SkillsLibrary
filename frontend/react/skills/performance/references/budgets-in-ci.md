# Budgets in CI

*Deep dive for [`fe-react:performance`](../SKILL.md). Read it when a project gets its first budget, or a budget fails.*

**Contents:**

- What checks what
- The size check
- What the framework already takes
- Lighthouse CI
- The workflow step
- Field data
- When a budget fails

## What checks what

| Budget | Where | Why there |
|---|---|---|
| JavaScript per route, images, fonts | the size check, on the build output | exact, the same on every run |
| LCP, CLS, TBT | Lighthouse CI, median of five throttled runs | needs a browser |
| INP, TTFB | field data only | INP needs a real user's input, and TTFB a real network and server; TBT is the lab's stand-in for INP |

The agent writes the script, the two config files and the workflow step, runs the size check once after a build, and reports the Lighthouse numbers as **unverified** until CI has run.

## The size check

`next build` no longer prints First Load JS, so the check reads the files. It needs Node 24, `@types/node` 24, and no other package. On Vite, `build.manifest: true` writes the file it reads. `<app>/scripts/check-bundle-size.mts`:

```ts
import { existsSync, globSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { gzipSync } from 'node:zlib';

type Budget = {
  routeKb: number;
  imageKb: number;
  fontFamilies: number;
  viteRoutes: string;
  exceptions: Record<string, { routeKb: number; reason: string }>;
};
type NextRoute = { route: string; firstLoadChunkPaths: string[] };
type ViteChunk = { file: string; isEntry?: boolean; isDynamicEntry?: boolean; imports?: string[] };
type RouteSize = { route: string; kb: number };

const KB = 1000;
const NEXT_STATS = '.next/diagnostics/route-bundle-stats.json';
const VITE_MANIFEST = 'dist/.vite/manifest.json';

function readJson<T>(path: string): T {
  return JSON.parse(readFileSync(path, 'utf8')) as T;
}

function gzippedKb(files: Iterable<string>): number {
  return [...files].reduce((total, file) => total + gzipSync(readFileSync(file)).length, 0) / KB;
}

function nextRoutes(): RouteSize[] {
  return readJson<NextRoute[]>(NEXT_STATS).map(({ route, firstLoadChunkPaths }) => ({
    route,
    kb: gzippedKb(firstLoadChunkPaths),
  }));
}

function viteRoutes(routesFolder: string): RouteSize[] {
  const manifest = readJson<Record<string, ViteChunk>>(VITE_MANIFEST);
  const keys = Object.keys(manifest);
  const entries = keys.filter((key) => manifest[key]?.isEntry);
  const lazyRoutes = keys.filter((key) => manifest[key]?.isDynamicEntry && key.startsWith(routesFolder));
  if (lazyRoutes.length === 0) throw new Error(`No lazy route under ${routesFolder} in ${VITE_MANIFEST}`);

  const withImports = (key: string, seen: Set<string>): Set<string> => {
    if (seen.has(key)) return seen;
    seen.add(key);
    manifest[key]?.imports?.forEach((imported) => withImports(imported, seen));
    return seen;
  };
  const measure = (route: string, roots: string[]): RouteSize => {
    const chunks = roots.reduce((seen, root) => withImports(root, seen), new Set<string>());
    return { route, kb: gzippedKb([...chunks].map((key) => join('dist', manifest[key]?.file ?? key))) };
  };

  return [measure('first route', entries), ...lazyRoutes.map((key) => measure(key, [...entries, key]))];
}

function findFiles(folders: string[], extensions: string[]): string[] {
  return folders.flatMap((folder) => globSync(extensions.map((extension) => `${folder}/**/*.${extension}`)));
}

function fontFailures(folders: string[], limit: number): string[] {
  const faces = findFiles(folders, ['css'])
    .flatMap((file) => readFileSync(file, 'utf8').match(/@font-face\s*{[^}]*}/g) ?? [])
    .filter((face) => face.includes('url('));
  const families = new Set(faces.map((face) => /font-family:\s*["']?([^;"'}]+)/.exec(face)?.[1]?.trim()));
  const oldFormats = findFiles(folders, ['ttf', 'otf', 'woff', 'eot']);

  return [
    ...(families.size > limit ? [`${families.size} font families (${[...families].join(', ')}), limit ${limit}`] : []),
    ...oldFormats.map((file) => `${file} is not woff2`),
  ];
}

const budget = readJson<Budget>('bundle-budget.json');
const isNext = existsSync('.next');
const folders = isNext ? ['.next/static', 'public'] : ['dist'];
const routes = isNext ? nextRoutes() : viteRoutes(budget.viteRoutes);

const routeFailures = routes.flatMap(({ route, kb }) => {
  const limit = budget.exceptions[route]?.routeKb ?? budget.routeKb;
  console.log(`${kb.toFixed(1).padStart(7)} KB of ${limit}  ${route}`);
  return kb > limit ? [`${route} ships ${kb.toFixed(1)} KB of JavaScript, limit ${limit}`] : [];
});
const imageFailures = findFiles(folders, ['avif', 'webp', 'png', 'jpg', 'jpeg', 'gif', 'svg'])
  .map((file) => ({ file, kb: statSync(file).size / KB }))
  .filter(({ kb }) => kb > budget.imageKb)
  .map(({ file, kb }) => `${file} is ${kb.toFixed(0)} KB, limit ${budget.imageKb}`);
const failures = [...routeFailures, ...imageFailures, ...fontFailures(folders, budget.fontFamilies)];

failures.forEach((failure) => console.error(`FAIL ${failure}`));
process.exitCode = failures.length > 0 ? 1 : 0;
```

`bundle-budget.json`. An exception names the route as the check prints it, and says why:

```json
{
  "routeKb": 150,
  "imageKb": 200,
  "fontFamilies": 2,
  "viteRoutes": "src/routes/",
  "exceptions": {
    "/reports": { "routeKb": 190, "reason": "the pivot table is the page; agreed 2026-12-26" }
  }
}
```

- **`.next/diagnostics/route-bundle-stats.json` is not documented.** Next 16.5.3 writes it with every Turbopack build. If a later version drops it, the check fails with the missing path and does not pass by accident.
- **A lazy piece that mounts at once is not counted**, on either lane: only what the route imports statically is. LCP and TBT catch that one.
- **On Next.js the image limit applies to the source file**, because the optimizer makes the small ones on request. Export the source at twice its largest width on the page.
- On Vite, `viteRoutes` is the folder of the lazy route files. A folder with none is an error, so a renamed folder cannot switch the check off.
- Add `scripts` to `include` in Vite's `tsconfig.node.json`.

## What the framework already takes

Measured with this check on 2026-12-26, gzipped, before any app code:

| | KB | Left of 150 |
|---|---|---|
| Next.js 16.5.3, an empty page | 137 | 13 |
| Vite 8.4, React 19.3 and React Router 8.5 | 99 | 51 |

So on Next.js a route stays under 150 KB only while its client components are few and small. Run the check on the empty app first. When the shared layout alone (providers, navigation) passes the limit, record the project's own `routeKb` once, as the shared size plus what a route may add, and say so in the project's documentation. A limit that fails on every route is soon switched off.

## Lighthouse CI

`lighthouserc.json` for Next.js. Lighthouse simulates a mid-range phone on a slow connection by default:

```json
{
  "ci": {
    "collect": {
      "startServerCommand": "pnpm start",
      "startServerReadyPattern": "Ready in",
      "url": ["http://localhost:3000/", "http://localhost:3000/orders"],
      "numberOfRuns": 5
    },
    "assert": {
      "assertions": {
        "largest-contentful-paint": ["error", { "maxNumericValue": 2500, "aggregationMethod": "median" }],
        "cumulative-layout-shift": ["error", { "maxNumericValue": 0.1, "aggregationMethod": "median" }],
        "total-blocking-time": ["error", { "maxNumericValue": 200, "aggregationMethod": "median" }]
      }
    },
    "upload": { "target": "filesystem", "outputDir": "lighthouse-reports" }
  }
}
```

- **`"aggregationMethod": "median"` is needed**: the default takes the best run, which hides a regression.
- `filesystem` keeps the reports private. `temporary-public-storage` puts them on a public URL.
- List one page per kind of route: the landing page, a list, a detail page.
- **The page needs its data.** With no API behind it, Lighthouse measures the failed state and passes. Start the app against the test backend, or point `url` at a preview deployment and leave `startServerCommand` out.
- A page behind sign-in needs `puppeteerScript` to sign in first, and `puppeteer` installed.

For Vite, replace the first two `collect` lines. The URLs keep `http://localhost/…`, and the port is filled in:

```json
"staticDistDir": "./dist",
"isSinglePageApplication": true,
```

## The workflow step

`.github/workflows/performance.yml`:

```yaml
name: performance
on: [pull_request]
jobs:
  budgets:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - uses: pnpm/action-setup@v6
      - uses: actions/setup-node@v7
        with:
          node-version: 24
          cache: pnpm
      - run: pnpm install --frozen-lockfile
      - run: pnpm build
      - run: node scripts/check-bundle-size.mts
      - run: pnpm dlx @lhci/cli@0.18 autorun
      - uses: actions/upload-artifact@v7
        if: ${{ !cancelled() }}
        with:
          name: lighthouse-reports
          path: lighthouse-reports
```

In Azure Pipelines the four `run` lines are `script` steps, and the reports go up with `PublishPipelineArtifact@1`.

## Field data

`web-vitals` reports INP (`onINP`) and TTFB (`onTTFB`), with LCP and CLS, from real visits. Read them at the 75th percentile, per route, phones and desktops apart. The targets are 200 ms for INP and 0.8 s for TTFB. No CI job can check them: they need an alert on the dashboard that receives them. How a client report reaches the server belongs to [`error-handling`](../../error-handling/SKILL.md).

## When a budget fails

1. Find what was added. Next.js: `pnpm next analyze --output` writes the module graph, and `pnpm next analyze` opens it for a person. Vite: [`vite.md`](vite.md).
2. Take the first that applies: make a client component a server one, make the piece lazy by the table in the skill, replace the library, remove it.
3. When what is left is needed at first paint, add an exception with its reason. Raising `routeKb` for one route hides the next one.
