using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Unit.Infrastructure;

/// <summary>
/// How configuration is layered and bound, checked on the same WebApplication.CreateBuilder the app uses,
/// over a temporary folder with its own appsettings files.
/// </summary>
public sealed class ConfigurationTests : IDisposable
{
    private readonly string _contentRoot = Directory.CreateTempSubdirectory("quotes-config-").FullName;

    // Environment variables are process-wide and other tests run in parallel, so every key here lives under
    // a section name no other test (or the app) reads.
    private readonly string _section = "Probe" + Guid.NewGuid().ToString("N");
    private readonly List<string> _envVars = new();

    [Fact]
    public void Precedence_EnvironmentVariable_Beats_EnvironmentJson_Beats_Appsettings()
    {
        // Arrange
        WriteJson("appsettings.json", new() { ["Everywhere"] = "appsettings", ["JsonFiles"] = "appsettings", ["BaseOnly"] = "appsettings" });
        WriteJson("appsettings.Staging.json", new() { ["Everywhere"] = "staging-json", ["JsonFiles"] = "staging-json" });
        SetEnv("Everywhere", "env-var");

        // Act
        var configuration = Build("Staging").Configuration;

        // Assert
        configuration[$"{_section}:Everywhere"].Should().Be("env-var");
        configuration[$"{_section}:JsonFiles"].Should().Be("staging-json");
        configuration[$"{_section}:BaseOnly"].Should().Be("appsettings");
    }

    [Fact]
    public void EnvironmentJson_ForAnotherEnvironment_IsIgnored()
    {
        // Arrange
        WriteJson("appsettings.json", new() { ["Value"] = "appsettings" });
        WriteJson("appsettings.Production.json", new() { ["Value"] = "production-json" });

        // Act
        var configuration = Build("Staging").Configuration;

        // Assert
        configuration[$"{_section}:Value"].Should().Be("appsettings");
    }

    [Fact]
    public void JwtOptions_BindsTimeSpansFromJson_AndADoubleUnderscoreEnvironmentVariableOverridesOne()
    {
        // Arrange: "__" in an environment variable name is the ":" of a configuration key (":" is not allowed
        // in variable names on every OS), so <section>__AccessTokenLifetime sets <section>:AccessTokenLifetime.
        WriteJson("appsettings.json", new()
        {
            ["Issuer"] = "QuotesApi",
            ["Audience"] = "QuotesApi.Clients",
            ["AccessTokenLifetime"] = "00:15:00",
            ["RefreshTokenLifetime"] = "7.00:00:00",
        });
        SetEnv("AccessTokenLifetime", "00:05:00");
        var builder = Build("Production");

        // Act
        var options = builder.Configuration.GetSection(_section).Get<JwtOptions>()!;

        // Assert
        options.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(5));
        options.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));
        options.Issuer.Should().Be("QuotesApi");
    }

    [Theory]
    [InlineData("00:00:30", "7.00:00:00")]  // access token under a minute
    [InlineData("2.00:00:00", "7.00:00:00")] // access token over a day
    [InlineData("00:15:00", "00:30:00")]     // refresh token under an hour
    public void JwtOptions_LifetimeOutOfRange_FailsValidation(string access, string refresh)
    {
        // Arrange: the same registration chain as AuthenticationExtensions, minus the key check.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "i", ["Jwt:Audience"] = "a", ["Jwt:SigningKey"] = "k",
            ["Jwt:AccessTokenLifetime"] = access, ["Jwt:RefreshTokenLifetime"] = refresh,
        }).Build();
        var services = new ServiceCollection();
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName)).ValidateDataAnnotations();
        using var provider = services.BuildServiceProvider();

        // Act
        var act = () => provider.GetRequiredService<IOptions<JwtOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Lifetime*");
    }

    [Theory]
    [InlineData(null, 10)]  // caller says nothing: the default
    [InlineData(25, 25)]
    [InlineData(500, 100)]  // capped at the maximum
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    public void PagingOptions_Resolve_UsesDefaultAndStaysWithinLimits(int? requested, int expected)
    {
        new PagingOptions { DefaultPageSize = 10, MaxPageSize = 100 }.Resolve(requested).Should().Be(expected);
    }

    private WebApplicationBuilder Build(string environment) =>
        WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _contentRoot,
            EnvironmentName = environment,
            ApplicationName = "QuotesApi.ConfigurationTests", // no user-secrets id, so none are read
        });

    private void WriteJson(string fileName, Dictionary<string, string> values)
    {
        var body = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { [_section] = values });
        File.WriteAllText(Path.Combine(_contentRoot, fileName), body);
    }

    private void SetEnv(string key, string value)
    {
        var name = $"{_section}__{key}";
        _envVars.Add(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    public void Dispose()
    {
        foreach (var name in _envVars) Environment.SetEnvironmentVariable(name, null);
        Directory.Delete(_contentRoot, recursive: true);
    }
}
