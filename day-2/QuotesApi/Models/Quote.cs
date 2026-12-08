namespace QuotesApi.Models;

public class Quote
{
    public int Id {get; set;}
    public required string Author {get; set;}
    public required string Text {get; set;}
    public DateTime CreatedAt {get; set;} = DateTime.UtcNow;
}