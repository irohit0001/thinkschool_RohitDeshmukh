namespace QuotesApi.Authorization;

/// <summary>Policy names. Endpoints name a rule; what satisfies it is defined once, in Program.cs.</summary>
public static class Policies
{
    public const string CanEditQuotes = "can-edit-quotes";
    public const string CanDeleteOwnQuote = "can-delete-own-quote";
    public const string CanModifyOwnCollection = "can-modify-own-collection";
}

public static class Scopes
{
    /// <summary>
    /// One claim per scope. Local tokens carry it directly; for Entra tokens it is copied from
    /// "scp" and "roles" after validation.
    /// </summary>
    public const string ClaimType = "scope";

    public const string QuotesWrite = "quotes.write";
}
