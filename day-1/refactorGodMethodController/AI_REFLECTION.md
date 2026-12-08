# AI Reflection

Claude got the scope and structure right. It extracted only payment authorization, kept `CreateOrderAsync` async, preserved repository and cancellation-token flow, and registered the new payment strategy in DI. The default implementation also retained the important existing edge behavior: `"invoice"` remains case-sensitive, and only a `null` pickup token enables pay-at-pickup.

I would catch one bug in the commit more carefully. Claude removed the early `if (errors.Count > 0) return Fail(errors);` during the block replacement. The payment strategy now executes even when unrelated validation has already failed. That changes control flow: a bad quantity or address can invoke policy code or a custom strategy unnecessarily, instead of terminating as before. It can also turn a custom strategy into an externally observable dependency on invalid requests. The guard belongs before strategy execution, with payment fields added only after that guard.

Copilot saved time by turning the tests into concrete contract and edge-case tests. It also identified that `IsAuthorized`, `Status`, `ErrorMessage`, and `Reference` can contradict each other in a custom strategy. That is a useful invariant: authorization false should not silently produce a confirmed or authorized order.

Copilot suggested one subtly wrong test: a blank pickup token is not pay-at-pickup, therefore it currently falls back to authorized/confirmed. That is merely today’s behavior, not necessarily safe intended policy. Encoding it as a regression test would freeze an ambiguity rather than verify a decision.

At 2 AM in production, I would reach for reproducible tests and the actual runtime diff first, then logs and traces. Claude is better for explaining the refactor; Copilot is better at probing invariant gaps and suggesting focused checks.
