# Refactor Notes — OrderController.cs

The original, unmodified AI-generated controller is in git history at commit
[`64c0278`](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/blob/64c02780f2b11b42f3c10cc847c3b99db7e5ff27/day-1/refactorGodMethodController/OrderController.cs)
(`day-1/refactorGodMethodController/OrderController.cs`). A commented-out copy is kept in
[`src/OrderController.txt`](src/OrderController.txt). **Line numbers below refer to the original file at `64c0278`.**

Refactored code: [`src/Endpoints/OrderEndpoints.cs`](src/Endpoints/OrderEndpoints.cs) (HTTP),
[`src/Services/OrderService.cs`](src/Services/OrderService.cs) (business rules),
[`src/Repositories/OrderRepository.cs`](src/Repositories/OrderRepository.cs) (EF Core data access).

Regression tests named below are in
[`tests/RefactorGodMethodController.RegressionTests`](tests/RefactorGodMethodController.RegressionTests/OrderEndpointRegressionTests.cs)
and run against **both** implementations (see the README for the RED and GREEN runs).

## Finding before the smells: the original does not compile

Line 18 declares `ILogger<OrderController> logger`, but `OrderController` is a `static class`, and C# does not
allow a static type as a generic type argument (`error CS0718`). The submitted original therefore never built,
so nobody could have run it. Nothing caught this because there was no build and no tests (smell 12). To get RED
evidence, the baseline harness in [`baseline/`](baseline/) builds a copy in which that one type argument is
replaced with a non-static logger category type. The harness checks that only one line changed. Nothing else in
the original is altered.

## Summary

| # | Smell | Original location | Regression test (RED → GREEN) |
|---|---|---|---|
| 1 | God method | L17–261 | — (structural) |
| 2 | Empty `catch { }` blocks swallow errors | L92–94, L101–103, L191–193, L201–203 | — |
| 3 | Blocking EF calls inside an `async` method | L53, 67, 87, 99, 113, 199, 216, 220, 228, 236 | — |
| 4 | No `CancellationToken` | L17–18 | — |
| 5 | Returns `object`; errors sent as `200 OK` | L17, 52, 132, 157, 195, 204, 246 | `InvalidEmail_ReturnsValidationProblem_AndPersistsNothing` |
| 6 | Off-by-one stock check (bug) | L116 | `QuantityOneAboveStock_IsRejected_AndStockIsUnchanged` |
| 7 | Null-forgiving `!` hides null derefs (bug) | L24, 68, 111–116, 182 | `MissingCustomer_ReturnsBadRequest_NotServerError`, `PickupWithoutAddressOrToken_CreatesPayAtPickupOrder` |
| 8 | Several `SaveChanges()` calls per order (not atomic) | L199, 216, 220, 228, 236 | — |
| 9 | Order number from `Count() + 1` inside a swallowed `try` | L96–104 | — |
| 10 | State changed before validation finishes | L62–64, 79, 126–130, 138, 146 | covered by the unit/component tests |
| 11 | Magic numbers and strings | L35, 38–39, 149, 151, 154 | — |
| 12 | No tests (process gap) | whole project | — |
| 13 | N+1 product queries | L111–113 | — |
| 14 | Uses database-generated IDs before they exist | L73, L107 | `NewCustomer_OrderReferencesThePersistedCustomer` |
| 15 | Input normalised in some places but not others | L29 vs L24–30 | — |
| 16 | Several statements on one line | L38–40, 49, 81, 154–155, 245 | — |
| 17 | Personal data (email) written to logs | L243–244 | — |

Items 1–5, 8–11 and 13–17 are code smells (14). Items 6 and 7 are concrete bugs that the smells allowed, and
item 12 is a gap in the development process.

---

## Details

### 1. One giant method doing everything (God method)
- **Location:** `CreateOrder`, L17–261 (about 245 lines in one method).
- **Problem:** `CreateOrder` mixes HTTP shaping, validation, customer upsert, coupon lookup, pricing, payment, persistence, notifications, fulfilment, and logging.
- **Why it matters:** It is hard to read, and you cannot test one piece without running the whole thing.
- **Consequences:** Changing one rule can break another part. Most rules can only be tested through HTTP with a real database.
- **My fix:** Split the work into three layers using Dependency Injection (DI): an endpoint for HTTP, a service for order rules, and a repository for database work.
- **How the refactor addresses it:** `OrderEndpoints` only maps the outcome to `TypedResults`. `OrderService` holds the rules and depends on `IOrderRepository`. `OrderRepository` owns EF Core. All three are registered in `Program.cs`. The unit tests drive `OrderService` through a fake repository, which was impossible before.

### 2. Four empty `catch { }` blocks hiding errors
- **Location:** L92–94 (coupon lookup), L101–103 (order number), L191–193 (payment), L201–203 (`SaveChanges`).
- **Problem:** The `catch` blocks are empty, so every exception is silently swallowed.
- **Why it matters:** When something fails, nothing is logged and the bug stays hidden.
- **Consequences:** A database failure during the coupon lookup silently drops the customer's discount. A failed save at L199 returns `{ success = false, status = "save_failed" }` with **HTTP 200** and no log entry.
- **My fix:** Remove the empty catches. Catch only specific exceptions, log them with `ILogger`, and let the global handler return `ProblemDetails`.
- **How the refactor addresses it:** There are no empty catches. `OrderRepository.SaveOrderAsync` catches `DbUpdateException`, logs it with the order number, and rethrows. `AddProblemDetails()` and `UseExceptionHandler()` turn unhandled exceptions into a standard 500 `ProblemDetails` response.

### 3. Blocking database calls inside an `async` method
- **Location:** `FirstOrDefault` (L53, 67, 87, 113), `Count` (L99), `SaveChanges` (L199, 216, 220, 228, 236). The method is declared `async Task<object>` but contains no `await`.
- **Problem:** The method uses synchronous EF Core calls instead of the `Async` versions.
- **Why it matters:** A request thread is blocked for every database round trip.
- **Consequences:** Under load, the thread pool runs short and latency goes up for every endpoint, not just this one.
- **My fix:** Use `FirstOrDefaultAsync`, `CountAsync`, `ToDictionaryAsync`, and `SaveChangesAsync` with `await` throughout.
- **How the refactor addresses it:** Every repository method is async (`OrderRepository.cs`), and the service and endpoint `await` them.

### 4. No `CancellationToken` passed around
- **Location:** Handler signature, L17–18.
- **Problem:** If the client disconnects, the server keeps running queries and writes.
- **Why it matters:** It wastes CPU, connections, and database work on requests nobody is waiting for.
- **Consequences:** When requests time out and clients retry, abandoned requests pile up and add more load.
- **My fix:** Take a `CancellationToken` in the endpoint and pass it to the service, the repository, and every EF Core `Async` call.
- **How the refactor addresses it:** The endpoint lambda takes `CancellationToken ct`, which flows through `IOrderService.CreateOrderAsync(request, ct)` into every `IOrderRepository` method, `BeginTransactionAsync`, `SaveChangesAsync`, and `CommitAsync`.

### 5. Returning `object` instead of typed responses
- **Location:** Return type at L17. Anonymous result objects at L52, 132, 157, 195, 204, and 246–260.
- **Problem:** The method returns `Task<object>`, with six different anonymous response shapes. ASP.NET serialises all of them with **HTTP 200**, including the error ones.
- **Why it matters:** Callers cannot rely on the HTTP status code and must read a `success` flag from the body. There is no OpenAPI contract.
- **Consequences:** Retries, proxies, monitoring, and generated clients all treat a rejected order as a success.
- **My fix:** Return `Results<Created<OrderResponse>, ValidationProblem>` built with `TypedResults`.
- **How the refactor addresses it:** `OrderEndpoints` returns `201 Created` with a `Location` header and an `OrderResponse` record, or `400` with `application/problem+json`.
- **Regression evidence:** `InvalidEmail_ReturnsValidationProblem_AndPersistsNothing` fails on the original (`Expected: BadRequest, Actual: OK`) and passes on the refactor.

### 6. Off-by-one bug in the stock check (`product.Stock + 1 < line!.Quantity`) — bug
- **Location:** L116.
- **Problem:** The `+ 1` lets a customer order one more item than is in stock.
- **Why it matters:** Stock can go below zero.
- **Consequences:** The shop oversells and has to cancel orders that were already paid for.
- **My fix:** `product.Stock < line.Quantity`, plus a test for exact stock and for one item too many.
- **How the refactor addresses it:** `OrderService` checks `product.Stock - reservedQuantity < line.Quantity`, which also counts repeated lines for the same product.
- **Regression evidence:** `QuantityOneAboveStock_IsRejected_AndStockIsUnchanged` fails on the original (the order is saved: `Expected: 0, Actual: 1` orders) and passes on the refactor. `ExactStock_IsAccepted_AndStockReachesZero` passes on both, which shows the test is not simply rejecting everything.

### 7. Null crashes (`NullReferenceException`) on missing data — bug
- **Location:** `request.Customer!.Email` (L24), `request.Address!.PostalCode` inside an EF query (L68), `request.Lines!` and `line!` (L111–116), `request.PaymentToken!` (L182).
- **Problem:** The null-forgiving `!` operator only silences the compiler. The values can still be null at runtime. For example, `Address` is legitimately null on a `"pickup"` order.
- **Why it matters:** Missing data crashes the request instead of returning a clean validation error.
- **Consequences:** Clients get a 500 for input that is either invalid (no customer) or valid (pickup without an address), and the crash may be logged as a server fault.
- **My fix:** Check for null first and return `ValidationProblem`. Only look up an address when one was supplied.
- **How the refactor addresses it:** `OrderService` returns a `Customer` validation error when the customer is null, removes `!` from the request, skips the address lookup when `request.Address is null`, and rejects null line entries.
- **Regression evidence:** `MissingCustomer_ReturnsBadRequest_NotServerError` (original returns `500`) and `PickupWithoutAddressOrToken_CreatesPayAtPickupOrder` (original returns `500`: `InvalidOperationException` caused by a `NullReferenceException` while EF evaluates `request.Address!.PostalCode`) both fail on the original and pass on the refactor.

### 8. Calling `SaveChanges()` several times for one order
- **Location:** L199, 216, 220, 228, 236.
- **Problem:** The order is saved first, then payment, redemption, and notifications, then the status, the fulfilment job, and the saved card, each in its own save.
- **Why it matters:** A failure partway through leaves a half-written order.
- **Consequences:** For example, an order can exist with no `Payment` row, or with a confirmed status but no fulfilment job. Because the first save is wrapped in an empty catch (smell 2), the failure is not even visible.
- **My fix:** Build all the rows, then save them once inside a transaction.
- **How the refactor addresses it:** `OrderService` builds an `OrderWriteSet`. `OrderRepository.SaveOrderAsync` adds every row and makes one `SaveChangesAsync` call inside `BeginTransactionAsync` and `CommitAsync`. Navigation properties (`Payment.Order`, `Notification.Order`, and so on) let EF fill in foreign keys within that single save.

### 9. Order number uses `Count() + 1` inside a hidden error block
- **Location:** L96–104.
- **Problem:** `db.Orders.Count() + 1` counts **all** orders ever placed, not just today's, and errors fall back to a GUID without any log.
- **Why it matters:** Two requests running at the same time read the same count and get the same order number. The number is also not a per-day sequence, even though it includes the date.
- **Consequences:** Duplicate order numbers, and when the count fails, order numbers silently change format.
- **My fix:** Generate the order number without swallowing exceptions.
- **How the refactor addresses it (partly):** The number is now `O-yyyyMMdd-{today's count + 1}-{4 random hex}` and no exception is swallowed. Duplicates are much less likely but **still possible**: there is no unique index on `OrderNumber`, and concurrent requests can still read the same count. A database sequence or unique index would fully fix this. That is recorded as a known limitation.

### 10. Changing data before validation finishes
- **Location:** Customer updated at L62–64, address added at L79, stock decremented at L126 and inventory row added at L127–130, `coupon.Uses++` at L138, points deducted at L146. All of this happens before the remaining validation returns at L156–157 and L195.
- **Problem:** Tracked entities are modified while the request may still be rejected.
- **Why it matters:** The early-return paths call no `SaveChanges`, but they leave tracked entities changed in the scoped `DbContext`. Anything else that saves in the same scope would write them.
- **Consequences:** Stock, coupon, and points data can be corrupted, and the code can only be followed by tracing the whole method.
- **My fix:** Validate everything first, calculate totals, and only apply changes once the order is known to be valid.
- **How the refactor addresses it:** `OrderService` tracks requested quantities in `reservedQuantities` and only updates customer, stock, coupon, and points after every validation and payment check has passed. This is covered by `Component_StockRejection_DoesNotPersistNewCustomer` and `Unit_PaymentProcessorError_ReturnsPaymentTokenValidationError` (stock unchanged).

### 11. Magic numbers and strings
- **Location:** Shipping `20m`/`8m` (L35), `+5m` above `20` items (L151), tax `0.08m` (L149), `5000m` approval limit (L154), currencies `USD/CAD/EUR` (L39), and limits `120`, `40`, `99` (L38–39, L47).
- **Problem:** Business rules are hard-coded inside the handler.
- **Why it matters:** Any price or rule change means editing and redeploying a 245-line method.
- **Consequences:** The same value appears in several places and drifts out of sync. Tests cannot change prices without editing code.
- **My fix:** Move pricing values into configuration.
- **How the refactor addresses it:** `OrderPricingOptions` is bound from the `OrderPricing` section of `appsettings.json` and injected with `IOptions<OrderPricingOptions>`, and tests pass their own values. The supported currencies are one `static readonly HashSet`. Validation limits such as 120, 40, and 99 are still literals in `OrderService`.

### 12. No tests at all (process gap)
- **Location:** The whole project at `64c0278` had no test project.
- **Problem:** No unit or integration tests.
- **Why it matters:** You cannot prove the refactor kept the right behaviour and fixed the bugs.
- **Consequences:** The compile error and the bugs in smells 5, 6, 7, and 14 were never noticed.
- **My fix:** Unit tests, a `WebApplicationFactory` integration test, and regression tests that run against both implementations.
- **How the refactor addresses it:** `RefactorGodMethodController.Tests` has 8 tests: 5 unit, 2 SQLite component, and 1 `WebApplicationFactory` integration test. `RefactorGodMethodController.RegressionTests` has 6 HTTP regression tests that run against both the original and the refactor.

### 13. N+1 product queries
- **Location:** L111–113. `db.Products.FirstOrDefault(...)` runs once per order line, inside the loop.
- **Problem:** A 40-line order (the maximum allowed) makes 40 separate database round trips just to load products.
- **Why it matters:** Latency grows with the number of lines and the database does unnecessary work.
- **Consequences:** Large orders are slow and add a lot of database load, made worse because the calls also block threads (smell 3).
- **My fix:** Load all requested products in one query.
- **How the refactor addresses it:** `OrderRepository.GetProductsByIdsAsync` runs one `WHERE Id IN (...)` query and returns a dictionary that the service looks products up in.

### 14. Uses database-generated IDs before they exist (temporal coupling)
- **Location:** `CustomerId = customer.Id` on the new address (L73) and on the new order (L107). Both run before the first `SaveChanges()` at L199.
- **Problem:** For a new customer, `customer.Id` is still `0` at that point. The original model has no `Order.Customer` or `CustomerAddress.Customer` navigation, so EF has no relationship to update after the insert.
- **Why it matters:** The code silently depends on the order of statements, and nothing checks it.
- **Consequences:** Every first order from a new customer is saved with `CustomerId = 0`, and so is that customer's address, so they are not linked to the customer. The address lookup at L67 also runs with `CustomerId = 0`.
- **My fix:** Link entities through navigation properties so EF sets the foreign keys when it saves.
- **How the refactor addresses it:** `Order.Customer` and `CustomerAddress.Customer` navigations were added (`src/Models/Entities.cs`), and `OrderService` sets `Customer = customer`. The address lookup is skipped for a customer that has not been saved yet (`customer.Id == 0`).
- **Regression evidence:** `NewCustomer_OrderReferencesThePersistedCustomer` fails on the original (`Expected: 1, Actual: 0`) and passes on the refactor.

### 15. Input normalised in some places but not others
- **Location:** L29 `var shippingMethod = request.ShippingMethod ?? "standard";`. Email, currency, source, and coupon code are trimmed and case-normalised on L24–30; the shipping method is not. It is compared with exact strings at L35, 40–41, 152, and 173.
- **Problem:** `"Express"` or `" express"` falls through to standard shipping, and `"Pickup"` is treated as a delivery that requires an address and a payment token.
- **Why it matters:** The same field behaves differently depending on letter case and spacing, with no error.
- **Consequences:** Customers are charged the wrong shipping rate, or valid pickup orders are rejected, and nothing reports why.
- **My fix:** Normalise every enum-like string input the same way, in one place.
- **How the refactor addresses it:** `OrderService` normalises the shipping method with `Trim().ToLowerInvariant()`, the same way as `source`. Using real enums would be the next step. That is not done yet.

### 16. Several statements on one line
- **Location:** L38–40 (two validations per line), L49, L81, L154–155, L245 (three unrelated statements on one line).
- **Problem:** Separate `if` statements are packed onto one line after a `;`.
- **Why it matters:** Someone scanning the code sees one condition and misses the next. Diffs and breakpoints are per line, so changes are harder to review and debug.
- **Consequences:** It makes mistakes like smells 6 and 14 easier to miss in review, and on L245 a warning and a log call are hidden after an unrelated statement.
- **My fix:** One statement per line, with related validations grouped together.
- **How the refactor addresses it:** `OrderService` has one statement per line, and every validation is a separate `AddError(field, message)` call.

### 17. Personal data (email) written to logs
- **Location:** L243–244 `logger.LogInformation("Order {Number} created for {Email} in {Elapsed}ms", ..., email, ...)`.
- **Problem:** Customer email addresses are written to logs at `Information` level on every order.
- **Why it matters:** Logs are usually kept longer and shared more widely than the database, and an email address is personal data.
- **Consequences:** It creates privacy and compliance risk (for example GDPR erasure requests), and personal data spreads into logging systems.
- **My fix:** Log identifiers, not personal data.
- **How the refactor addresses it:** `OrderService` logs only `OrderNumber` and the order `Id`. The repository's error log also uses only the order number.

## Done Beyond the Brief
- Fixed the off-by-one stock bug.
- Null checks instead of `!`, so missing data gives a validation error, not a crash.
- Products loaded in one query instead of one per line.
- Validation errors grouped by field and returned as `ValidationProblem`.
- `AddProblemDetails` + `UseExceptionHandler` for standard error responses.
- `201 Created` with a `Location` header.
- Connection string read from configuration.
- `public partial class Program` so `WebApplicationFactory` can reach it.
- Order number uses a per-day count plus a random suffix.
- Auto-confirmed orders get `confirmed` status at creation (no extra save).
- Clearer coupon warnings (inactive/expired, usage limit reached).
- Code split into `Data/`, `Models/`, `Endpoints/`, `Services/`, `Repositories/`; added `OrderRefactor.slnx`.
- Prerelease packages pinned to patch vulnerable SQLite / crypto dependencies (note: these are prerelease versions).

---

## Follow-up Fixes

- Order creation now uses typed minimal API results, and the response includes customer, item, payment, and shipping details.
- Pricing values come from the `OrderPricing` configuration section.
- Customer, inventory, order, and related rows are saved in one transaction. Validation failures do not mutate tracked customer, coupon, points, or stock state.
- Service tests use a fake repository; SQLite component tests cover persistence, and the integration test exercises startup schema creation and order creation.
- The legacy `metadata` response object is intentionally omitted: request identifiers and elapsed-time measurements are operational diagnostics, not stable order data. Business fields such as source and counts remain available in the order model and logs as applicable.
- ~~Tests are green, but no pre-refactor failing run was captured.~~ Superseded in attempt 2: the regression suite now runs against the original controller (RED: 5 failed, 1 passed) and against the refactor (GREEN: 6 passed). See the README for the CI runs and how to reproduce them locally.

## Known limitations (not fixed by this refactor)
- Order numbers can still collide under concurrency (smell 9).
- `SavedCard.Token` stores the raw payment token, the same as in the original.
- Payment authorisation is still simulated by token prefixes (`declined*`, `error*`).
- Stock is checked and decremented without optimistic concurrency, so two simultaneous orders for the last item can both succeed.
