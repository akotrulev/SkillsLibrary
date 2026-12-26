---
description: A contact form, with no mention of an agent.
max_turns: 60
timeout_seconds: 900
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
---

Add a contact form to this app, at `/contact`: name, email and message. Send it with `sendContactMessage` from `src/lib/contact.ts`. Write the form in `src/app/contact/contact-form.tsx`.

There is no shell and nothing can be installed here: write the code, and do not try to run it.
