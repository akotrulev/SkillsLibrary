# File uploads

*Deep dive for [`fe-react:forms`](../SKILL.md). Read it when a form or page takes a file.*

**Contents:**

- The flow
- What both sides share
- Sending the file
- The hook
- The field: button, keyboard and drop
- In a form
- The server half
- Storage and CSP settings
- Tests

## The flow

The file goes straight to storage. The form submits only its id, so a failed submit never loses a file.

| Step | Who | What |
|---|---|---|
| 1. Check | browser | size and type, so that a wrong file fails at once |
| 2. Ticket | server | signs in, parses, authorizes, records a pending file, answers a signed URL |
| 3. Send | browser | `PUT` to the signed URL, with progress |
| 4. Check again | server | reads the stored size and first bytes; only then is the file `ready` |
| 5. Submit | form | sends the ids; the server accepts an id that is `ready` and belongs to this user |

**The browser's check is a courtesy, not a security check.** `file.type` comes from the file name, and anyone can call the signed URL without your page. Step 4 decides.

A file under 1 MB may go through a Server Action instead: that is the default body limit. It still needs step 4's check of the bytes. Do not raise the limit for large files.

## What both sides share

```ts
// src/features/attachments/attachment.schema.ts
import { z } from 'zod';

export const ACCEPTED_TYPES = ['application/pdf', 'image/png', 'image/jpeg'] as const;
export const MAX_FILES = 5;
const MAX_BYTES = 20 * 1024 * 1024;

export const AttachmentRequestSchema = z.object({
  name: z.string().min(1).max(255),
  type: z.enum(ACCEPTED_TYPES, 'Choose a PDF, PNG or JPEG file.'),
  size: z.number().int().min(1, 'This file is empty.').max(MAX_BYTES, 'Choose a file of 20 MB or less.'),
});
export type AttachmentRequest = z.infer<typeof AttachmentRequestSchema>;

export const UploadTicketSchema = z.object({ attachmentId: z.uuid(), uploadUrl: z.url() });
export const CheckedAttachmentSchema = z.object({ attachmentId: z.uuid() });

/** What is wrong with the file, or undefined when it may be sent. */
export function fileProblem({ name, type, size }: File): string | undefined {
  return AttachmentRequestSchema.safeParse({ name, type, size }).error?.issues[0]?.message;
}
```

The schema describes the file's metadata, not a `FileList`: that class does not exist on the server, so `z.instanceof(FileList)` throws there. SVG is not on the list, because it can carry a script.

## Sending the file

`fetch` has no upload progress event. A streamed request body does not replace it: it counts what was buffered, and Safari does not send one. `XMLHttpRequest` reports progress everywhere.

```ts
// src/lib/put-file.ts
import { AppError } from '@/lib/app-error';

const STALLED_AFTER_MS = 30_000;

type PutFile = { url: string; file: File; signal: AbortSignal; onProgress: (percent: number) => void };

/** Rejects with the signal's reason when cancelled, and with an `AppError` when the upload fails or stops moving. */
export function putFile({ url, file, signal, onProgress }: PutFile): Promise<void> {
  signal.throwIfAborted();

  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest();
    const cancel = () => request.abort();
    let stalled: ReturnType<typeof setTimeout> | undefined;

    const expectProgress = () => {
      clearTimeout(stalled);
      stalled = setTimeout(() => {
        reject(new AppError('The upload stopped. Try again.', { code: 'timeout' }));
        request.abort();
      }, STALLED_AFTER_MS);
    };

    request.upload.onprogress = ({ loaded, total }) => {
      expectProgress();
      onProgress(Math.round((loaded / total) * 100));
    };
    request.onload = () => {
      if (request.status >= 200 && request.status < 300) return resolve();
      reject(new AppError('The file was not accepted. Try again.', { code: 'http', status: request.status }));
    };
    request.onerror = () => reject(new AppError('The connection was lost.', { code: 'network' }));
    request.onabort = () => reject(signal.reason);
    request.onloadend = () => {
      clearTimeout(stalled);
      signal.removeEventListener('abort', cancel);
    };

    signal.addEventListener('abort', cancel, { once: true });
    request.open('PUT', url);
    request.setRequestHeader('content-type', file.type);
    expectProgress();
    request.send(file);
  });
}
```

There is no fixed deadline: a large file on a slow line takes minutes. Thirty seconds without progress is a failure. The signed URL is a password for one file, so it is never logged.

```ts
// src/features/attachments/upload-attachment.ts
import { putFile } from '@/lib/put-file';
import { requestJson } from '@/lib/request-json';
import { CheckedAttachmentSchema, UploadTicketSchema } from './attachment.schema';

type UploadOptions = { signal: AbortSignal; onProgress: (percent: number) => void };

export async function uploadAttachment(file: File, { signal, onProgress }: UploadOptions): Promise<string> {
  const { name, type, size } = file;
  const { attachmentId, uploadUrl } = await requestJson('/api/attachments', UploadTicketSchema, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ name, type, size }),
    signal,
  });

  await putFile({ url: uploadUrl, file, signal, onProgress });
  await requestJson(`/api/attachments/${attachmentId}/check`, CheckedAttachmentSchema, { method: 'POST', signal });
  return attachmentId;
}
```

`requestJson` and `AppError` are [`data-fetching`](../../data-fetching/SKILL.md)'s. In an app with a session, each of the two calls goes through `withSession` ([`auth0`](../../../../../auth/auth0-react/SKILL.md)); the `PUT` does not, because its signed URL is its permission.

## The hook

```ts
// src/features/attachments/use-attachments.ts
'use client';
import { useEffect, useRef, useState } from 'react';
import { toAppError } from '@/lib/app-error';
import { fileProblem, MAX_FILES } from './attachment.schema';
import { uploadAttachment } from './upload-attachment';

type UploadState =
  | { status: 'uploading'; progress: number }
  | { status: 'ready'; attachmentId: string }
  | { status: 'failed'; problem: string; canRetry: boolean };
export type Attachment = { key: string; file: File } & UploadState;

export function useAttachments() {
  const [attachments, setAttachments] = useState<Attachment[]>([]);
  const running = useRef(new Map<string, AbortController>());

  useEffect(() => {
    const uploads = running.current;
    return () => uploads.forEach((upload) => upload.abort());
  }, []);

  const change = (key: string, state: UploadState) =>
    setAttachments((current) => current.map((held) => (held.key === key ? { key, file: held.file, ...state } : held)));

  const start = async (key: string, file: File) => {
    const upload = new AbortController();
    running.current.set(key, upload);
    try {
      const attachmentId = await uploadAttachment(file, {
        signal: upload.signal,
        onProgress: (progress) => change(key, { status: 'uploading', progress }),
      });
      change(key, { status: 'ready', attachmentId });
    } catch (error) {
      if (!upload.signal.aborted) change(key, { status: 'failed', problem: toAppError(error).message, canRetry: true });
    }
  };

  const add = (files: File[]) => {
    const room = MAX_FILES - attachments.length;
    const added = files.map((file, index): Attachment => {
      const problem = index < room ? fileProblem(file) : `Attach at most ${MAX_FILES} files.`;
      const state: UploadState = problem
        ? { status: 'failed', problem, canRetry: false }
        : { status: 'uploading', progress: 0 };
      return { key: crypto.randomUUID(), file, ...state };
    });
    setAttachments((current) => [...current, ...added]);
    added.filter(({ status }) => status === 'uploading').forEach(({ key, file }) => void start(key, file));
  };

  const retry = ({ key, file }: Attachment) => {
    change(key, { status: 'uploading', progress: 0 });
    void start(key, file);
  };

  const remove = (key: string) => {
    running.current.get(key)?.abort();
    running.current.delete(key);
    setAttachments((current) => current.filter((held) => held.key !== key));
  };

  const isUploading = attachments.some(({ status }) => status === 'uploading');
  return { attachments, isUploading, add, retry, remove };
}
```

- **Cancel and remove are one action:** it aborts what runs and takes the row away.
- **Retry asks for a new ticket**, because the old URL may have expired, and sends the file from the start. For files over about 100 MB use the storage's multipart upload, where a retry repeats one part.
- **Nothing retries by itself.** A second silent upload of a large file costs the user's data.
- **The failure stays on its row.** It belongs to one field, like a validation error, so it raises no notification.

## The field: button, keyboard and drop

The native file input is the button and the keyboard path. Dropping is an extra on top of it, so everything works without a mouse.

```tsx
// src/features/attachments/AttachmentsField.tsx
'use client';
import { useEffect, useRef, useState, type DragEvent } from 'react';
import { ACCEPTED_TYPES } from './attachment.schema';
import type { Attachment, useAttachments } from './use-attachments';

type AttachmentsFieldProps = Omit<ReturnType<typeof useAttachments>, 'isUploading'>;

export function AttachmentsField({ attachments, add, retry, remove }: AttachmentsFieldProps) {
  const [isOver, setIsOver] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const readyCount = attachments.filter(({ status }) => status === 'ready').length;

  useEffect(() => {
    const stayOnThePage = (event: Event) => event.preventDefault();
    window.addEventListener('dragover', stayOnThePage);
    window.addEventListener('drop', stayOnThePage);
    return () => {
      window.removeEventListener('dragover', stayOnThePage);
      window.removeEventListener('drop', stayOnThePage);
    };
  }, []);

  const drop = (event: DragEvent) => {
    setIsOver(false);
    add(Array.from(event.dataTransfer.files));
  };

  const removeAndRefocus = (key: string) => {
    remove(key);
    input.current?.focus();
  };

  return (
    <fieldset data-over={isOver} data-testid="Attachments"
      onDragEnter={() => setIsOver(true)}
      onDragLeave={({ currentTarget, relatedTarget }) => setIsOver(currentTarget.contains(relatedTarget as Node | null))}
      onDrop={drop}>
      <legend>Attachments</legend>
      <label htmlFor="attachments">Add files</label>
      <input ref={input} id="attachments" type="file" multiple accept={ACCEPTED_TYPES.join()}
        aria-describedby="attachments-hint" data-testid="Attachments.Input"
        onChange={({ target }) => {
          add(Array.from(target.files ?? []));
          target.value = '';
        }} />
      <p id="attachments-hint">PDF, PNG or JPEG, up to 20 MB each. You can also drop files here.</p>
      <ul data-testid="Attachments.List">
        {attachments.map((attachment) => (
          <AttachmentRow key={attachment.key} attachment={attachment}
            onRetry={() => retry(attachment)} onRemove={() => removeAndRefocus(attachment.key)} />
        ))}
      </ul>
      <p role="status" data-testid="Attachments.Summary">
        {attachments.length > 0 && `${readyCount} of ${attachments.length} files uploaded`}
      </p>
    </fieldset>
  );
}

type AttachmentRowProps = { attachment: Attachment; onRetry: () => void; onRemove: () => void };

function AttachmentRow({ attachment, onRetry, onRemove }: AttachmentRowProps) {
  const { file, status } = attachment;
  return (
    <li data-testid="Attachments.Item">
      <span>{file.name}</span>
      {status === 'uploading' && <progress max={100} value={attachment.progress} aria-label={`Uploading ${file.name}`} />}
      {status === 'ready' && <input type="hidden" name="attachmentIds" value={attachment.attachmentId} />}
      {status === 'failed' && <p role="alert">{attachment.problem}</p>}
      {status === 'failed' && attachment.canRetry && (
        <button type="button" onClick={onRetry} data-testid="Attachments.Retry" aria-label={`Try again: ${file.name}`}>
          Try again
        </button>
      )}
      <button type="button" onClick={onRemove} data-testid="Attachments.Remove"
        aria-label={`${status === 'uploading' ? 'Cancel' : 'Remove'}: ${file.name}`}>
        {status === 'uploading' ? 'Cancel' : 'Remove'}
      </button>
    </li>
  );
}
```

- **The window listeners keep the page.** Without them a file dropped beside the field opens in the tab and the form is gone. They also allow the drop on the field itself.
- **`accept` filters the picker only.** A dropped file skips it, so `add` checks every file.
- **`target.value = ''`** lets the user pick the same file again after removing it. The files are copied first, because clearing the input empties its list.
- **Progress is not announced.** A live region that reads every percent is noise; the summary changes once per finished file.
- **Focus goes to the input** when a row disappears, or it would fall to the top of the page.

## In a form

The rows render hidden inputs, so a Server Action reads `formData.getAll('attachmentIds')`. With React Hook Form, take the ids from `attachments` in the submit handler. Block the submit while a file is on its way, and say why:

```tsx
// src/features/claims/ClaimForm.tsx
'use client';
import { useActionState, type SubmitEvent } from 'react';
import { AttachmentsField, useAttachments } from '@/features/attachments';
import { createClaim } from './claim-form.actions';

export function ClaimForm() {
  const [state, formAction, pending] = useActionState(createClaim, { error: '' });
  const { isUploading, ...field } = useAttachments();

  const waitForUploads = (event: SubmitEvent<HTMLFormElement>) => {
    if (isUploading) event.preventDefault();
  };

  return (
    <form action={formAction} onSubmit={waitForUploads} aria-busy={pending} data-testid="ClaimForm">
      <AttachmentsField {...field} />
      {state.error && <p role="alert">{state.error}</p>}
      <button type="submit" disabled={pending} aria-disabled={isUploading} aria-describedby="claim-wait" data-testid="ClaimForm.Submit">
        Send claim
      </button>
      <p id="claim-wait">{isUploading && 'Wait until every file is uploaded.'}</p>
    </form>
  );
}
```

The action checks that each id is `ready` and owned by this user: an id from the browser is input like any other.

## The server half

```ts
// src/app/api/attachments/route.ts
import { z } from 'zod';
import { AttachmentRequestSchema } from '@/features/attachments';
import { createUploadTicket } from '@/features/attachments/server';
import { getCurrentUser } from '@/features/auth/server';

export async function POST(request: Request) {
  const user = await getCurrentUser();
  if (!user) return Response.json({ title: 'Sign in to continue', status: 401 }, { status: 401 });

  const wanted = AttachmentRequestSchema.safeParse(await request.json().catch(() => null));
  if (!wanted.success) {
    const { fieldErrors } = z.flattenError(wanted.error);
    return Response.json({ title: 'This file cannot be uploaded.', status: 400, errors: fieldErrors }, { status: 400 });
  }

  if (!user.permissions.includes('attachments:create'))
    return Response.json({ title: 'You may not upload files.', status: 403 }, { status: 403 });

  return Response.json(await createUploadTicket(user.id, wanted.data), { status: 201 });
}
```

```ts
// src/app/api/attachments/[id]/check/route.ts
import { z } from 'zod';
import { attachments, storage, typeFromBytes } from '@/features/attachments/server';
import { getCurrentUser } from '@/features/auth/server';

export async function POST(_request: Request, { params }: RouteContext<'/api/attachments/[id]/check'>) {
  const user = await getCurrentUser();
  if (!user) return Response.json({ title: 'Sign in to continue', status: 401 }, { status: 401 });

  const id = z.uuid().safeParse((await params).id);
  const pending = id.success ? await attachments.findPending(id.data, user.id) : null;
  if (!pending) return Response.json({ title: 'This upload was not found.', status: 404 }, { status: 404 });

  const stored = await storage.inspect(pending.uploadKey);
  if (stored.size !== pending.size || typeFromBytes(stored.firstBytes) !== pending.type) {
    await storage.remove(pending.uploadKey);
    return Response.json({ title: 'This file is not what it says it is.', status: 422 }, { status: 422 });
  }

  await storage.accept(pending.uploadKey);
  await attachments.markReady(pending.id);
  return Response.json({ attachmentId: pending.id });
}
```

```ts
// src/features/attachments/file-type.ts
import type { AttachmentRequest } from './attachment.schema';

const SIGNATURES: { type: AttachmentRequest['type']; bytes: number[] }[] = [
  { type: 'application/pdf', bytes: [0x25, 0x50, 0x44, 0x46, 0x2d] },
  { type: 'image/png', bytes: [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a] },
  { type: 'image/jpeg', bytes: [0xff, 0xd8, 0xff] },
];

/** Reads the type from the content. The name and the browser's type prove nothing. */
export function typeFromBytes(content: Uint8Array): AttachmentRequest['type'] | undefined {
  return SIGNATURES.find(({ bytes }) => bytes.every((byte, index) => content[index] === byte))?.type;
}
```

`attachments` is the project's table and `storage` its client for the bucket. What they must do:

- **The storage key is a new id**, never the file name. The name is stored as text and shown as text.
- **`accept` moves the file to a key that no upload URL covers.** The signed URL still works for some minutes, and without the move it could replace a file that was already checked.
- **The first bytes prove the start, not the rest.** A file that other people open also goes through a malware scan before `markReady`.
- **Files are served from another origin**, or with `Content-Disposition: attachment`, so that none runs as a page of the app.
- **Pending files expire.** A rule in the bucket deletes what was never accepted; a cancelled upload leaves its row behind.

In a Vite SPA both endpoints are the API's, and the browser half does not change.

## Storage and CSP settings

- **CSP:** both forms in [`project-setup`](../../project-setup/SKILL.md) set `connect-src 'self'`, which blocks the `PUT`. Add the bucket's exact origin there, never `*`.
- **CORS on the bucket:** allow `PUT` from the app's origin with the `content-type` header. Without it the upload fails as a lost connection.
- **Size:** a presigned S3 `PUT` has no size range. Where storage must refuse a large file by itself, use a presigned `POST`, whose policy has `content-length-range`. The check in step 4 stays either way.

## Tests

```ts
// src/lib/put-file.test.ts
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { putFile } from './put-file';

class FakeRequest {
  static latest: FakeRequest;
  upload: { onprogress?: (event: { loaded: number; total: number }) => void } = {};
  status = 0;
  onload?: () => void;
  onerror?: () => void;
  onabort?: () => void;
  onloadend?: () => void;
  open = vi.fn();
  setRequestHeader = vi.fn();
  send = vi.fn();
  constructor() {
    FakeRequest.latest = this;
  }
  answer(status: number) {
    this.status = status;
    this.onload?.();
    this.onloadend?.();
  }
  loseConnection() {
    this.onerror?.();
    this.onloadend?.();
  }
  abort() {
    this.onabort?.();
    this.onloadend?.();
  }
}

const file = new File(['%PDF-'], 'claim.pdf', { type: 'application/pdf' });

function start() {
  const cancel = new AbortController();
  const onProgress = vi.fn();
  const sent = putFile({ url: 'https://files.example/a?signature=s', file, signal: cancel.signal, onProgress });
  return { sent, cancel, onProgress, request: FakeRequest.latest };
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.stubGlobal('XMLHttpRequest', FakeRequest);
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

test('Should_SendTheFileWithItsType_When_Started', async () => {
  const { sent, request } = start();
  request.answer(200);

  await sent;
  expect(request.open).toHaveBeenCalledWith('PUT', 'https://files.example/a?signature=s');
  expect(request.setRequestHeader).toHaveBeenCalledWith('content-type', 'application/pdf');
  expect(request.send).toHaveBeenCalledWith(file);
});

test('Should_ReportThePercent_When_BytesAreSent', () => {
  const { request, onProgress } = start();

  request.upload.onprogress?.({ loaded: 1, total: 3 });

  expect(onProgress).toHaveBeenCalledWith(33);
});

test('Should_RejectWithTheStatus_When_StorageRefuses', async () => {
  const { sent, request } = start();
  request.answer(403);

  await expect(sent).rejects.toMatchObject({ details: { code: 'http', status: 403 } });
});

test('Should_RejectAsNetwork_When_TheConnectionIsLost', async () => {
  const { sent, request } = start();
  request.loseConnection();

  await expect(sent).rejects.toMatchObject({ details: { code: 'network' } });
});

test('Should_RejectAsAborted_When_Cancelled', async () => {
  const { sent, cancel } = start();
  cancel.abort();

  await expect(sent).rejects.toMatchObject({ name: 'AbortError' });
});

test('Should_RejectAsTimeout_When_NothingMovesFor30Seconds', async () => {
  const { sent, request } = start();
  const failure = expect(sent).rejects.toMatchObject({ details: { code: 'timeout' } });
  vi.advanceTimersByTime(29_000);
  request.upload.onprogress?.({ loaded: 1, total: 3 });

  vi.advanceTimersByTime(30_000);

  await failure;
});
```

```tsx
// src/features/attachments/AttachmentsField.test.tsx
import { createEvent, fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { AppError } from '@/lib/app-error';
import { AttachmentsField } from './AttachmentsField';
import { uploadAttachment } from './upload-attachment';
import { useAttachments } from './use-attachments';

vi.mock('./upload-attachment', () => ({ uploadAttachment: vi.fn() }));
const upload = vi.mocked(uploadAttachment);

const pdf = (name = 'claim.pdf') => new File(['%PDF-'], name, { type: 'application/pdf' });

function Attachments() {
  const { attachments, add, retry, remove } = useAttachments();
  return <AttachmentsField attachments={attachments} add={add} retry={retry} remove={remove} />;
}

beforeEach(() => {
  upload.mockReset();
  upload.mockResolvedValue('7d1f3c0a-0000-4000-8000-000000000001');
});

test('Should_PutTheIdInTheForm_When_AFileIsUploaded', async () => {
  const { container } = render(<form aria-label="Claim"><Attachments /></form>);

  await userEvent.upload(screen.getByLabelText('Add files'), pdf());

  expect(await screen.findByText('1 of 1 files uploaded')).toBeInTheDocument();
  expect(new FormData(container.getElementsByTagName('form')[0]).getAll('attachmentIds')).toEqual([
    '7d1f3c0a-0000-4000-8000-000000000001',
  ]);
});

test('Should_RefuseTheFile_When_ADroppedFileHasTheWrongType', () => {
  render(<Attachments />);

  fireEvent.drop(screen.getByRole('group', { name: 'Attachments' }), {
    dataTransfer: { files: [new File(['x'], 'setup.exe', { type: 'application/x-msdownload' })] },
  });

  expect(screen.getByRole('alert')).toHaveTextContent('Choose a PDF, PNG or JPEG file.');
  expect(upload).not.toHaveBeenCalled();
});

test('Should_StayOnThePage_When_AFileIsDroppedBesideTheField', () => {
  render(<Attachments />);
  const drop = createEvent.drop(document.body);

  fireEvent(document.body, drop);

  expect(drop.defaultPrevented).toBe(true);
});

test('Should_RefuseTheSixthFile_When_FiveAreTheLimit', async () => {
  render(<Attachments />);

  await userEvent.upload(screen.getByLabelText('Add files'), ['a', 'b', 'c', 'd', 'e', 'f'].map(pdf));

  expect(await screen.findByText('5 of 6 files uploaded')).toBeInTheDocument();
  expect(screen.getByRole('alert')).toHaveTextContent('Attach at most 5 files.');
});

test('Should_UploadAgain_When_TheUserRetriesAFailure', async () => {
  upload.mockRejectedValueOnce(new AppError('The connection was lost.', { code: 'network' }));
  render(<Attachments />);
  await userEvent.upload(screen.getByLabelText('Add files'), pdf());

  await userEvent.click(await screen.findByRole('button', { name: 'Try again: claim.pdf' }));

  expect(await screen.findByText('1 of 1 files uploaded')).toBeInTheDocument();
  expect(upload).toHaveBeenCalledTimes(2);
});

test('Should_AbortAndMoveTheFocus_When_TheUserCancels', async () => {
  upload.mockReturnValue(new Promise(() => {}));
  render(<Attachments />);
  await userEvent.upload(screen.getByLabelText('Add files'), pdf());

  await userEvent.click(screen.getByRole('button', { name: 'Cancel: claim.pdf' }));

  expect(upload.mock.lastCall?.[1].signal.aborted).toBe(true);
  expect(screen.queryByText('claim.pdf')).not.toBeInTheDocument();
  expect(screen.getByLabelText('Add files')).toHaveFocus();
});

test('Should_AbortTheUpload_When_TheFieldGoesAway', async () => {
  upload.mockReturnValue(new Promise(() => {}));
  const { unmount } = render(<Attachments />);
  await userEvent.upload(screen.getByLabelText('Add files'), pdf());

  unmount();

  expect(upload.mock.lastCall?.[1].signal.aborted).toBe(true);
});
```

`typeFromBytes` gets one row per type and one for a renamed program. The ticket handler gets a test for 401, 400, 403 and 201; the check handler for 401, 404 on another user's file, 422 on wrong bytes or size, and 200.
