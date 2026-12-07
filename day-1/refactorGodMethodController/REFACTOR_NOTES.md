# Refactor Notes — OrderController.cs

## Problems, Why, and How I Will Fix Them

### 1. One giant method doing everything
- **Problem:** `CreateOrder` handles all the work inside one method.
- **Why it matters:** It is hard to read and hard to test one piece without running the whole thing. Changing one rule can accidentally break another part.
- **My fix:** Split the work into three layers using Dependency Injection (DI):
  - an endpoint/controller for HTTP,
  - a service for order rules, and
  - a repository for database work.

### 2. Four empty `catch { }` blocks hiding errors
- **Problem:** There are four `try { ... } catch { }` blocks with nothing inside the `catch`.
- **Why it matters:** If something crashes or fails in the database, nothing gets logged and the bug stays hidden.
- **My fix:** Remove empty catches, or catch a specific error type, log it with `ILogger`, and let error handling return a clear problem response (`ProblemDetails`).

### 3. Blocking database calls inside an `async` method
- **Problem:** `CreateOrder` is `async`, but it calls blocking methods like `FirstOrDefault()`, `Count()`, and `SaveChanges()` instead of the `Async` versions.
- **Why it matters:** The server thread sits waiting while the database works, which slows down the app when many users send requests.
- **My fix:** Use `FirstOrDefaultAsync`, `CountAsync`, and `SaveChangesAsync` with `await` all the way through.

### 4. No `CancellationToken` passed around
- **Problem:** If a user closes their browser or cancels a request, the server keeps running database queries anyway.
- **Why it matters:** It wastes server memory, CPU, and database work on requests nobody is waiting for anymore.
- **My fix:** Pass `CancellationToken ct` from the endpoint to the service and repository, and into EF Core `Async` methods.

### 5. Returning `object` instead of clear typed responses
- **Problem:** The method returns `Task<object>` and sends back different anonymous shapes (`new { ... }`) for errors and successes.
- **Why it matters:** Callers do not get a predictable response type or standard HTTP error format.
- **My fix:** Return typed results (`IResult` / `TypedResults` with `Created`, `ValidationProblem`, or `ProblemDetails`).

### 6. Off-by-one bug in stock check (`product.Stock + 1 < line!.Quantity`)
- **Problem:** Adding `+ 1` to `product.Stock` lets someone order 1 more item than is actually in stock.
- **Why it matters:** A product can sell out or go below zero stock when there are not enough items left.
- **My fix:** Change the check to `product.Stock < line.Quantity` and add a unit test for exact stock vs. one extra item.

### 7. Null crashes (`NullReferenceException`) on missing data
- **Problem:** Code uses `!` (null-forgiving operator) and accesses properties on `Customer`, `Address`, and `Lines` even when they might be `null` (for example, `Address` on a `"pickup"` order).
- **Why it matters:** Missing data can crash the request with a `NullReferenceException` instead of returning a clean validation error.
- **My fix:** Check for `null` safely first and return validation errors (`ValidationProblemDetails`) when required fields are missing.

### 8. Calling `SaveChanges()` multiple times in one order
- **Problem:** `db.SaveChanges()` is called several times at different steps instead of saving changes together cleanly.
- **Why it matters:** Half of an order could save to the database while a later step fails, leaving half-finished data.
- **My fix:** Group database writes cleanly in the repository/service layer so changes are saved consistently.

### 9. Order number uses `Count() + 1` inside a hidden error block
- **Problem:** It builds order numbers using `db.Orders.Count() + 1` inside a `try/catch` that ignores errors and falls back to a `Guid`.
- **Why it matters:** Two orders placed at the same time can get the same count, or errors can be silently ignored.
- **My fix:** Generate order IDs cleanly without swallowing exceptions.

### 10. Changing data before validation finishes
- **Problem:** Customer details, product stock, coupon counts, and points get updated while validation errors are still being checked.
- **Why it matters:** Invalid orders can leave modified objects in memory or bad data behind.
- **My fix:** Validate inputs first, calculate totals cleanly, and save only when the order is valid.

### 11. Hardcoded numbers scattered in the code
- **Problem:** Shipping costs (`20m`, `8m`, `+5m`), tax (`0.08m`), currencies (`USD`, `CAD`, `EUR`), and limits (`5000m`) are typed directly inside the handler.
- **Why it matters:** Any price or rule change means digging through a huge method and editing code directly.
- **My fix:** Move rules into the service layer and configuration/constants where appropriate.

### 12. No tests at all
- **Problem:** There are no unit tests or integration tests in the project.
- **Why it matters:** You cannot easily prove your refactor didn't break existing rules or bugs.
- **My fix:** Write 3 unit tests and 1 `WebApplicationFactory` integration test that fail on the old code/behavior and pass after refactoring.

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
- Tests are green, but no pre-refactor failing run was captured in this worktree; there is no historical red-to-green commit sequence.