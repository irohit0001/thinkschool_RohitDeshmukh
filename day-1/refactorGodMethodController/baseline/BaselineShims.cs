namespace RefactorGodMethodController;

// Compile-only shim for the RED baseline harness.
// The original OrderController.cs declares `ILogger<OrderController> logger`, but OrderController is a
// static class, so the original fails to compile with CS0718. prepare-baseline.sh rewrites that single
// type argument to this non-static category type. It only changes the logger category name; no
// request handling, validation, pricing, or persistence code is altered.
public sealed class OrderControllerLogCategory;
