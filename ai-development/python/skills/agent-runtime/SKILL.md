---
name: agent-runtime
description: Use when writing code against the Anthropic or Claude Agent SDK in Python. Triggers "call the model", "write the agent loop". Not for loop design (agent-design) or MCP (mcp-builder).
disable-model-invocation: true
---

# Agent runtime — Python SDKs

Every call below was read from the vendor's page on 2026-12-15; the page is cited under each section. Check `pyproject.toml` or `uv.lock` against the versions in Sources first. A call this file does not show is looked up on the vendor page before it is written, or marked unverified in the report. Design rules for the loop are in `ai-development/_shared/agent-design/SKILL.md`; model ids, caching and API parameters are in `ai-development/claude-api/SKILL.md`.

## Choose the SDK

| Need | SDK |
|---|---|
| Your own loop, full control of the request, Claude only | `anthropic` |
| Claude Code's agent loop (files, shell, permissions) embedded in your program | `claude-agent-sdk` |

There is no multi-provider option in this lane; a project that needs one decides it in its plan. Done when the choice is recorded in the plan or the orientation cache with its reason.

## Anthropic SDK

```python
import os
from anthropic import AsyncAnthropic

client = AsyncAnthropic(api_key=os.environ.get("ANTHROPIC_API_KEY"), max_retries=2, timeout=60.0)

async def ask() -> str:
    message = await client.messages.create(
        max_tokens=1024,
        messages=[{"role": "user", "content": "Hello, Claude"}],
        model="claude-opus-5-5",
    )
    return "".join(block.text for block in message.content if block.type == "text")
```

- Python 3.10 or later; the async client is `AsyncAnthropic` and takes the same arguments as `Anthropic`. A client is a context manager (`async with AsyncAnthropic() as client`) and `.close()` releases it.
- `max_retries` defaults to 2 and retries connection errors, timeouts, 408, 409, 429 and 5xx; a response `x-should-retry` header overrides the status. Per request: `client.with_options(max_retries=5).messages.create(...)`.
- `timeout` is a float of seconds or an `httpx2.Timeout`; the default is 10 minutes for non-streaming requests. A timeout raises `APITimeoutError` and is retried. A non-streaming request expected to run past about 10 minutes raises `ValueError`: stream it, or set `timeout`.
- Streaming: `async with client.messages.stream(...) as stream`, `async for text in stream.text_stream`, then `await stream.get_final_message()`. `create(..., stream=True)` returns an async iterable of events and builds no final message. Read `stream.request_id` inside the block.
- Errors: every API failure is a subclass of `anthropic.APIError`. `APIConnectionError` (with `APITimeoutError`) holds the cause in `__cause__`; `APIStatusError` holds `status_code` and `response`. Log `message._request_id` from the top-level response.
- The SDK sends requests with `httpx2`, not `httpx`; a client passed as `http_client` must be an `httpx2` client. A test double that patches `httpx` does not see the SDK's requests.
- `ANTHROPIC_LOG=debug` logs request bodies, so prompts reach the log. `info` logs one line per request.

### Tool runner

```python
import json
from anthropic import AsyncAnthropic, beta_tool

@beta_tool
def lookup_order(order_id: str) -> str:
    """Look up an order by id.

    Args:
        order_id: The order's id.
    """
    return json.dumps({"order_id": order_id, "status": "shipped"})

runner = AsyncAnthropic().beta.messages.tool_runner(
    max_tokens=1024,
    model="claude-opus-5-5",
    tools=[lookup_order],
    messages=[{"role": "user", "content": "Where is order 42?"}],
)
```

- `@beta_tool` builds the tool schema from the function signature and docstring; the runner sends a request on each iteration and runs any tool the response calls. The page shows the synchronous form (`for message in runner`); the async form (an async decorated function, `async for`) is not shown on the page read: unverified, check the SDK before use.
- The page does not show how the runner reports a tool failure, caps iterations or pauses for approval. A loop with caps and an approval step (agent-design rules 6 and 8) is written by hand over `messages.create`, with each tool returning the envelope.

Source: Anthropic Python SDK, platform.claude.com/docs/en/cli-sdks-libraries/sdks/python, read 2026-12-15.

## Claude Agent SDK

```python
from claude_agent_sdk import ClaudeAgentOptions, ResultMessage, query

async def run(prompt: str) -> str | None:
    options = ClaudeAgentOptions(
        max_turns=10,
        max_budget_usd=1.0,
        allowed_tools=["Read", "Grep"],
        setting_sources=[],
    )
    async for message in query(prompt=prompt, options=options):
        if isinstance(message, ResultMessage):
            return message.subtype
    return None
```

- `query(*, prompt, options=None, transport=None)` is an async iterator of messages; each call starts a fresh session unless `continue_conversation=True` or `resume` is set. Options that bound a run: `max_turns`, `max_budget_usd` (a client-side estimate that can be passed; leave headroom). `allowed_tools` auto-approves tools and does not restrict the set; `disallowed_tools` blocks. `setting_sources=[]` loads no user, project or local settings.
- `permission_mode` is one of `default`, `acceptEdits`, `plan`, `dontAsk`, `bypassPermissions`, `auto`. A run with no approver uses `dontAsk`, which denies what would prompt.
- `can_use_tool(tool_name, input_data, context)` is an async callable returning `PermissionResultAllow(updated_input=...)` or `PermissionResultDeny(message=..., interrupt=False)`. It runs only when the permission flow falls through to a prompt, not for tools in `allowed_tools`. It replaces the interactive prompt, so always resolve it.
- The final message is a `ResultMessage` with `subtype` `success` (with `result`) or one of `error_max_turns`, `error_during_execution`, `error_max_budget_usd`, `error_max_structured_output_retries` (with `errors`; `is_error` is true). Fields include `num_turns`, `total_cost_usd` (an estimate) and `terminal_reason`. Map each subtype to a named outcome; none is a silent success.
- In-process tools: `@tool(name, description, input_schema)` decorates `async def f(args: dict) -> dict` returning `{"content": [{"type": "text", "text": ...}]}`; `create_sdk_mcp_server(name=..., version=..., tools=[...])` wraps them, registered as `mcp_servers={"calc": server}` and named in `allowed_tools` as `mcp__calc__add` (`mcp__<server key>__<tool name>`; the page shows the pattern in an example and does not state the rule).
- Cancellation: `query()` has no interrupt. `ClaudeSDKClient.interrupt()` stops a run, and the messages already buffered must be drained with `receive_response()` before the next query. The page read up to character 100,000 of 167,208; the `ClaudeSDKClient` section was only partly read: confirm its construction before use.

Source: Claude Agent SDK (Python), code.claude.com/docs/en/agent-sdk/python, read 2026-12-15.

## MCP servers

An MCP server over the project's capabilities is built with `tooling:mcp-builder`'s Python lane (`MCPServer` from the `mcp` package), never here.

## Sources

| Package | Version on PyPI, 2026-12-15 |
|---|---|
| `anthropic` | 2.21.0 (Python 3.10+) |
| `claude-agent-sdk` | 0.2.195 (Python 3.10+) |
| `pydantic` | 2.14.4 |

Versions from `pypi.org/pypi/<package>/json`. An older installed major keeps its own API: read that version's docs, never the table above.
