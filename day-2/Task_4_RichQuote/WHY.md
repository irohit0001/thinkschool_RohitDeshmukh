# Why a rich Quote

## What it bought

The anemic `Quote` left its rules to callers. The rich `Quote` puts them on the model: `Quote.Create` trims the author and text, then enforces the 1–200 and 1–1000 character limits. Its constructor and setters are private, so application code must use that creation path, and cannot edit the author, text or timestamp afterward. Deletion changes only the `IsDeleted` flag, and the EF query filter hides deleted quotes.

`Create` returns a `Result<Quote>`: either the quote, or the list of broken rules as `DomainError`s (code, message, field). It checks both fields and reports every problem at once, so a bad author and a bad text come back together in one 400 response, keyed by field. Bad input never throws. Reading `.Value` on a failed result does throw, so a failure can't be quietly ignored.

`QuoteInputValidator` still gives friendly blank-field errors, but `Create` is the authority for the domain rules. The 42 domain tests run without a database or HTTP.

`Create` takes a third argument, `createdAt`, which the spec's `Create(author, text)` doesn't have. The time comes from the injected `IClock`, so tests control it and the entity never reads the system clock.

## The bug it prevents

In the anemic version, `QuoteInputValidator` only checked for blanks. A 1,200-character text passed, and SQLite ignores EF's `HasMaxLength`, so the invalid quote could be saved. The rich model catches this in `Quote.Create`: it returns an `InvalidText` domain error, and the endpoint responds with a 400 without saving anything. The same factory protects other application callers that create quotes, such as an import job or seed script, from saving overlong authors or text.

The anemic model also allowed code to run `quote.Text = "edited"` and silently rewrite history. With the rich model, that no longer compiles.

## What I pushed back on

Claude's output:
- added a `QuoteResult` type specific to quotes; I first replaced it with a throw, then settled on a generic `Result<T>` that other aggregates can reuse
- deleted the validator; I restored it
- added `FindForUpdateAsync`/`SaveAsync`; I kept `DeleteAsync`
- normalized `DateTimeKind`; I removed it
- reset the 1000-character text limit to 2000; I restored 1000