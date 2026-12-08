namespace QuotesApi.Models;

public class Quote
{
    public int Id {get; set;}
    public required string Author {get; set;}
    public required string Text {get; set;}
    // Set by QuoteCreationService from IClock; no DateTime.UtcNow default here.
    public DateTime CreatedAt {get; set;}
}