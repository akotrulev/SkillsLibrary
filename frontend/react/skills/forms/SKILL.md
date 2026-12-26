---
name: forms
description: Use when building or fixing a React form (React Hook Form + Zod, Server Actions, server-error mapping, wizards). Triggers "build a form for X", "validate with Zod". Not for state (state-management).
disable-model-invocation: true
---

# React — Forms

House pattern: **React Hook Form (RHF) + Zod**, with a **Server Action lane** for App Router writes, server errors mapped onto the right fields, accessibility built in, and typed input that survives every failure.

**Version rule:** read the React, Next and Zod majors first. `useActionState`, `useOptimistic` and Server Actions need React 19 and the App Router. On React 18 or a Vite SPA use the RHF lane throughout. The samples are Zod 4; where Zod 3 differs, the call is given beside it.

| Zod 4 | Zod 3 |
|---|---|
| `z.email('…')`, `z.iso.date()` | `z.string().email('…')`, `z.string().date()` |
| `z.flattenError(error).fieldErrors` | `error.flatten().fieldErrors` |
| `{ error: '…' }` in a refinement | `{ message: '…' }` |
| `z.object({ ...A.shape, ...B.shape })` | the same, or `A.merge(B)` |

The Zod 3 forms still run on 4, where they are deprecated.

## Which lane?

```
Next.js App Router + the mutation is a plain server write (create/update/delete)?
  → Server Action lane: <form action={fn}> + useActionState. No client fetch, no API route.
Rich client-side interactivity (live cross-field rules, dynamic arrays, wizard, 3rd-party controls)?
  → RHF + Zod lane: full control, instant client validation.
Both? RHF for the client UX, and the action called inside handleSubmit. The action still checks everything.
Vite SPA (no server)?
  → RHF + Zod, submit via a TanStack Query useMutation.
```

## Shared foundation — the Zod schema

One schema per form, its type **inferred**, used by the client resolver and by the server:

```ts
// src/features/orders/order.schema.ts
import { z } from 'zod';

export const HANDLING = ['gift', 'fragile'] as const;
export const CreateOrderSchema = z.object({
  customerEmail: z.email('Enter a valid email'),
  quantity: z.coerce.number().int().min(1, 'At least 1 item').max(100, 'Max 100 items'),
  handling: z.array(z.enum(HANDLING)),
});
export type CreateOrderInput = z.infer<typeof CreateOrderSchema>;
```

`z.coerce.number()` accepts the strings a form sends. In Zod 4 its *input* type is `unknown`, so a form holds `z.input` and a handler receives `z.output`, as below.

## RHF + Zod lane

```tsx
// src/features/orders/OrderForm.tsx
'use client';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { toAppError } from '@/lib/app-error';
import { CreateOrderSchema, type CreateOrderInput } from './order.schema';

type OrderFormValues = z.input<typeof CreateOrderSchema>;

export function OrderForm({ onSubmit }: { onSubmit: (order: CreateOrderInput) => Promise<void> }) {
  const { register, handleSubmit, setError, reset, formState } =
    useForm<OrderFormValues, unknown, CreateOrderInput>({
      resolver: zodResolver(CreateOrderSchema),
      defaultValues: { customerEmail: '', quantity: 1, handling: [] },
      mode: 'onBlur',
    });
  const { errors, isSubmitting } = formState;
  const [saved, setSaved] = useState(false);

  const save = async (order: CreateOrderInput) => {
    setSaved(false);
    try {
      await onSubmit(order);
      reset();
      setSaved(true);
    } catch (error) {
      const { message, details } = toAppError(error);
      const fields = CreateOrderSchema.keyof().options.filter((field) => details.fieldErrors?.[field]);
      fields.forEach((field, index) =>
        setError(field, { type: 'server', message: details.fieldErrors?.[field]?.join(', ') }, { shouldFocus: index === 0 }));
      if (fields.length === 0) setError('root', { type: 'server', message });
    }
  };

  return (
    <form onSubmit={handleSubmit(save)} noValidate aria-busy={isSubmitting} data-testid="OrderForm">
      <label htmlFor="email">Email</label>
      <input id="email" type="email" data-testid="OrderForm.Email" {...register('customerEmail')}
        aria-invalid={!!errors.customerEmail}
        aria-describedby={errors.customerEmail ? 'email-error' : undefined} />
      {errors.customerEmail && <p id="email-error" role="alert">{errors.customerEmail.message}</p>}
      {errors.root && <p role="alert">{errors.root.message}</p>}
      <button type="submit" disabled={isSubmitting} data-testid="OrderForm.Submit">
        {isSubmitting ? 'Saving…' : 'Create order'}
      </button>
      {saved && <p role="status">Saved.</p>}
    </form>
  );
}
```

- RHF is **uncontrolled**: it reads inputs through a `ref` and does not re-render the form on each keystroke. Don't replace it with a `useState` per field.
- RHF focuses the first field its own validation rejects. A server error needs `shouldFocus`.
- `saved` is the form's own state because `reset()` inside the handler also clears RHF's `isSubmitSuccessful`.
- `details.fieldErrors` is the `errors` map of the API's `ProblemDetails`, carried by the request helper's `AppError` ([`data-fetching`](../data-fetching/SKILL.md)). A field error goes on its field. The root error is for a failure no field owns.

## Server Action lane

The action is a public endpoint, whoever renders the form: it authenticates, parses, authorizes, writes, invalidates and returns, in that order. Protecting the page does not protect it.

```ts
// src/features/orders/order-form.actions.ts
'use server';
import { updateTag } from 'next/cache';
import { redirect } from 'next/navigation';
import { z } from 'zod';
import { getCurrentUser } from '@/features/auth/server';
import { logger } from '@/lib/logger';
import { CreateOrderSchema, type CreateOrderInput } from './order.schema';
import { ordersRepository } from './repository';

export type OrderFormState = {
  submitted: FormData | null;
  errors: Partial<Record<keyof CreateOrderInput | 'root', string>>;
};

export async function createOrder(_previous: OrderFormState, submitted: FormData): Promise<OrderFormState> {
  const user = await getCurrentUser();
  if (!user) return { submitted, errors: { root: 'Your session ended. Sign in again, then resubmit.' } };

  const parsed = CreateOrderSchema.safeParse({
    ...Object.fromEntries(submitted),
    handling: submitted.getAll('handling'),
  });
  if (!parsed.success) {
    const { fieldErrors } = z.flattenError(parsed.error);
    return {
      submitted,
      errors: {
        customerEmail: fieldErrors.customerEmail?.[0],
        quantity: fieldErrors.quantity?.[0],
        handling: fieldErrors.handling?.[0],
      },
    };
  }

  if (!user.permissions.includes('orders:create'))
    return { submitted, errors: { root: 'You do not have permission to create orders.' } };

  try {
    await ordersRepository.create({ ...parsed.data, ownerId: user.id });
  } catch (error) {
    logger.error({ error }, 'create order failed');
    return { submitted, errors: { root: 'The order was not saved. Try again.' } };
  }

  updateTag('orders');
  redirect('/orders');
}
```

- **Every failure returns `submitted`.** React resets uncontrolled fields when an action returns, also when it returns an error, so the values go back through `defaultValue`. Leave a password or a card number out of what is returned.
- **`Object.fromEntries` keeps only the last value of a repeated name.** Checkbox groups and multi-selects are read with `getAll`.
- An expired session returns a root error instead of a redirect, so the typed order stays on screen.
- `redirect()` works by throwing. Inside the `try` it would be caught and reported as a failed save.

```tsx
// src/features/orders/OrderActionForm.tsx
'use client';
import { useActionState, useEffect, useRef } from 'react';
import { createOrder, type OrderFormState } from './order-form.actions';
import { HANDLING } from './order.schema';

const initialState: OrderFormState = { submitted: null, errors: {} };

export function OrderActionForm() {
  const [state, formAction, pending] = useActionState(createOrder, initialState);
  const formRef = useRef<HTMLFormElement>(null);
  const { submitted, errors } = state;
  const typed = (name: string, fallback = '') => String(submitted?.get(name) ?? fallback);

  useEffect(() => {
    formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [state]);

  return (
    <form ref={formRef} action={formAction} noValidate aria-busy={pending} data-testid="OrderForm">
      <label htmlFor="email">Email</label>
      <input id="email" name="customerEmail" type="email" defaultValue={typed('customerEmail')}
        aria-invalid={!!errors.customerEmail} data-testid="OrderForm.Email"
        aria-describedby={errors.customerEmail ? 'email-error' : undefined} />
      {errors.customerEmail && <p id="email-error" role="alert">{errors.customerEmail}</p>}

      <label htmlFor="quantity">Quantity</label>
      <input id="quantity" name="quantity" type="number" defaultValue={typed('quantity', '1')}
        aria-invalid={!!errors.quantity} data-testid="OrderForm.Quantity"
        aria-describedby={errors.quantity ? 'quantity-error' : undefined} />
      {errors.quantity && <p id="quantity-error" role="alert">{errors.quantity}</p>}

      <fieldset>
        <legend>Handling</legend>
        {HANDLING.map((value) => (
          <label key={value}>
            <input type="checkbox" name="handling" value={value} data-testid="OrderForm.Handling"
              defaultChecked={submitted?.getAll('handling').includes(value)} />
            {value}
          </label>
        ))}
      </fieldset>

      {errors.root && <p role="alert">{errors.root}</p>}
      <button type="submit" disabled={pending} data-testid="OrderForm.Submit">
        {pending ? 'Saving…' : 'Create order'}
      </button>
    </form>
  );
}
```

- The effect moves focus to the first invalid field after each answer.
- **A `<select>` also needs `key={value}`** next to `defaultValue={value}`: React does not apply a changed `defaultValue` to a mounted select, so without the key the reset puts the first choice back.
- A file input cannot be refilled. Upload the file first and submit its reference (File uploads, below).
- A submit button in a shared component reads `useFormStatus().pending`; it must be rendered inside the `<form>`.

### Optimistic submit — `useOptimistic`

For a result that is predictable (a note, a like): show it at once, and let React drop it when the action ends. The revert alone looks like a save that vanished, so a failure is announced and the text comes back:

```tsx
'use client';
import { useOptimistic, useState } from 'react';

type Note = { id: string; text: string };
type AddNote = (note: Note) => Promise<{ ok: boolean }>;

export function NoteList({ notes, addNote }: { notes: Note[]; addNote: AddNote }) {
  const [shown, showNow] = useOptimistic(notes, (current, note: Note) => [...current, note]);
  const [unsaved, setUnsaved] = useState('');

  const submit = async (formData: FormData) => {
    const note = { id: crypto.randomUUID(), text: String(formData.get('text')) };
    showNow(note);
    const result = await addNote(note);
    setUnsaved(result.ok ? '' : note.text);
  };

  return (
    <>
      <ul data-testid="Notes.List">{shown.map((note) => <li key={note.id}>{note.text}</li>)}</ul>
      <form action={submit}>
        <label htmlFor="note">Note</label>
        <input id="note" name="text" defaultValue={unsaved} data-testid="Notes.Text" />
        <button type="submit" data-testid="Notes.Add">Add</button>
        {unsaved && <p role="alert">“{unsaved}” was not saved. Try again.</p>}
      </form>
    </>
  );
}
```

## Accessibility — non-negotiable

Every input: (1) a `<label htmlFor>` matched to `id`; (2) `aria-invalid` when in error; (3) `aria-describedby` pointing at the message's `id`; (4) the message in `role="alert"`; (5) submit `disabled` and the form `aria-busy` while pending; (6) on a failed submit, **focus on the first invalid field**. [`accessibility`](../accessibility/SKILL.md) and [`code-review`](../code-review/SKILL.md) check them.

## Controlled inputs — `Controller`

Use `Controller` for a **3rd-party component that expects `value`/`onChange`** (combobox, MUI Select, date picker), or to transform between the schema's type and the UI's (currency ↔ minor units):

```tsx
type PriceForm = { currency: string };

export function CurrencyField({ control }: { control: Control<PriceForm> }) {
  return (
    <Controller control={control} name="currency"
      render={({ field, fieldState }) => (
        <CurrencySelect value={field.value} onChange={field.onChange} onBlur={field.onBlur} ref={field.ref}
          error={fieldState.error?.message} />
      )} />
  );
}
```

Passing `ref` on is what lets RHF focus the control when it is invalid. MUI's `TextField` binds through `register`; its `Select`, `Autocomplete` and `DatePicker` go through `Controller`.

## Async validation

When a rule needs the server (uniqueness), run it on blur, debounced, through a Zod `.refine(async …)` or an RHF `validate` function, never per keystroke. The server checks it again on submit: the answer can change in between.

## Multi-step wizards

**One schema per step and one final schema** built from their shapes. A rule that spans steps sits on the final schema, because a step's own `.refine` is not part of its `shape`:

```ts
export const ContactStepSchema = z.object({ email: z.email() });
export const DatesStepSchema = z.object({ from: z.iso.date(), to: z.iso.date() });

export const BookingSchema = z
  .object({ ...ContactStepSchema.shape, ...DatesStepSchema.shape })
  .refine((booking) => booking.from <= booking.to, { path: ['to'], error: 'Ends before it starts' });
```

Hold the accumulated state in a parent, validate per step, advance only when the current step is valid, and call the action or API once with the full payload.

## File uploads

`<input type="file" multiple accept=".pdf,.png">` — RHF handles the `FileList`; validate with Zod (`z.instanceof(FileList)` + a `.refine` for size/MIME). For large files, request a **signed URL server-side** (S3 presigned / Azure Blob SAS) and upload straight from the browser, submitting only metadata through the form — keeps the server out of the bandwidth path.

## Rules

The standards this skill's output must meet are the fe-react rule files `react-forms.md`, `react-server.md` and `react.md`, not a list here. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). Where they and this skill disagree, the rule files win.

## Generation steps

1. Confirm fields, rules, the server's error shape (likely `ProblemDetails`), who may submit, and the lane.
2. Author the Zod schema; export the inferred type.
3. Generate the form: RHF + `zodResolver`, or `<form action>` + `useActionState`.
4. Wire the accessibility attributes and the focus on the first error.
5. Wire submit: map field errors to their fields; in an action, authenticate and authorize before the write, then invalidate and redirect.
6. Test the form: a valid submit, a client-side rejection, a server field error and a root error, with the typed values and the focused field asserted after each failure. Test the action: signed out, invalid, not permitted, failed write and success. What a screen reader says is reported as unverified.
