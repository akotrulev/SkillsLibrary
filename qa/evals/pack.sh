#!/usr/bin/env bash
# Usage: pack.sh <plugin> <new folder>
# Copies this checkout into the folder, uncommitted edits included, with the plugin.json that `claude plugin eval` needs:
# the plugins of this library exist only as entries of .claude-plugin/marketplace.json.
set -euo pipefail

plugin="$1"
folder="$2"
library="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"

mkdir "$folder"
git -C "$library" ls-files -z --cached --others --exclude-standard | tar -C "$library" --null -T - -cf - | tar -C "$folder" -xf -
python3 - "$plugin" "$folder/.claude-plugin" <<'PYTHON'
import json
import pathlib
import sys

plugin, folder = sys.argv[1], pathlib.Path(sys.argv[2])
marketplace = folder / "marketplace.json"
catalog = json.loads(marketplace.read_text())
entry = next(entry for entry in catalog["plugins"] if entry["name"] == plugin)
manifest = {key: value for key, value in entry.items() if key not in ("source", "strict", "category", "dependencies")}
(folder / "plugin.json").write_text(json.dumps(manifest, indent=2))
marketplace.unlink()
PYTHON
