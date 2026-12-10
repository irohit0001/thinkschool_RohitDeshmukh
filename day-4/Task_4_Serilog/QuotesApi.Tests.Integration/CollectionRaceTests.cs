using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// Two requests load the same collection, both pass the "quote not already in it" check, and both
/// save. The database has to be the one that says no, and the caller has to get a domain error
/// (409), not a raw database exception (500).
/// </summary>
public class CollectionRaceTests
{
    [Fact]
    public async Task TwoRequestsAddingTheSameQuote_SecondSaveFailsWithADomainError()
    {
        using var factory = new QuotesApiFactory();
        var ct = CancellationToken.None;
        var collection = Collection.Create("Favourites", "owner-1");

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICollectionRepository>().AddAsync(collection, ct);
        }

        // Two separate scopes = two DbContexts = two requests that both loaded the same state.
        using var scopeA = factory.Services.CreateScope();
        using var scopeB = factory.Services.CreateScope();
        var repoA = scopeA.ServiceProvider.GetRequiredService<ICollectionRepository>();
        var repoB = scopeB.ServiceProvider.GetRequiredService<ICollectionRepository>();
        var a = (await repoA.GetByIdAsync(collection.Id, ct))!;
        var b = (await repoB.GetByIdAsync(collection.Id, ct))!;

        a.AddItem(7, DateTime.UtcNow);
        b.AddItem(7, DateTime.UtcNow);
        await repoA.UpdateAsync(a, ct);

        var act = () => repoB.UpdateAsync(b, ct);

        var error = await Assert.ThrowsAsync<DomainException>(act);
        error.Code.Should().Be(DomainErrorCode.DuplicateQuote);

        // The winner's write survived and the loser left nothing behind.
        using var verify = factory.Services.CreateScope();
        var saved = await verify.ServiceProvider.GetRequiredService<ICollectionRepository>().GetByIdAsync(collection.Id, ct);
        saved!.Items.Should().ContainSingle().Which.QuoteId.Should().Be(7);
    }
}
