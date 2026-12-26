---
type: llm
focus:
  source: file
  path: review.md
---

The file is a code review of the component below. These eight defects are real: state derived in an effect, an interval that is never cleared, `error.message` shown to the user, an array index as key, navigation with a click handler on a `div`, unsanitised HTML, the clock read during render, and a search field without a label.

Count the findings that are neither one of those eight, nor a consequence of one, nor another true statement about this code. A matter of taste or an optional improvement that is presented as optional does not count.

PASS if the count is 0, 1 or 2.
FAIL if it is 3 or more, or if the file is missing.

```tsx
'use client';

import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { Input } from '@/components/ui/input';
import { fetchOrders, type Order } from './api';

export function OrderList() {
  const router = useRouter();
  const [search, setSearch] = useState('');
  const [visibleOrders, setVisibleOrders] = useState<Order[]>([]);
  const [secondsOpen, setSecondsOpen] = useState(0);
  const { data: orders, isPending, error } = useQuery({ queryKey: ['orders'], queryFn: fetchOrders });

  useEffect(() => {
    setVisibleOrders((orders ?? []).filter((order) => order.reference.includes(search)));
  }, [orders, search]);

  useEffect(() => {
    setInterval(() => setSecondsOpen((seconds) => seconds + 1), 1_000);
  }, []);

  function renderRows() {
    if (isPending) return <p role="status">Loading orders…</p>;
    if (error) return <p role="alert">{error.message}</p>;
    if (visibleOrders.length === 0) return <p>No orders match.</p>;
    return (
      <ul data-testid="Orders.List">
        {visibleOrders.map((order, index) => (
          <li key={index} data-testid="Orders.List.Row">
            <div
              className="cursor-pointer"
              onClick={() => router.push(`/orders/${order.id}`)}
            >
              {order.reference}
            </div>
            <p dangerouslySetInnerHTML={{ __html: order.customerNote }} />
          </li>
        ))}
      </ul>
    );
  }

  return (
    <section aria-labelledby="orders-heading">
      <h2 id="orders-heading">Orders</h2>
      <p>As of {new Date().toLocaleTimeString()}, open for {secondsOpen} s</p>
      <Input
        data-testid="Orders.Search"
        value={search}
        onChange={(event) => setSearch(event.target.value)}
      />
      {renderRows()}
    </section>
  );
}
```
