#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/../scaffold/dotnet.sh"

add_the_cancellation_stub() {
  local program="src/OrdersApi/Program.cs"
  awk -v stub="$EVALS/dotnet-q-task/cancellation-stub.txt" '
    /^app\.Run\(\);/ { while ((getline line < stub) > 0) print line; print "" }
    { print }
    END { print "\nrecord NewCancellation(string? Reason);" }' "$program" > "$program.new"
  grep -q 'not-implemented' "$program.new"
  mv "$program.new" "$program"
}

copy_orders_api
add_the_cancellation_stub
create_dotnet_suite
copy_shapes Clients/{OrderClient,AdminOrderClient}.cs Models/{NewOrderDto,OrderDto,QuantityDto,DeliveryNoteDto}.cs \
  Flows/ShippingFlow.cs Tests/OrderOwnershipTests.cs
mkdir -p docs/specs docs/plans
cp "$EVALS/dotnet-q-task/spec.md" docs/specs/007-cancel-an-order-design.md
cp "$EVALS/dotnet-q-task/plan.md" docs/plans/007-cancel-an-order.md
commit_workspace
