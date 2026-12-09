# AI Reflection

**Round 1, Claude Code.** It moved the payment rules out of `CreateOrderAsync` into `IPaymentAuthorizationStrategy` and registered the default in DI (`5717603`). The diff keeps the async flow, case-sensitive `"invoice"` matching, pay-at-pickup only for a `null` token, and the error guard before payment. [YOUR WORDS: what you checked in this diff at the time, or that you did not check it.]

**Round 2, Copilot.** It wrote three tests from `// Test:` comments (`fe940f9`). Writing from a one-line comment was quick, but one test repeated the existing processor-error test with the same token and assertions, so it added no coverage. The null-token test gets its error from `OrderService` validation, not from the strategy its comment names.

**What went wrong.** `e705632`, described as a `.gitignore` change, also deleted `if (errors.Count > 0) return Fail(errors);` before the payment call. Rejected orders then reached payment authorization, and the existing tests still passed. An earlier version of this reflection blamed the round 1 refactor; the history shows the guard survived that commit.

**Correction.** With Claude Code, I restored the guard and added a spy-strategy test, which failed without the guard and passes with it (`ea7750d`). The duplicated test now covers a declined token, and new tests call the strategy directly (`ab0b2f1`). All 19 tests pass.

**Lesson.**  A commit message doesn’t prove what changed; I need to read the actual diff, especially when a commit’s purpose is unrelated to application logic. The missing validation guard survived the strategy refactor but disappeared in a later .gitignore commit, and the tests didn’t catch it. I should verify important behavior directly with a focused test, not assume a passing suite proves the change is safe.

**At 2 AM.** I’d start with production logs and the smallest reproducible failing case—not ask an AI to guess at the incident. Once I have evidence, I’d reach for Copilot to help draft a focused regression test, then review and run it myself. For a structural refactor, I’d use Claude Code only after the issue is understood, and inspect every suggested diff before accepting it.

