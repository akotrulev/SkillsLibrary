#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/../scaffold/java.sh"

copy_orders_api
create_java_suite
commit_workspace
