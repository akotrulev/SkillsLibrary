# Session recovery: sign in again without losing the page

*Deep dive for [`fe-react:auth0`](../SKILL.md). Read it in both lanes, before the first call to the API is written, and when users lose work because a session ended.*

**Contents:**

- The ladder
- The code both lanes share
- The dialog
- Rules
- Tests

## The ladder

| Step | What happens | What the user sees |
|---|---|---|
| 1. Silent refresh | A 401 asks for a new token once, forced | Nothing |
| 2. One replay | The same request is sent again | Nothing |
| 3. Sign in in place | A dialog over the page opens the login in its own window, then the request is sent again | The page, the form and the scroll position stay |
| 4. Redirect | Only at the first entry to a private page, or when the user picks "Go to the sign-in page" | The login page, then the page they asked for |

A 403 never enters it: the user is signed in and may not do this. Neither does a 401 from someone else's API. What each region shows meanwhile is [`fe-react:error-handling`](../../../frontend/react/skills/error-handling/SKILL.md)'s.

## The code both lanes share

`AppError`, `toAppError` and `requestJson` come from [`fe-react:data-fetching`](../../../frontend/react/skills/data-fetching/SKILL.md). `requestJson` gives every send its own time limit and parses the answer, so the time spent in the dialog does not count against the request.

```ts
// src/features/auth/with-session.ts
import { toAppError } from '@/lib/app-error';

type Recovery = {
  /** Renews the session without the user. Answers `false` when it is over. */
  refresh: () => Promise<boolean>;
  /** Shows the login over the page. Rejects when the user declines. */
  signInAgain: () => Promise<void>;
};

export function isSignedOut(error: unknown): boolean {
  return toAppError(error).details.status === 401;
}

/** Sends a request; on a 401 refreshes and replays once, then asks the user to sign in and sends it a last time. */
export async function withSession<T>(send: () => Promise<T>, { refresh, signInAgain }: Recovery): Promise<T> {
  try {
    return await send();
  } catch (error) {
    if (!isSignedOut(error)) throw error;
  }

  if (await refresh()) {
    try {
      return await send();
    } catch (error) {
      if (!isSignedOut(error)) throw error;
    }
  }

  await signInAgain();
  return send();
}
```

A 401 means the server did nothing, so sending a `POST` again is safe.

## The dialog

One dialog for the app, however many requests fail at the same time: they all wait for the same answer.

```tsx
// src/features/auth/SignInAgain.tsx
'use client';
import { createContext, use, useCallback, useRef, useState, type ReactNode } from 'react';
import { AppError } from '@/lib/app-error';

export type SignInOutcome = 'same-user' | 'other-user' | 'not-signed-in';
type Waiter = { resolve: () => void; reject: (reason: AppError) => void };

const SignInAgainContext = createContext<(() => Promise<void>) | null>(null);

export function useSignInAgain(): () => Promise<void> {
  const signInAgain = use(SignInAgainContext);
  if (!signInAgain) throw new Error('useSignInAgain needs a SignInAgainProvider above it');
  return signInAgain;
}

type SignInAgainProviderProps = {
  openSignIn: () => Promise<SignInOutcome>;
  onOtherUser: () => void;
  onGoToSignInPage: () => void;
  children: ReactNode;
};

export function SignInAgainProvider({ openSignIn, onOtherUser, onGoToSignInPage, children }: SignInAgainProviderProps) {
  const waiters = useRef<Waiter[]>([]);
  const [isOpen, setIsOpen] = useState(false);
  const [hasFailed, setHasFailed] = useState(false);

  const signInAgain = useCallback(() => {
    setIsOpen(true);
    return new Promise<void>((resolve, reject) => {
      waiters.current.push({ resolve, reject });
    });
  }, []);

  const close = (settle: (waiter: Waiter) => void) => {
    waiters.current.forEach(settle);
    waiters.current = [];
    setIsOpen(false);
    setHasFailed(false);
  };

  const signIn = async () => {
    setHasFailed(false);
    const outcome = await openSignIn();
    if (outcome === 'other-user') return onOtherUser();
    if (outcome === 'not-signed-in') return setHasFailed(true);
    close(({ resolve }) => resolve());
  };

  const decline = () => {
    close(({ reject }) => reject(new AppError('Sign in to continue.', { code: 'http', status: 401 })));
  };

  return (
    <SignInAgainContext value={signInAgain}>
      {children}
      {isOpen && (
        <dialog ref={openModal} onCancel={decline} aria-labelledby="sign-in-again" data-testid="SignInAgain.Dialog">
          <h2 id="sign-in-again">Your session has ended</h2>
          <p>Sign in again to go on. Nothing on this page is lost.</p>
          {hasFailed && <p role="alert">The sign-in did not finish. Allow pop-ups for this site, then try again.</p>}
          <button type="button" data-testid="SignInAgain.SignIn" onClick={() => void signIn()}>Sign in</button>
          <button type="button" data-testid="SignInAgain.Cancel" onClick={decline}>Not now</button>
          <button type="button" data-testid="SignInAgain.GoToPage" onClick={onGoToSignInPage}>
            Go to the sign-in page (unsaved changes are lost)
          </button>
        </dialog>
      )}
    </SignInAgainContext>
  );
}

function openModal(dialog: HTMLDialogElement | null) {
  if (dialog && !dialog.open) dialog.showModal();
}
```

On React 18 write `useContext(SignInAgainContext)` and `<SignInAgainContext.Provider value={signInAgain}>`. An app with a dialog component of its own uses that instead of `<dialog>`.

## Rules

- **The login window opens from the user's click.** A window opened after an awaited request is blocked, which is why there is a dialog and not a popup by itself.
- **Another account is a logout.** If someone else signs in, clear the first user's data and load the app from the start. Replaying the request would save one person's form as another.
- **"Not now" rejects with the 401.** The region shows its failed state with a retry, and the page stays.
- **One send per step.** A 401 after the sign-in goes to the caller: something other than the session is wrong.
- **TanStack Query must not retry a 401** by itself; `isTransient` already leaves it out.
- **Warn before the end** when the session has a fixed limit and people type for long.

## Tests

```ts
// src/features/auth/with-session.test.ts
import { expect, test, vi } from 'vitest';
import { AppError } from '@/lib/app-error';
import { withSession } from './with-session';

const signedOut = () => new AppError('Sign in', { code: 'http', status: 401 });
const recovery = (canRefresh: boolean) => ({
  refresh: vi.fn().mockResolvedValue(canRefresh),
  signInAgain: vi.fn().mockResolvedValue(undefined),
});

test('Should_ReplayOnce_When_TheRefreshWorks', async () => {
  const send = vi.fn().mockRejectedValueOnce(signedOut()).mockResolvedValue('orders');
  const steps = recovery(true);

  await expect(withSession(send, steps)).resolves.toBe('orders');
  expect(send).toHaveBeenCalledTimes(2);
  expect(steps.signInAgain).not.toHaveBeenCalled();
});

test('Should_AskTheUser_When_TheReplayIsRefusedToo', async () => {
  const send = vi.fn().mockRejectedValueOnce(signedOut()).mockRejectedValueOnce(signedOut()).mockResolvedValue('orders');
  const steps = recovery(true);

  await expect(withSession(send, steps)).resolves.toBe('orders');
  expect(steps.refresh).toHaveBeenCalledOnce();
  expect(steps.signInAgain).toHaveBeenCalledOnce();
});

test('Should_SkipTheReplay_When_TheSessionIsOver', async () => {
  const send = vi.fn().mockRejectedValueOnce(signedOut()).mockResolvedValue('orders');

  await expect(withSession(send, recovery(false))).resolves.toBe('orders');
  expect(send).toHaveBeenCalledTimes(2);
});

test('Should_Stop_When_TheRequestIsRefusedAfterTheSignIn', async () => {
  const send = vi.fn().mockRejectedValue(signedOut());

  await expect(withSession(send, recovery(true))).rejects.toMatchObject({ details: { status: 401 } });
  expect(send).toHaveBeenCalledTimes(3);
});

test('Should_NotTouchTheSession_When_TheUserIsNotAllowed', async () => {
  const send = vi.fn().mockRejectedValue(new AppError('Forbidden', { code: 'http', status: 403 }));
  const steps = recovery(true);

  await expect(withSession(send, steps)).rejects.toMatchObject({ details: { status: 403 } });
  expect(steps.refresh).not.toHaveBeenCalled();
});
```

```tsx
// src/features/auth/SignInAgain.test.tsx
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { SignInAgainProvider, useSignInAgain, type SignInOutcome } from './SignInAgain';

const onOtherUser = vi.fn();
const settled = vi.fn<(answer: string) => void>();

function Form() {
  const signInAgain = useSignInAgain();
  const save = () => {
    signInAgain().then(() => settled('saved'), () => settled('declined'));
  };
  return (
    <>
      <input aria-label="Note" />
      <button type="button" onClick={save}>Save</button>
    </>
  );
}

async function saveWithTypedNote(outcome: SignInOutcome) {
  render(
    <SignInAgainProvider openSignIn={() => Promise.resolve(outcome)} onOtherUser={onOtherUser} onGoToSignInPage={vi.fn()}>
      <Form />
    </SignInAgainProvider>,
  );
  await userEvent.type(screen.getByLabelText('Note'), 'half a sentence');
  await userEvent.click(screen.getByRole('button', { name: 'Save' }));
}

beforeEach(() => {
  vi.clearAllMocks();
  HTMLDialogElement.prototype.showModal = function showModal() {
    this.open = true;
  };
});

test('Should_KeepTheTypedText_When_TheSameUserSignsInAgain', async () => {
  await saveWithTypedNote('same-user');
  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

  expect(settled).toHaveBeenCalledWith('saved');
  expect(screen.getByLabelText('Note')).toHaveValue('half a sentence');
  expect(screen.queryByTestId('SignInAgain.Dialog')).not.toBeInTheDocument();
});

test('Should_NotReplay_When_AnotherUserSignsIn', async () => {
  await saveWithTypedNote('other-user');
  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

  expect(onOtherUser).toHaveBeenCalledOnce();
  expect(settled).not.toHaveBeenCalled();
});

test('Should_StayOpenAndSayWhy_When_TheWindowWasClosed', async () => {
  await saveWithTypedNote('not-signed-in');
  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

  expect(await screen.findByRole('alert')).toHaveTextContent('The sign-in did not finish');
  expect(settled).not.toHaveBeenCalled();
});

test('Should_RejectTheRequest_When_TheUserDeclines', async () => {
  await saveWithTypedNote('same-user');
  await userEvent.click(screen.getByRole('button', { name: 'Not now' }));

  expect(settled).toHaveBeenCalledWith('declined');
});

test('Should_AnswerEveryRequest_When_SeveralFailTogether', async () => {
  await saveWithTypedNote('same-user');
  screen.getByText('Save').click();
  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

  expect(settled.mock.calls).toEqual([['saved'], ['saved']]);
});
```
