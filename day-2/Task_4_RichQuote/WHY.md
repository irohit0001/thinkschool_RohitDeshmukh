# Why a rich Quote

## What it bought

The rich `Quote` owns its rules. `Quote.Create(author, text)` trims both fields and enforces 1–200 (author) and 1–1000 (text) characters. Setters are private, so nothing can edit a quote afterward. `Delete()` only sets `IsDeleted`.

`Create` returns `Result<Quote>`: the quote, or field-specific `DomainError`s, never an exception. The overload `Create(author, text, createdAt)` takes a controlled timestamp for deterministic tests.

## The bug it prevents

The old validator only checked blanks. A 1,200-character text passed, and SQLite ignores `HasMaxLength`, so it was saved. Now `Create` returns `InvalidText` and the endpoint answers 400 without saving.

## What I pushed back on

- Claude added a quote-specific result type; I chose generic `Result<T>`.
- It deleted the validator; I restored it.
- It raised the text limit from 1000 to 2000; I restored 1000.

## What would break this?

The endpoint returns early on a blank field. A blank author with a 1,200-character text reports only the author error, breaking any promise to report all errors together.

## What did I learn?

Validation in the factory protects every caller, including an import job, not just the POST endpoint.
