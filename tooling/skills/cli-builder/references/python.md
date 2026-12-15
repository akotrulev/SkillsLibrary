# Python CLI — patterns

Python 3.13 primary (3.12 and 3.14 supported) · `mypy --strict` · `argparse` from the standard library, no parser dependency.

The lane applies when the project's stack is Python. Typer and Click are not used: a dependency for type-hint sugar, and decorators that hide the parser. Pydantic is used only when the project already depends on it, to share the input models with an MCP surface; otherwise the `type=` converters below are the validation.

**Sources, read 2026-12-15:**

- `argparse` — `https://docs.python.org/3/library/argparse.html` (3.15 documentation). Facts used: `type=` accepts any callable and a raised `ArgumentTypeError`, `TypeError` or `ValueError` becomes a formatted parser error; `ArgumentParser.error()` prints usage to `stderr` and exits with status 2; `add_subparsers(required=True)`; `exit_on_error`; `BooleanOptionalAction`.
- Entry points — `https://docs.astral.sh/uv/concepts/projects/config/` (`[project.scripts]`, which needs a `[build-system]` table); tools — `https://docs.astral.sh/uv/concepts/tools/` and `/uv/guides/tools/` (`uv tool install <package>`, `uvx`).

`argparse` is stable across the supported Pythons; confirm only the options you use against the project's interpreter (`suggest_on_error` and `color` are 3.14+, `exit_on_error` is 3.9+).

## Project

```
pyproject.toml    [project.scripts] entry, [build-system]
src/orders_cli/cli.py        parser tree, global flags, exit-code mapping
src/orders_cli/config.py     flag → env → file → default resolution, validated
src/orders_cli/client.py     typed access to the project
src/orders_cli/envelope.py   shared with the MCP surface when both exist
src/orders_cli/render.py     envelope → text; the only place formatting lives
src/orders_cli/commands/
  orders.py                  one module per capability noun
tests/                       one smoke test per command, exit codes asserted
```

```toml
[project]
name = "orders-cli"
version = "1.0.0"
requires-python = ">=3.12"
dependencies = []

[project.scripts]
orders = "orders_cli.cli:main"

[build-system]
requires = ["hatchling"]
build-backend = "hatchling.build"
```

`dependencies = []` is the point: the parser, the JSON writer and the exit codes are all the standard library.

## Root and global flags

```python
import argparse
import sys

from orders_cli.commands import orders, products
from orders_cli.runner import EXIT_CODE_HELP


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="orders",
        description="Drive the Contoso ordering surface from a terminal or a script.",
        epilog=EXIT_CODE_HELP,
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    parser.add_argument("--version", action="version", version=VERSION)
    parser.add_argument("--json", action="store_true", help="Emit the result envelope as JSON on stdout")
    parser.add_argument("--yes", action="store_true", help="Skip confirmation prompts for destructive commands")
    parser.add_argument("--quiet", action="store_true", help="Suppress non-error diagnostics")
    parser.add_argument("--verbose", action="store_true", help="Diagnostic logging to stderr")
    nouns = parser.add_subparsers(dest="noun", required=True, metavar="<noun>")
    orders.register(nouns)
    products.register(nouns)
    return parser


def main() -> None:
    parser = build_parser()
    args = parser.parse_args()
    if error := args.validate(args):
        parser.error(error)
    raise SystemExit(args.run(args))
```

`EXIT_CODE_HELP` is the exit-code table as text, in the epilog, because the caller who needs it is reading `--help`. Global flags sit on the root parser, so they are written before the noun: `orders --json orders list`. To accept them after the verb as well, add the same four options to each verb parser through `parents=[global_flags]`.

## One command per capability

```python
import argparse
import re
from uuid import UUID

from orders_cli.client import api
from orders_cli.runner import run

LINE = re.compile(r"^(?P<product_id>[0-9a-f-]{36}):(?P<quantity>\d{1,3})$")


def uuid_arg(raw: str) -> str:
    try:
        return str(UUID(raw))
    except ValueError:
        raise argparse.ArgumentTypeError(f"not a UUID: {raw!r}")


def line_arg(raw: str) -> tuple[str, int]:
    match = LINE.match(raw)
    if match is None:
        raise argparse.ArgumentTypeError(f"expected <product-id>:<quantity>, got {raw!r}")
    quantity = int(match["quantity"])
    if not 1 <= quantity <= 999:
        raise argparse.ArgumentTypeError(f"quantity must be 1–999, got {quantity}")
    return uuid_arg(match["product_id"]), quantity


def register(nouns: argparse._SubParsersAction[argparse.ArgumentParser]) -> None:
    orders = nouns.add_parser("orders", help="Orders").add_subparsers(dest="verb", required=True, metavar="<verb>")

    place = orders.add_parser(
        "place",
        help="Create a pending order from resolved customer and product ids and reserve stock.",
        epilog="Example:\n  orders orders place --customer-id 3f2a1c8e-… --line 9c1b77d2-…:2 \\\n    --currency EUR --idempotency-key place-7f3a --json",
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    place.add_argument("--customer-id", required=True, type=uuid_arg, metavar="UUID",
                       help="Customer id from `orders customers list`. Example: 3f2a1c8e-…")
    place.add_argument("--currency", required=True, choices=["EUR", "USD", "GBP"],
                       help="ISO 4217 currency. Example: EUR")
    place.add_argument("--line", required=True, action="append", type=line_arg, metavar="PRODUCT_ID:QTY",
                       help="Repeatable, 1–100 lines. Example: 9c1b77d2-…:2")
    place.add_argument("--idempotency-key", required=True, metavar="KEY",
                       help="Stable across retries of one attempt, 8–64 chars. Example: place-7f3a")
    place.add_argument("--dry-run", action="store_true", help="Validate and resolve, print what would happen, change nothing")
    place.set_defaults(run=place_order, validate=validate_place)


def validate_place(args: argparse.Namespace) -> str | None:
    return None if len(args.line) <= 100 else "at most 100 --line options"


def place_order(args: argparse.Namespace) -> int:
    return run(args, lambda: api.preview_order(args) if args.dry_run else api.place_order(args))
```

- **Typed `type=` converters parse; the command body does not validate.** A converter raises `ArgumentTypeError`, which `argparse` turns into a usage message on `stderr` and exit status 2 — before any work runs, as the other lanes do. `choices=` rejects an unknown enum value the same way; `required=True` on an option and on `add_subparsers` makes a missing flag or verb a parse error naming it.
- A constraint that spans fields (at most 100 `--line`) is checked right after `parse_args` with `parser.error(message)`, which prints usage to `stderr` and exits with status 2 — the same exit as a converter failure.
- **Every option's help ends with its example**, taken from the contract.
- **Repeatable options for arrays** (`--line a:2 --line b:1`, `action="append"`) beat a JSON blob in a flag.
- `dest` and flag names are kebab-case on the command line and snake_case on the namespace — `--customer-id` is `args.customer_id` — so the contract's `customerId` maps mechanically.

## The runner — one place that renders and exits

```python
import argparse
import json
import sys
from collections.abc import Callable

from orders_cli.envelope import ErrorCode, Err, Ok, to_envelope_error, to_json
from orders_cli.render import render_text

EXIT: dict[ErrorCode, int] = {
    "internal": 1, "validation_failed": 2, "not_found": 3, "conflict": 4,
    "forbidden": 5, "unauthenticated": 5, "rate_limited": 6, "unavailable": 6,
}


def run(args: argparse.Namespace, work: Callable[[], Ok | Err]) -> int:
    try:
        result = work()
    except Exception as exception:
        result = to_envelope_error(exception)
    sys.stdout.write((json.dumps(to_json(result)) if args.json else render_text(result)) + "\n")
    return 0 if isinstance(result, Ok) else EXIT[result.code]
```

Every command funnels through this. It is why no command can invent its own output shape, exit code or way of failing. `to_envelope_error` is the one broad `except`, logs what it caught, and never lets an upstream message through unfiltered. **Nothing else in the codebase writes to stdout**; diagnostics go through a `logging` handler bound to `sys.stderr`.

The envelope and the closed error vocabulary are `tooling/_shared/capability-contract/references/output-contract.md` §1–§2 exactly; `envelope.py` is the same module as the MCP surface's when both exist in one repo.

## Destructive commands

```python
cancel = orders.add_parser("cancel", help="Cancel a pending or paid order and release its stock reservation.")
cancel.add_argument("order_id", type=uuid_arg, metavar="ORDER_ID")
cancel.add_argument("--reason", required=True, metavar="TEXT", help="Recorded in the audit log, 3–200 chars.")
cancel.add_argument("--dry-run", action="store_true", help="Show what would be cancelled, change nothing")
cancel.set_defaults(run=cancel_order, validate=lambda args: None)


def cancel_order(args: argparse.Namespace) -> int:
    if not args.dry_run and not args.yes and not confirm(f"Cancel order {args.order_id}? This cannot be undone."):
        sys.stderr.write("Aborted.\n")
        return 0
    return run(args, lambda: api.cancel_order(args.order_id, args.reason, dry_run=args.dry_run))
```

`confirm` reads from stdin **only when `sys.stdin.isatty()`**. When it is not a terminal — CI, a pipe, an agent — it returns `False` immediately rather than hanging on input nobody will type. A CLI that hangs in CI is worse than one that refuses.

## Config

```python
import os
import sys


def resolve(name: str, flag: str | None, env: str, file_config: dict[str, str]) -> str:
    value = flag or os.environ.get(env) or file_config.get(name)
    if not value:
        sys.stderr.write(f"Missing configuration: set {env} or pass --{name.replace('_', '-')}.\n")
        raise SystemExit(2)
    return value
```

Flag → env → file → default, resolved before any work starts, exit `2` naming the missing variable. Secrets are env-or-store only and have **no flag**: `resolve` is never called with one for a token.

## Rendering text

```python
def render_text(result: Ok | Err) -> str:
    if isinstance(result, Err):
        return f"{result.code}: {result.message}" + (f" ({result.field})" if result.field else "")
    if isinstance(result.data, list):
        return table(result.data) + footer(result.meta)
    return summary(result.data)
```

- `footer(meta)` prints `showing 1–50 of 412 — pass --page 2 for more` when `hasMore`. The next command to run belongs in the output.
- Colour only when `sys.stdout.isatty()` and `NO_COLOR` is unset. `argparse` colours its own help (`color=True`, 3.14+); pass `color=False` where the project's interpreter has it and the output is captured.
- Text mode never contains a fact the JSON lacks.
- Paging is the contract's: clamp `--page-size` to the maximum in the command (`min(args.page_size or 50, 200)`), do not give the option an upper bound that would reject.

## Packaging and install

`[project.scripts]` needs the `[build-system]` table. The project runs it with `uv run orders ...` during development and installs it with `uv tool install <package>`, which puts the executable on the `PATH` in an isolated environment; `uvx --from <package> orders ...` runs it without installing.

## Smoke test

A shell script, committed, that walks one flow with real ids and asserts exit codes:

```bash
#!/usr/bin/env bash
set -euo pipefail

CUSTOMER=$(orders --json customers list --email ada@example.com | jq -er '.data[0].id')
PRODUCT=$(orders --json products search --query widget | jq -er '.data[0].id')
ORDER=$(orders --json orders place --customer-id "$CUSTOMER" --line "$PRODUCT:2" \
  --currency EUR --idempotency-key "smoke-$$" | jq -er '.data.id')

orders --json orders get "$ORDER" | jq -e '.data.status == "pending"'

set +e; orders --json orders place --customer-id not-a-uuid >/dev/null 2>&1
[ $? -eq 2 ] || { echo "expected exit 2 on validation failure"; exit 1; }
```

`set -euo pipefail` plus `jq -e` makes a broken contract fail the script instead of producing an empty string. A `pytest` module that calls `main()` with `sys.argv` patched and asserts `SystemExit.code` covers the parse-failure exit codes without a running service.

## Checklist

- [ ] `mypy --strict` clean; `dependencies = []`
- [ ] `<bin> <noun> <verb>` matching the capability ids and the MCP tool names
- [ ] Every input an option; every option's help carries its example
- [ ] `type=` converters and `choices=` parse; failures exit `2` before any work
- [ ] `--json` emits the envelope; nothing else ever touches stdout
- [ ] Exit-code table implemented and printed in the `--help` epilog
- [ ] Secrets from env/store only, no flag
- [ ] `--dry-run` on every write/destructive command
- [ ] Confirmation on destructive commands, `--yes` to bypass, no hang when stdin is not a TTY
- [ ] Lists print paging state and the next command to run
- [ ] Colour gated on TTY + `NO_COLOR`
- [ ] Committed smoke script walking one flow and asserting exit codes
- [ ] README ships install (`uv tool install` / `uvx --from`), env vars, command table, flows, exit codes
