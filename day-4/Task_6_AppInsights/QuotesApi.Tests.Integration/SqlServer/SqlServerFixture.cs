using Testcontainers.MsSql;

namespace QuotesApi.Tests.Integration.SqlServer;

/// <summary>
/// Starts ONE real SQL Server 2022 container before the first SQL Server test and removes it after the last.
/// Tests never share data: every factory creates its own database inside this container.
/// Needs Docker. The first run pulls the image (a few minutes); later runs use Docker's cache.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    /// <summary>Connection string for the server itself (the master database).</summary>
    public string ConnectionString => _container.GetConnectionString();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server container";
}
