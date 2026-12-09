using QuotesApi.Endpoints;

namespace QuotesApi.Application;

/// <summary>
/// Validates the POST /api/quotes payload. Stateless and cheap to create, so it is
/// registered as transient: every resolve gets a fresh instance and nothing is shared.
/// </summary>
public sealed class QuoteInputValidator
{
    public Dictionary<string, string[]> Validate(QuoteInputRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Author))
        {
            errors[nameof(request.Author)] = ["Author is required and cannot be blank."];
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            errors[nameof(request.Text)] = ["Text is required and cannot be blank."];
        }

        return errors;
    }
}
