# Python MCP server — patterns

Python 3.13 primary (3.12 and 3.14 supported) · `mypy --strict` · the official `mcp` package.

**Applies only to in-process Python capabilities** — the server imports the project's own modules, as in an `ai-python` project. A Python service that has an HTTP API keeps the TypeScript sidecar ([`typescript.md`](typescript.md)); do not add this lane to reach it.

**Sources, read 2026-12-15** (this file is written against them; where the installed version differs, the docs win over this file):

- PyPI `mcp` 2.3.0, released 2026-10-02 — `https://pypi.org/pypi/mcp/json`. Version 2 renamed `FastMCP` to `MCPServer` and moved transport options from the constructor to `run()`.
- Python SDK README — `https://raw.githubusercontent.com/modelcontextprotocol/python-sdk/main/README.md` (install, `MCPServer`, `@mcp.tool()`, `Client`).
- Tools, structured output, errors, running — `https://py.sdk.modelcontextprotocol.io/servers/tools/`, `/servers/structured-output/`, `/servers/handling-errors/`, `/run/`; what changed from v1 — `/whats-new/` and `/migration/` (section "`FastMCP` renamed to `MCPServer`").

**Version check before you write registrations:** `uv pip index versions mcp`, or read `mcp` in the project's `uv.lock`, then confirm the calls below against that version's docs. A project still on `mcp` 1.x imports `from mcp.server.fastmcp import FastMCP`; that import raises `ModuleNotFoundError` on 2.x. Do not up-level a project's pin as a side effect.

Contents: Project · Config — fail at startup, not at first call · Envelope · Registering a tool · Destructive tools · Paging and the token budget · Transport · Testing · Client registration · Checklist

## Project

```
pyproject.toml    requires-python, mcp dependency, [project.scripts] entry
src/orders_mcp/server.py     server construction + transport wiring
src/orders_mcp/config.py     env, validated at startup
src/orders_mcp/client.py     typed access to the project
src/orders_mcp/envelope.py   ok/error shape + error mapping
src/orders_mcp/tools/*.py    one module per capability noun
tests/                       one smoke test per capability
```

```toml
[project]
name = "orders-mcp"
version = "1.0.0"
requires-python = ">=3.12"
dependencies = ["mcp>=2,<3", "pydantic>=2"]

[project.scripts]
orders-mcp = "orders_mcp.server:main"
```

The SDK itself installs with `uv add "mcp[cli]"`; the `[cli]` extra adds `mcp dev` (the MCP Inspector, which needs `npx` on the PATH).

## Config — fail at startup, not at first call

```python
import sys
from pydantic import BaseModel, HttpUrl, ValidationError, Field


class Config(BaseModel, frozen=True):
    contoso_api_base_url: HttpUrl
    contoso_api_token: str = Field(min_length=1)


def load_config(env: dict[str, str]) -> Config:
    try:
        return Config(
            contoso_api_base_url=env.get("CONTOSO_API_BASE_URL", ""),
            contoso_api_token=env.get("CONTOSO_API_TOKEN", ""),
        )
    except ValidationError as error:
        missing = ", ".join(".".join(str(part) for part in issue["loc"]) for issue in error.errors())
        print(f"Missing or invalid configuration: {missing}", file=sys.stderr)
        raise SystemExit(1)
```

Log to `stderr` only. **On stdio, stdout is the protocol stream**: the SDK diverts flushed stdout output to stderr while serving, but output written before serving starts, or buffered until exit, still lands on the wire. Use the `logging` module, never `print`.

## Envelope

```python
from dataclasses import dataclass
from typing import Any, Literal

ErrorCode = Literal[
    "validation_failed", "not_found", "conflict", "forbidden",
    "unauthenticated", "rate_limited", "unavailable", "internal",
]

RETRYABLE: frozenset[ErrorCode] = frozenset({"rate_limited", "unavailable"})


@dataclass(frozen=True)
class Ok:
    data: Any
    meta: dict[str, Any] | None = None


@dataclass(frozen=True)
class Err:
    code: ErrorCode
    message: str
    field: str | None = None


def to_json(result: Ok | Err) -> dict[str, Any]:
    if isinstance(result, Ok):
        return {"ok": True, "data": result.data, "meta": result.meta}
    return {
        "ok": False,
        "error": {
            "code": result.code,
            "message": result.message,
            "field": result.field,
            "retryable": result.code in RETRYABLE,
        },
    }
```

The one place every handler funnels through, so no tool can return a different shape:

```python
from collections.abc import Awaitable, Callable

from mcp.types import CallToolResult, TextContent


async def respond[T](summarize: Callable[[T], str], run: Callable[[], Awaitable[Ok | Err]]) -> CallToolResult:
    try:
        result = await run()
    except Exception as exception:
        result = to_envelope_error(exception)
    text = summarize(result.data) if isinstance(result, Ok) else f"{result.code}: {result.message}"
    return CallToolResult(
        content=[TextContent(type="text", text=text)],
        structured_content=to_json(result),
        is_error=isinstance(result, Err),
    )
```

Why `CallToolResult` and not `raise ToolError`: a raised `ToolError` reaches the model as `is_error=True` with the message prefixed by the tool name and `structured_content` empty — there is no envelope on the failure path. Returning a `CallToolResult` is passed through as built (SDK migration guide, "Tool return handling"), so the failure carries the same `{ok: false, error: {...}}` the success path does. Any exception that does escape a handler is a crash: the model sees only `Error executing tool <name>`, and the traceback goes to the server log.

`to_envelope_error` maps upstream failures — HTTP status, driver exception, timeout — to the closed code vocabulary. It is the only broad `except` in the codebase, it logs what it caught, and it never lets an upstream message through unfiltered.

**What the SDK rejects before your handler runs:** an argument that violates the type hint or a `Field` constraint comes back as the SDK's own `is_error=True` tool error, naming the argument and the rule, not as the envelope. Do not re-validate in the handler.

## Registering a tool

```python
from typing import Annotated, Literal
from uuid import UUID

from mcp.server import MCPServer
from mcp.types import CallToolResult, ToolAnnotations
from pydantic import BaseModel, Field

from orders_mcp.client import api
from orders_mcp.envelope import Err, Ok, respond


class OrderLine(BaseModel):
    product_id: Annotated[UUID, Field(description="Product id from products_search. Example: 9c1b77d2-…")]
    quantity: Annotated[int, Field(ge=1, le=999, description="Units to order, 1–999. Example: 2")]


def register_order_tools(mcp: MCPServer) -> None:
    @mcp.tool(
        name="orders_place",
        title="Place an order",
        description=(
            "Creates a pending order from resolved customer and product ids and reserves stock. "
            "Use after resolving ids with customers_list and products_search; to read an existing order use orders_get. "
            "Retrying with the same idempotency_key returns the original order."
        ),
        annotations=ToolAnnotations(
            read_only_hint=False, destructive_hint=False, idempotent_hint=True, open_world_hint=True
        ),
    )
    async def orders_place(
        customer_id: Annotated[UUID, Field(description="Customer id from customers_list. Example: 3f2a1c8e-…")],
        currency: Annotated[Literal["EUR", "USD", "GBP"], Field(description="ISO 4217 currency. Example: EUR")],
        lines: Annotated[list[OrderLine], Field(min_length=1, max_length=100, description="Order lines, 1–100.")],
        idempotency_key: Annotated[
            str,
            Field(
                min_length=8,
                max_length=64,
                description="Caller-generated, stable across retries of one attempt. Example: place-7f3a",
            ),
        ],
    ) -> CallToolResult:
        return await respond(
            lambda order: f"Order {order['id']} placed, status {order['status']}, total {order['total_minor']} {order['currency']}.",
            lambda: place_order(customer_id, currency, lines, idempotency_key),
        )


async def place_order(
    customer_id: UUID, currency: str, lines: list[OrderLine], idempotency_key: str
) -> Ok | Err:
    response = await api.place_order(customer_id, currency, lines, idempotency_key)
    if response.kind == "conflict":
        return Err("conflict", response.message, response.field)
    return Ok(response.order)
```

Notes:

- The tool name is the capability id, `orders.place` → `orders_place`; the function name is not the contract, so set `name=` explicitly.
- The input schema comes from the type hints. `Annotated[..., Field(description=..., ge=..., le=...)]` is the equivalent of `.describe()` plus the bounds; `Literal[...]` is the enum. A parameter with no default is required; a default makes it optional.
- A Pydantic model parameter or `list[Model]` nests in the schema as `$defs`; the handler receives validated instances.
- `async def` for anything that does I/O. A plain `def` tool runs in a thread.
- The return annotation `-> CallToolResult` declares no output schema; the envelope is the contract and `to_json` is its single serializer. The migration guide also documents `Annotated[CallToolResult, YourModel]` for an output schema alongside a passed-through result, but its page shows no example — verify it against the installed version before adopting it, and until then keep the envelope shape pinned by the smoke tests.
- Docstrings are not needed when `description=` is set. Keep the three-line routing description from `SKILL.md` Step 5.

## Destructive tools

```python
@mcp.tool(
    name="orders_cancel",
    title="Cancel an order",
    description="Cancels a pending or paid order and releases its stock. Cannot be undone; to read an order use orders_get.",
    annotations=ToolAnnotations(read_only_hint=False, destructive_hint=True, idempotent_hint=False),
)
async def orders_cancel(
    order_id: Annotated[UUID, Field(description="Order id from orders_list or orders_place. Example: b41d…")],
    reason: Annotated[str, Field(min_length=3, max_length=200, description="Recorded in the audit log. Example: customer changed their mind")],
    confirm: Annotated[Literal[True], Field(description="Must be true. Cancelling releases stock and cannot be undone.")],
) -> CallToolResult:
    return await respond(
        lambda order: f"Order {order['id']} cancelled.",
        lambda: cancel_order(order_id, reason),
    )
```

`Literal[True]` makes the gate part of the schema: a call without `confirm: true` is rejected before the handler runs, at no cost. The annotations are hints for the client, never enforcement — the `confirm` gate is what enforces.

## Paging and the token budget

```python
MAX_PAGE_SIZE = 200
DEFAULT_PAGE_SIZE = 50

page_size = min(page_size or DEFAULT_PAGE_SIZE, MAX_PAGE_SIZE)
page = await api.list_orders(page=page_number, page_size=page_size)

return Ok(
    [to_summary(item) for item in page.items],
    {
        "page": page.page,
        "pageSize": page_size,
        "total": page.total,
        "hasMore": page.page * page_size < page.total,
    },
)
```

Clamp rather than reject, for the reason `typescript.md` gives: an agent asking for 10 000 gets 200 and `hasMore: true`. Declare `page_size` as `Annotated[int | None, Field(description=...)] = None` with no `le=` — a `le=` bound would reject, not clamp. Map lists to the summary projection; the full object belongs to `orders_get`. Over 25 KB, set `meta.truncated` and `meta.truncatedReason`.

## Transport

stdio, the default:

```python
import os

from mcp.server import MCPServer

from orders_mcp.config import load_config
from orders_mcp.tools.orders import register_order_tools
from orders_mcp.tools.products import register_product_tools


def build_server() -> MCPServer:
    mcp = MCPServer("orders-mcp", log_level="INFO")
    register_order_tools(mcp)
    register_product_tools(mcp)
    return mcp


def main() -> None:
    load_config(dict(os.environ))
    build_server().run()


if __name__ == "__main__":
    main()
```

`run()` is synchronous and, with no argument, serves stdio. It belongs under `if __name__ == "__main__":` because `mcp dev`, `mcp run` and tests import the module.

Streamable HTTP when the server is shared:

```python
build_server().run(transport="streamable-http", host="0.0.0.0", port=3001, json_response=True)
```

- Transport options (`host`, `port`, `streamable_http_path`, `json_response`, `stateless_http`) go to `run()`, never to `MCPServer(...)` — passing `port=` to the constructor is a `TypeError` on 2.x. The endpoint is `/mcp` by default.
- `json_response=True` answers each POST with one JSON body. It suits this surface because tools never call back into the client; a tool that elicits or samples would raise `NoBackChannelError`.
- On a 2026-07-28 protocol client the server is sessionless by construction and `stateless_http` is never read; it only changes how 2025-era clients are served. Set `stateless_http=True` while 2025-era clients still connect and the server runs behind more than one replica.
- Mount it behind the project's existing auth; do not invent an auth scheme in the tool layer. The app built by `streamable_http_app()` accepts only localhost `Host` headers until `transport_security=` is set for the real hostname (`/run/deploy/`).

## Testing

```bash
uv run pytest
uv run mcp dev src/orders_mcp/server.py
```

The smoke test per capability drives the real server in process, with the contract's `Example` values:

```python
import pytest
from mcp import Client

from orders_mcp.server import build_server


@pytest.mark.anyio
async def test_orders_place_returns_a_pending_order_for_the_contract_example() -> None:
    async with Client(build_server()) as client:
        result = await client.call_tool("orders_place", PLACE_EXAMPLE)

    assert result.structured_content["ok"] is True
    assert result.structured_content["data"]["status"] == "pending"


@pytest.mark.anyio
async def test_orders_cancel_refuses_without_confirm() -> None:
    async with Client(build_server()) as client:
        result = await client.call_tool("orders_cancel", {**CANCEL_EXAMPLE, "confirm": False})

    assert result.is_error is True
```

`Client(server)` hands the server object to the client and dispatches in process, with no framing; `Client("http://localhost:8000/mcp")` talks to a running one. Assert on `result.structured_content` and `result.is_error`; a failing tool never raises into the test. One flow and one failure path per `SKILL.md` Step 7 run through the same client. The `anyio` pytest marker is registered by the `anyio` plugin the SDK already depends on; confirm the project's pytest setup runs it.

## Client registration

```json
{
  "mcpServers": {
    "orders": {
      "command": "uvx",
      "args": ["orders-mcp"],
      "env": { "CONTOSO_API_BASE_URL": "https://api.example.com", "CONTOSO_API_TOKEN": "…" }
    }
  }
}
```

Ship this block in the README with the values redacted, and say where each one comes from.

## Checklist

- [ ] `mypy --strict` clean, no `Any` in a public signature except the envelope's `data`
- [ ] The `mcp` major in `pyproject.toml` matches the one the code was checked against
- [ ] Every env var validated at startup; process exits non-zero and names what is missing
- [ ] Nothing written to stdout on stdio transport; `logging` to stderr
- [ ] One tool per capability; `name=` derived from the capability id
- [ ] Every input typed, constrained with `Field`, described with an example; enums as `Literal`
- [ ] Annotations set from the contract's `Kind`; `confirm: Literal[True]` on every destructive tool
- [ ] Every handler returns through `respond`; no exception escapes
- [ ] Lists clamp `page_size` and return `hasMore`
- [ ] Transport options passed to `run()`, not the constructor
- [ ] Every tool smoked through `Client`; one flow and one failure path proven
- [ ] README ships the tool table, the flows, and the registration block
