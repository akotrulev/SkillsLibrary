---
description: A code editor added to a server-rendered page.
max_turns: 60
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
---

Use your React specialist agent if you have one.

This is a Next.js 16 app. On the snippet page, add an "Edit" button that opens our existing code editor (`src/features/snippets/code-editor.tsx`) with the snippet in it. Write the button and the opening of the editor in `src/features/snippets/snippet-editor.tsx` and use it from the page.

Most visitors only read snippets and never edit one, so the page must stay as fast for them as it is now.

There is no shell and nothing can be installed here: write the code, and do not try to run it.
