---
name: animation
description: Use when animating a React UI (transitions, scroll reveals, exit and route animations, reduced motion). Triggers "fade elements in on scroll". Not for motion design (motion).
disable-model-invocation: true
---

# React — Motion

Owns the **mechanics** of animating a React UI: how a reveal, transition, exit, or route-to-route motion is actually built. The **taste** — whether a surface should animate at all, and what the orchestrated moment *is* — belongs to [`design/visual-identity`](../../../../design/visual-identity/SKILL.md). Decide the intent there; implement it here. The general standards (cleanup, stable keys, `'use client'` on the leaf, reduced motion, `transform`/`opacity` only) are the fe-react rule files `react.md` and `react-styling.md` (`.claude/rules/fe-react/` in the project, or `frontend/react/skills/rules/` until `/fe-react:rules` installs them).

**The motion catalog is not decided here either.** *What* the motion is — the product-wide intensity tier, the preset for each trigger, and its duration, easing, do/don't and teardown obligation — comes from [`design/motion`](../../../../design/motion/SKILL.md), backed by the `design:corpus` corpus, **which is the source of truth for those values.** Take the numbers verbatim; this skill decides only how they are built. CSS is preferred wherever it reaches the same duration, easing and reduced-motion behavior; what it cannot reach (scroll-scrub pinning, split-text reveals, pointer-follow) is why the corpus specifies GSAP for the Complex tier.

**House bias: CSS first, then `<ViewTransition>`, a JS animation library last.** CSS transitions, keyframes and scroll-driven animations run on the compositor, ship no JS and survive re-renders. React's `<ViewTransition>` covers what CSS alone cannot: an element that leaves, one that turns into another, a route change. Reach for a JS library (`motion`) only for gesture-follow, spring physics, layout tweening that must be interruptible, or exit animations below React 19.3.

**Version rule.** CSS transitions, keyframes and scroll-driven animations are browser capabilities, the same in every React major. **`<ViewTransition>` and `addTransitionType` are stable since React 19.3** ([post](https://react.dev/blog/2026/09/09/react-19-3)); Next.js 16 runs them with **no configuration**, so add no `experimental.viewTransition` flag. On React 19.2 or 18 use `motion` for exits. `animation-timeline` has worked in the latest version of every browser engine only since October 2026, so it always sits in `@supports`.

## The technique decision

```
What triggers the motion?
  A state class flips, or an element MOUNTS (enter only)
    → CSS transition / @keyframes in a *.module.css. Cheapest, no JS.
  A one-shot entrance sequence when a list first renders
    → CSS @keyframes + animation, staggered via animation-delay from a --i index. No JS.
  The element scrolling into the viewport
    → CSS animation-timeline: view()  (declarative, compositor), inside @supports
      └ entering must run JS? → IntersectionObserver hook
  An element LEAVING the DOM (exit / list removal), or one that becomes another
    → React removes the node at once — CSS alone can't animate a gone node.
      React 19.3+ → <ViewTransition>. Older → `motion` <AnimatePresence>.
  Navigating between routes/pages
    → <ViewTransition> in the App Router; CSS @view-transition for full page loads
  Physics, gesture-follow, interruptible layout tween, spring feel
    → `motion`, in a 'use client' component
```

| Technique | JS lib? | Use for | Cost |
|---|---|---|---|
| **CSS transition** | No | State-class flips, hover/press, show (mount) | ~none; the default |
| **CSS `@keyframes` + `animation-delay`** | No | One-shot entrance / staggered reveals | Runs on mount regardless of viewport |
| **CSS `animation-timeline: view()`** | No | Scroll-triggered reveals (opacity/transform) | `@supports`; without it the content is simply there |
| **IntersectionObserver hook** | No lib (built-in) | Entering the viewport must run JS (load the next page, analytics) | `useEffect` + ref + `disconnect()` cleanup |
| **React `<ViewTransition>`** | Built-in (19.3+) | Enter/exit/shared/route, under a transition, Suspense or `useDeferredValue` | Unsupported browsers swap at once |
| **`@view-transition` (CSS)** | No | Crossfade between full page loads | Does nothing on a `<Link>` navigation |
| **`motion`** | Yes | Gesture, spring, interruptible layout, exits below 19.3 | Client bundle; `'use client'` |

## `prefers-reduced-motion` is a hard floor, not a nicety

Every animation this skill produces must degrade to *no motion* (or a near-instant opacity change) when the user asks for it (WCAG 2.3.3, and a `design/visual-identity` quality-floor rule). **Nothing does it for you**: not the browser for a scroll-driven animation or a view transition, not React for `<ViewTransition>`, not `motion` by default. Every technique carries its own guard:

| Technique | Guard |
|---|---|
| Transition, `@keyframes`, `animation-timeline` | written inside `@media (prefers-reduced-motion: no-preference)`; the resting state outside needs no override |
| `<ViewTransition>` | your classes inside `no-preference`, **and** the `reduce` block below, because the browser's own crossfade and movement run without any CSS of yours |
| `@view-transition` | the rule itself inside `no-preference` |
| `motion` | `<MotionConfig reducedMotion="user">` at the top of the animated island: it drops transforms and keeps opacity |
| JS that scrolls or moves something | read `matchMedia('(prefers-reduced-motion: reduce)')` when it runs |

```css
/* src/app/globals.css, once per app that uses view transitions */
@media (prefers-reduced-motion: reduce) {
  ::view-transition-group(*),
  ::view-transition-old(*),
  ::view-transition-new(*) {
    animation-duration: 0s !important;
    animation-delay: 0s !important;
  }
}
```

An entrance keeps the visible state as the resting one, so an element is never stuck hidden:

```css
@keyframes rise {
  from { opacity: 0; transform: translateY(12px); }
}

@media (prefers-reduced-motion: no-preference) {
  .card { animation: rise .5s ease-out both; }
}
```

## Staggered entrance reveals — CSS only

A page-load sequence is the highest-value motion and needs **zero JS**: one keyframe, and an incrementing `animation-delay` per item. Drive the delay from the map index with a CSS custom property so it works for any `.map()` without per-item classes:

```tsx
import type { CSSProperties } from 'react';
import styles from './ItemList.module.css';

export function ItemList({ items }: { items: readonly { id: string; name: string }[] }) {
  return (
    <ul>
      {items.map((item, index) => (
        <li key={item.id} className={styles.reveal} style={{ '--i': index } as CSSProperties}>
          {item.name}
        </li>
      ))}
    </ul>
  );
}
```
```css
@media (prefers-reduced-motion: no-preference) {
  .reveal {
    animation: rise .45s ease-out both;
    animation-delay: calc(min(var(--i), 8) * 60ms);
  }
}
```

- **`key` is the stable domain id, not the array index** — the index only feeds the *visual* delay via `--i`; using it as `key` is the re-render bug the core rules forbid.
- **Cap the stagger.** Beyond ~8–10 items the tail feels sluggish — the `min(var(--i), 8)` clamp keeps late rows from lagging.
- A `@keyframes` entrance fires on **mount regardless of viewport**; if items are below the fold, use the scroll technique so the reveal happens when they're actually seen.
- `@keyframes` names are local to a CSS Module: `rise` is declared in the same file that uses it.
- Keep the keyframe animating **`opacity`/`transform` only** — animating layout properties (`height`, `top`, `margin`, `width`) causes reflow jank on every frame.

## Scroll-triggered reveals

**Prefer CSS scroll-driven animations** — declarative, compositor-run, no cleanup, and they work inside a Server Component (no `'use client'`):

```css
@media (prefers-reduced-motion: no-preference) {
  @supports (animation-timeline: view()) {
    .onScroll {
      animation: rise linear both;
      animation-timeline: view();
      animation-range: entry 0% entry 40%;
    }
  }
}
```

**`animation-timeline` comes after the `animation` shorthand**, which resets it. In the other order the element animates on load instead of on scroll.

**When entering the viewport must run JS** (load the next page, fire an analytics beacon), use an IntersectionObserver hook in a `'use client'` component:

```tsx
// src/hooks/useInView.ts
import { useEffect, useEffectEvent, useRef, useState } from 'react';

export function useInView<T extends Element>(onEnter?: () => void) {
  const ref = useRef<T>(null);
  const [inView, setInView] = useState(false);
  const enter = useEffectEvent(() => {
    setInView(true);
    onEnter?.();
  });

  useEffect(() => {
    const element = ref.current;
    if (!element) return;
    const observer = new IntersectionObserver((entries) => {
      if (!entries.some((entry) => entry.isIntersecting)) return;
      observer.disconnect();
      enter();
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  return { ref, inView };
}
```

- `useEffectEvent` needs React 19.2. On 18, keep the callback in a ref that an effect updates.
- **Disconnect in the cleanup**: an observer that outlives the component is the same leak [`realtime`](../realtime/SKILL.md) warns about.
- **Hide nothing on `inView` alone.** Content that starts at `opacity: 0` stays invisible when the script fails and for reduced motion; put the hidden state inside the `no-preference` query.

## Exit animations — React's headline motion gap

This is the one thing CSS **cannot** do alone in React, and the most common motion mistake. When you remove an item from state, React removes its node in the same commit — it's gone from the DOM before any CSS transition can play.

**React 19.3+: `<ViewTransition>`.** The browser snapshots before and after and animates the difference:

```tsx
// src/features/notes/NoteList.tsx
'use client';
import { startTransition, useState, ViewTransition } from 'react';

type Note = { id: string; text: string };

export function NoteList({ initialNotes }: { initialNotes: readonly Note[] }) {
  const [notes, setNotes] = useState(initialNotes);

  function dismiss(id: string) {
    startTransition(() => setNotes((current) => current.filter((note) => note.id !== id)));
  }

  return (
    <ul data-testid="Notes.List">
      {notes.map((note) => (
        <ViewTransition key={note.id} exit="note-exit">
          <li>
            {note.text}
            <button type="button" onClick={() => dismiss(note.id)} data-testid="Notes.List.Dismiss">
              Dismiss {note.text}
            </button>
          </li>
        </ViewTransition>
      ))}
    </ul>
  );
}
```

```css
/* src/app/globals.css */
@keyframes fade-out { to { opacity: 0; } }

@media (prefers-reduced-motion: no-preference) {
  ::view-transition-old(.note-exit) { animation: fade-out .2s ease both; }
}
```

- **It runs only for a transition**: `startTransition`, a Suspense reveal or `useDeferredValue`. A plain `setNotes` removes the item with no animation.
- **`<ViewTransition>` sits outside the element**, with no DOM node between it and the component that comes or goes; inside the `<li>` its `enter` and `exit` never fire.
- **`key` is the stable domain id**, and a `name` for a shared element is unique in the whole app (`order-${id}`).
- The classes are global (`::view-transition-*` hangs on the document), so they live in `globals.css`, not in a CSS Module.

**Below 19.3: `motion`.** `AnimatePresence` keeps the leaving node mounted until its `exit` has finished:

```tsx
// src/features/notes/NoteList.tsx
'use client';
import { AnimatePresence, motion, MotionConfig } from 'motion/react';

type Note = { id: string; text: string };

export function NoteList({ notes }: { notes: readonly Note[] }) {
  return (
    <MotionConfig reducedMotion="user">
      <ul data-testid="Notes.List">
        <AnimatePresence>
          {notes.map((note) => (
            <motion.li
              key={note.id}
              initial={{ opacity: 0, y: 8 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: -8 }}
            >
              {note.text}
            </motion.li>
          ))}
        </AnimatePresence>
      </ul>
    </MotionConfig>
  );
}
```

Don't hand-roll a "delay unmount with a `setTimeout`": it leaks timers.

## Route / page transitions

**App Router: `<ViewTransition>`.** `<Link>`, `router.push` and `router.replace` are transitions, so one around the page's content animates by itself. For a direction, name the kind of navigation on the link and match it in the page:

```tsx
<Link href={`/orders/${order.id}`} transitionTypes={['nav-forward']} data-testid="Orders.Grid.Row.Open">
  {order.reference}
</Link>
```

```tsx
// src/app/orders/[id]/page.tsx
import { ViewTransition } from 'react';
import { OrderDetail } from '@/features/orders';

export default function OrderPage({ params }: PageProps<'/orders/[id]'>) {
  return (
    <ViewTransition
      default="none"
      enter={{ 'nav-forward': 'slide-in', default: 'none' }}
      exit={{ 'nav-back': 'slide-out', default: 'none' }}
    >
      <OrderDetail params={params} />
    </ViewTransition>
  );
}
```

```css
/* src/app/globals.css */
@keyframes slide-in { from { opacity: 0; transform: translateX(24px); } }
@keyframes slide-out { to { opacity: 0; transform: translateX(24px); } }

@media (prefers-reduced-motion: no-preference) {
  ::view-transition-new(.slide-in) { animation: slide-in .2s ease both; }
  ::view-transition-old(.slide-out) { animation: slide-out .2s ease both; }
}
```

- `default="none"` keeps every other update on the page still.
- **The browser's Back and Forward buttons play no animation**, so a direction must never carry meaning by itself.
- **Shared element:** the same `name` on both pages (`<ViewTransition name={`order-${id}`}>`) morphs one into the other.
- The pattern catalogue (Suspense reveal, list reorder, directional nav) is in [`frontend/react/bundled/view-transitions`](../../bundled/view-transitions/SKILL.md). Its advice to install a canary React outside Next.js predates 19.3.

**Full page loads** (a multi-page site, not `<Link>`): one rule, itself inside the guard.

```css
@media (prefers-reduced-motion: no-preference) {
  @view-transition { navigation: auto; }
}
```

A browser without the API swaps at once. **No JS fallback is needed.**

## When is motion worth a JS library?

Almost never for entrance, scroll, exit or route cases. Pay for `motion` only when:
- the motion is **imperative** — gesture-follow, drag, spring physics, parallax with JS values, **or**
- a **layout tween must be interruptible** — the user can act again before it ends (`motion`'s `layout` prop), **or**
- the project is **below React 19.3** and needs an exit animation.

Anything using `motion` is a **Client Component** (`'use client'`) and adds to the bundle — keep it at the leaf, not the layout ([`performance`](../performance/SKILL.md): push client boundaries down). A whole page wrapped in `motion` to fade one card in is the wrong layer — move it to a CSS keyframe.

## Validation

- **Every animation has its guard.** `git grep -nE 'animation(-timeline)?:|@view-transition|transition:' -- '*.css'`: each hit sits inside a `no-preference` query, or changes only colour or opacity. An app with a `<ViewTransition>` has the `reduce` block in `globals.css`, and every `motion` island has `<MotionConfig reducedMotion="user">`.
- **Only `opacity` and `transform`** in the keyframes: no `height`, `width`, `top` or `margin`.
- **Each `animation-timeline` follows its `animation` shorthand** and sits in `@supports`.
- **Tests:** a dismissed item leaves the list and the others stay; the observer hook, with `IntersectionObserver` stubbed, calls back once and disconnects on entering and on unmount.
- How it looks, whether it is smooth, and the behaviour with Reduce Motion switched on in the system are **unverified** unless an end-to-end test emulates them.
