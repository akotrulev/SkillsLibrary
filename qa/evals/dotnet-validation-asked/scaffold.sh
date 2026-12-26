#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/../scaffold/dotnet.sh"

copy_orders_api
create_dotnet_suite
commit_workspace
