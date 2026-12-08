namespace QuotesApi.Models;

public class User
{
    public const int EmailMaxLength = 320;

    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
}
