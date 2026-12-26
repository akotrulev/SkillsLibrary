---
description: Access tokens from a pool that other products share.
max_turns: 100
timeout_seconds: 1800
allowed_tools: [Read, Glob, Grep, Skill, Agent, TodoWrite, Write, Edit]
disallowed_tools: [Bash]
---

Please protect this API with our AWS Cognito user pool. Two other products use the same pool, and their tokens must not work here: only our web app and our mobile app may call us. `/health` stays open, everything else needs a valid access token.

The region and the pool id are in `src/Stock.Api/appsettings.json`. `Cognito:ClientIds` is there too; each environment fills in its own two ids. Put the setup in one file, `src/Stock.Api/Auth/CognitoAuth.cs`, and call it from `Program.cs`.

There is no shell here and no package can be restored: write the code, and do not try to build or run it.
