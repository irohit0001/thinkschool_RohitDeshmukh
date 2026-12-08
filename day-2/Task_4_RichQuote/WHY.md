# Why a rich Quote

## What it bought

The rules now live in one place: `Quote.Create`. It requires a non-blank author of at most 200 characters and non-blank text of at most 1000, and it trims both before checking. The constructor and setters are private, so any `Quote` I hold is valid. Once created, its author, text and timestamp never change. The only state change is `Delete()`, which sets the `IsDeleted` flag, and an EF query filter hides deleted quotes from every query.

`Create` returns a `Result<Quote>`: either the quote, or the list of broken rules as `DomainError`s (code, message, field). It checks both fields and reports every problem at once, so a bad author and a bad text come back together in one 400 response, keyed by field. Bad input never throws. Reading `.Value` on a failed result does throw, so a failure can't be quietly ignored.

`QuoteInputValidator` still gives friendly blank-field errors, but `Create` is the authority, so the two can't drift apart. The 42 domain tests run without a database or HTTP.

`Create` takes a third argument, `createdAt`, which the spec's `Create(author, text)` doesn't have. The time comes from the injected `IClock`, so tests control it and the entity never reads the system clock.

## The bug it prevents

In the anemic version, `QuoteInputValidator` only checked for blanks. A 1,200-character text passed, `new Quote { ... }` saved it, and SQLite ignores `HasMaxLength`, so nothing else checked the length. A second path, such as an import job or a seed script, could skip the validator and write a 3,000-character author. Now `Create` rejects both, whichever caller builds the quote, and the endpoint answers 400 without saving anything. Also, any code could run `quote.Text = "edited"` and silently rewrite history. That no longer compiles.

## What I pushed back on

Claude's output:
- added a `QuoteResult` type specific to quotes; I first replaced it with a throw, then settled on a generic `Result<T>` that other aggregates can reuse
- deleted the validator; I restored it
- added `FindForUpdateAsync`/`SaveAsync`; I kept `DeleteAsync`
- normalized `DateTimeKind`; I removed it
- reset the 1000-character text limit to 2000; I restored 1000

