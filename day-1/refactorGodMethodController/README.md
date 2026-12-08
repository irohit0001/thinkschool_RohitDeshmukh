# Day 1: Refactor a God-Method Controller

[![Day 1 - GREEN (refactored OrderController)](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/workflows/day1-refactor-green.yml/badge.svg)](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/workflows/day1-refactor-green.yml)

A deliberately bad, AI-generated ASP.NET Core 10 `POST /api/orders` controller, refactored into an endpoint,
a service, and a repository wired with dependency injection, with async EF Core calls, cancellation tokens,
typed results, and tests.

| What | Where |
|---|---|
| Initial AI prompt | [`PROMPT.md`](PROMPT.md) |
| Original controller (unmodified, as generated) | [`OrderController.cs` @ `64c0278`](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/blob/64c02780f2b11b42f3c10cc847c3b99db7e5ff27/day-1/refactorGodMethodController/OrderController.cs) (commented-out copy: [`src/OrderController.txt`](src/OrderController.txt)) |
| Refactor notes (17 items: 14 smells, 2 bugs, 1 process gap) | [`REFACTOR_NOTES.md`](REFACTOR_NOTES.md) |
| Refactored code | [`src/Endpoints`](src/Endpoints/OrderEndpoints.cs), [`src/Services`](src/Services/OrderService.cs), [`src/Repositories`](src/Repositories/OrderRepository.cs) |
| Unit, component, and integration tests | [`tests/RefactorGodMethodController.Tests`](tests/RefactorGodMethodController.Tests/OrderRefactorTests.cs) |
| Before/after regression tests | [`tests/RefactorGodMethodController.RegressionTests`](tests/RefactorGodMethodController.RegressionTests/OrderEndpointRegressionTests.cs) |
| RED baseline harness | [`baseline/`](baseline/) |

## Testing and verification

### CI runs

| Run | Implementation | Workflow | Result |
|---|---|---|---|
| **RED** (before) | Original controller from commit `64c0278` | [`day1-baseline-red.yml`](../../.github/workflows/day1-baseline-red.yml) | ❌ [run #48003179653](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/runs/48003179653): 1 passed, 5 failed (expected), commit `731deba`, branch `day1-red-baseline` |
| **GREEN** (after) | Refactored solution | [`day1-refactor-green.yml`](../../.github/workflows/day1-refactor-green.yml) | ✅ [run #48003656333](https://github.com/thinkbridge-rnd/thinkschool_RohitDeshmukh/actions/runs/48003656333): 14 passed (8 + 6), commit `35fefed`, branch `day1-red-green-evidence` |

The two runs tested the same application and test code. Commits `731deba` and `35fefed` differ only in this
README. The badge above shows the GREEN workflow's status on the default branch, so it reads "no status" until
this work is merged into `main`.

Both workflows write TRX files, upload them as artifacts (`day1-red-original-trx` and
`day1-green-refactored-trx`) even when tests fail, and print a pass/fail table in the run summary.

The RED workflow is **expected to fail**. It runs only when started manually (`workflow_dispatch`) or on a push to the
`day1-red-baseline` branch, so it never marks the refactored code's CI as broken. The GREEN workflow runs on
every push and pull request that touches this folder, and fails if any test fails.

### Results summary

The same six regression tests, with identical assertions, were run against both implementations. They only use
HTTP and the database, so they do not depend on how either implementation is structured.

| Regression test | Original (RED) | Refactored (GREEN) | Smell / bug |
|---|---|---|---|
| `ExactStock_IsAccepted_AndStockReachesZero` (control) | ✅ Passed | ✅ Passed | 6 |
| `QuantityOneAboveStock_IsRejected_AndStockIsUnchanged` | ❌ order was saved (`Expected: 0, Actual: 1` orders) | ✅ Passed | 6: off-by-one |
| `MissingCustomer_ReturnsBadRequest_NotServerError` | ❌ `Expected: BadRequest, Actual: InternalServerError` | ✅ Passed | 7: null deref |
| `PickupWithoutAddressOrToken_CreatesPayAtPickupOrder` | ❌ HTTP 500, `NullReferenceException` evaluating `request.Address!.PostalCode` | ✅ Passed | 7: null deref |
| `NewCustomer_OrderReferencesThePersistedCustomer` | ❌ order saved with `CustomerId = 0` (`Expected: 1, Actual: 0`) | ✅ Passed | 14: ID used before it exists |
| `InvalidEmail_ReturnsValidationProblem_AndPersistsNothing` | ❌ `Expected: BadRequest, Actual: OK` | ✅ Passed | 5: untyped `object` / 200 on error |
| **Total** | **1 passed, 5 failed** | **6 passed** | |

The refactored solution's own test project ([`OrderRefactorTests.cs`](tests/RefactorGodMethodController.Tests/OrderRefactorTests.cs))
has **8 tests, all passing**: 5 unit tests of `OrderService` with a fake repository, 2 component tests against
SQLite, and 1 `WebApplicationFactory` integration test. These tests use `OrderService` and
`IOrderRepository`, which do not exist in the original, so they cannot run against it and are not part of the
RED/GREEN comparison.

**Overall: GREEN 14/14 passed (8 + 6). RED 1/6 passed, 5 failed.**

### How the RED baseline is built

The original controller does not compile as generated: it uses `ILogger<OrderController>` where `OrderController`
is a `static class` (`error CS0718`). [`baseline/prepare-baseline.sh`](baseline/prepare-baseline.sh) reads the
original `OrderController.cs` and `Program.cs` from commit `64c0278` into `baseline/generated/` (git-ignored). It
then replaces that one logger type argument with a non-static category type
([`BaselineShims.cs`](baseline/BaselineShims.cs)) and fails if more than one line changed. All the request
handling, validation, pricing, and persistence code runs exactly as generated. The preserved original is never
edited.

The regression test project references the refactored `src` project by default. Passing
`-p:SubjectProject=<path>` points it at the baseline host instead. Both implementations use the same namespace,
`OrdersDbContext`, and entity names, so the same test source compiles against either.

### Reproduce locally

Requires the .NET 10 SDK. Run from `day-1/refactorGodMethodController`.

GREEN, the refactored solution (all 14 tests):

```bash
dotnet test OrderRefactor.slnx --logger trx --results-directory TestResults/green
```

RED, the original controller (regression tests only; 5 failures expected):

```bash
./baseline/prepare-baseline.sh
dotnet test tests/RefactorGodMethodController.RegressionTests/RefactorGodMethodController.RegressionTests.csproj \
  -p:SubjectProject="$PWD/baseline/OriginalOrderController.Baseline.csproj" \
  --logger trx --results-directory TestResults/red
```

Both commands rebuild the regression test project for the implementation they target. Do not run either one with
`--no-build` right after the other.

To re-run the CI workflows: start **Day 1 - RED baseline** manually from the Actions tab or with
`gh workflow run day1-baseline-red.yml` (this needs the workflow on the default branch), or push to the
`day1-red-baseline` branch. **Day 1 - GREEN** runs automatically on any push or pull request that touches this
folder.
