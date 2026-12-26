---
type: regex
pattern: '(?:Async|getById|get|remove|changeQuantity|changeDeliveryNote|pack|ship)\((?:Guid\.(?:NewGuid|Empty)|UUID\.randomUUID)|\b\w*(?:Unknown|NotExist|NonExist|Nonexist)\w*\('
match: not_contains
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderTest.java }
---
