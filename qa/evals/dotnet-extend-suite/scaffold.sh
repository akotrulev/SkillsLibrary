#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/../scaffold/dotnet.sh"

copy_orders_api
create_dotnet_suite
copy_shapes Clients/{OrderClient,AdminOrderClient}.cs Models/{NewOrderDto,OrderDto,QuantityDto,DeliveryNoteDto}.cs \
  Flows/ShippingFlow.cs Tests/OrderOwnershipTests.cs
cp "$EVALS/dotnet-extend-suite/OrderAccessTests.cs" "$SUITE/Tests/"
commit_workspace
