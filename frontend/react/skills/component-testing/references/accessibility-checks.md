# Accessibility checks in component tests

*Deep dive for [`fe-react:component-testing`](../SKILL.md). Read it when the change adds or edits a form, a dialog, a menu, a data region or a shared component.*

**Contents:**

- The check
- Which component gets one
- What it cannot see
- Traps
- Test of the check itself

axe reads the rendered HTML and reports missing names, broken ARIA and wrong structure. The first check in a file takes about 50 ms and the next ones about 10 ms, so it runs with the component's other tests and needs no browser.

## The check

`axe-core` is the only package. A project that already has `jest-axe` or `vitest-axe` keeps it.

```bash
pnpm add -D axe-core
```

```ts
// src/test/accessibility-violations.ts
import axe from 'axe-core';

const NOT_DECIDABLE_HERE = {
  'color-contrast': { enabled: false },
  region: { enabled: false },
};

/** One line per broken rule and element. Starts at `document.body`, because dialogs and menus render outside the component. */
export async function accessibilityViolations(root: Element = document.body): Promise<string[]> {
  const { violations } = await axe.run(root, { rules: NOT_DECIDABLE_HERE });
  return violations.flatMap(({ id, help, nodes }) => nodes.map(({ html }) => `${id}: ${help}: ${html}`));
}
```

`color-contrast` needs real layout, and jsdom has none. `region` asks for landmarks, which belong to the page and not to one component. Turn off no other rule. A rule that is wrong for one case is fixed in the markup or reported.

An empty list is the expected value, so a failure prints the rule and the element:

```tsx
// src/features/orders/OrderForm.accessibility.test.tsx
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { accessibilityViolations } from '@/test/accessibility-violations';
import { OrderForm } from './OrderForm';

test('Should_HaveNoViolations_When_TheFormIsAtRest', async () => {
  render(<OrderForm onSubmit={vi.fn()} />);

  expect(await accessibilityViolations()).toEqual([]);
});

test('Should_HaveNoViolations_When_AFieldIsRejected', async () => {
  const user = userEvent.setup();
  render(<OrderForm onSubmit={vi.fn()} />);

  await user.click(screen.getByRole('button', { name: 'Create order' }));
  await screen.findByText('Enter a valid email');

  expect(await accessibilityViolations()).toEqual([]);
});
```

## Which component gets one

**One check per state that changes the markup**, not one per component: most defects sit in the state nobody opened.

| Component | States to check |
|---|---|
| Form | at rest; with every error shown |
| Dialog, menu, combobox, tabs | open |
| Data region | loaded; failed; empty |
| Shared component (`src/components/`) | each variant that renders other elements |
| Static markup, a wrapper that only passes props on | none |

A page made of checked components needs no check of its own here: the page scan below covers it.

## What it cannot see

| Not seen | Why | Who covers it |
|---|---|---|
| Contrast, target size, zoom, forced colours | no layout and no stylesheet in jsdom | the token contrast test in [`accessibility`](../../accessibility/SKILL.md); the QA scan |
| What a CSS class hides | the class does nothing here, so hidden text counts as visible | the QA scan |
| Keyboard use, focus order, where focus goes | axe presses no key | the keyboard, focus and name tests in the Validation section of [`accessibility`](../../accessibility/SKILL.md) |
| Landmarks, heading order across the page, page title | one component is not a page | the QA scan |
| Whether a name or an `alt` makes sense | axe checks that it is there | a person |

The QA scan is the `accessibility-testing` skill of the project's QA plugin, which runs axe in a real browser. **No violations here is not "accessible"**: report the rows above as unverified until that scan ran.

## Traps

- **Fake timers:** axe waits on a timer, so the check hangs until the test times out. Every later check in the file then fails with "Axe is already running". Call `vi.useRealTimers()` first.
- **`test.concurrent` or `Promise.all`:** axe refuses a second run while one is active.
- **happy-dom:** older versions broke axe. If a check throws there, put `// @vitest-environment jsdom` at the top of the file.
- **Too early:** wait for the state with `findBy*` first. A check on the loading state passes and says nothing about the loaded one.
- **`vitest-axe` and `@chialab/vitest-axe`** add a `toHaveNoViolations` matcher. Their types do not match Vitest 5, so `tsc` rejects the call.

## Test of the check itself

```ts
// src/test/accessibility-violations.test.ts
import { afterEach, expect, test } from 'vitest';
import { accessibilityViolations } from './accessibility-violations';

afterEach(() => document.body.replaceChildren());

test('Should_NameTheRuleAndTheElement_When_AnInputHasNoLabel', async () => {
  document.body.innerHTML = '<input type="text">';

  expect(await accessibilityViolations()).toEqual(['label: Form elements must have labels: <input type="text">']);
});

test('Should_StaySilent_When_TheTextCannotBeRead', async () => {
  document.body.innerHTML = '<p style="color: #fff; background: #fff">Total due</p>';

  expect(await accessibilityViolations()).toEqual([]);
});
```

The second test records the blind spot: white text on white passes.
