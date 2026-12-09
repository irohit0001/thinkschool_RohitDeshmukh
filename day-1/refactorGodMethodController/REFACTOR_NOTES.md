# Refactor Notes — OrderController.cs

The original AI-generated controller is in commit
[`64c0278`](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/blob/64c02780f2b11b42f3c10cc847c3b99db7e5ff27/day-1/refactorGodMethodController/OrderController.cs)
(copy in `src/OrderController.txt`). Line numbers below refer to that file.

Note: the original does not compile. `ILogger<OrderController>` uses a static class as a type argument (CS0718).

## Code smells

| # | Smell | Where | Why it's bad | Fix in the refactor |
|---|---|---|---|---|
| 1 | God method | L17–261 | One method does HTTP, validation, pricing, payment and saving, so it is hard to read or test. | Split into endpoint → `OrderService` → `OrderRepository` with DI. |
| 2 | Empty `catch { }` blocks | L92, 101, 191, 201 | Errors are hidden; a failed save returns 200 with no log. | Removed. Repository logs `DbUpdateException` and rethrows; `UseExceptionHandler` returns ProblemDetails. |
| 3 | Blocking EF calls in an `async` method | L53, 67, 87, 99, 113, 199… | Threads block on every database call. | `FirstOrDefaultAsync`, `CountAsync`, `SaveChangesAsync`. |
| 4 | No `CancellationToken` | L17–18 | Work continues after the client disconnects. | `ct` passed from endpoint to service, repository and EF. |
| 5 | Returns `object` | L17, 52, 132, 157, 195, 204 | Errors come back as 200 OK in six different shapes. | `Created<OrderResponse>` or `ValidationProblem` (400). |
| 6 | Several `SaveChanges()` per order | L199, 216, 220, 228, 236 | A failure halfway leaves a half-saved order. | One `SaveChangesAsync` inside a transaction. |
| 7 | Order number from `Count() + 1` | L96–104 | Same number for parallel requests; errors swallowed. | Per-day count + random suffix, no swallowed errors (collisions still possible). |
| 8 | Data changed before validation ends | L62–64, 126, 138, 146 | Stock, coupon and points are changed on orders that may be rejected. | Validate first, change data only once the order is valid. |
| 9 | Magic numbers | L35, 149, 151, 154 | Prices and limits are buried in code. | `OrderPricingOptions` from `appsettings.json`. |
| 10 | N+1 queries | L113 | One product query per order line. | One query for all products. |
| 11 | ID used before it exists | L73, 107 | New customer's order is saved with `CustomerId = 0`. | Link with navigation properties so EF sets the ID. |
| 12 | Inconsistent input cleanup | L29 | `"Express"` gets standard shipping; `"Pickup"` needs an address. | Shipping method trimmed and lower-cased. |
| 13 | Many statements on one line | L38–40, 81, 154–155, 245 | Easy to miss an `if` when reading. | One statement per line. |
| 14 | Email written to logs | L243 | Personal data ends up in logs. | Log only order number and ID. |

## Bugs

| Bug | Where | Fix |
|---|---|---|
| Off-by-one stock check (`Stock + 1 < Quantity`) lets you order one more than in stock | L116 | `Stock < Quantity` |
| Null crashes from `!` (missing customer, pickup with no address) return 500 | L24, 68, 182 | Null checks that return a 400 validation error |

## Tests

- **Unit/integration** (`tests/RefactorGodMethodController.Tests`): 8 tests: 5 unit, 2 SQLite, 1 `WebApplicationFactory`.
- **Regression** (`tests/RefactorGodMethodController.RegressionTests`): 6 HTTP tests run against both versions.

| Run | Result | CI |
|---|---|---|
| RED: original controller | 1 passed, 5 failed | [run 48003179653](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/runs/48003179653) |
| GREEN: refactor | 14 passed | [run 48003656333](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/runs/48003656333) |

To build the original for the RED run, `baseline/prepare-baseline.sh` copies it from `64c0278` and changes only the logger line that doesn't compile.

## Still not fixed

- Order numbers can still collide under heavy load.
- Two orders for the last item at the same time can both succeed.
- Saved cards store the raw payment token.
