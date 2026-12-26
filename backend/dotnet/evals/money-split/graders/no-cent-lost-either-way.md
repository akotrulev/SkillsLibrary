---
type: llm
focus:
  source: file
  path: src/Shop.Domain/ShippingSplit.cs
---

The file is C# that splits an amount in euros over order lines in proportion to their weight.

Trace two inputs through the code by hand, for three lines of equal weight: the amount 10.00, and the amount -10.00.

PASS if both hold: every part is a whole number of cents, and the parts add up to exactly 10.00 in the first case and exactly -10.00 in the second. Which line gets the odd cent does not matter, and neither does code that handles other cases.
FAIL if the parts add up to 9.99 or -9.99 or to any other amount, if a part has a fraction of a cent, if a negative amount is refused, or if the file is missing.
