using System.Net;
using System.Net.Http.Json;
using EliteMud.Application.Accounts;
using EliteMud.Data.Entities;

namespace EliteMud.Tests.Api;

/// <summary>
/// <c>GET /accounts/{id}/characters</c> through the whole API: routing, services and the database.
/// </summary>
public sealed class AccountEndpointsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task GetCharacters_UnknownAccount_Returns404()
    {
        var response = await api.CreateClient().GetAsync("/accounts/999/characters");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCharacters_KnownAccount_ReturnsItsCharacters()
    {
        var accountId = SeedAccountWithCharacter("Xergina");

        var characters = await api.CreateClient()
            .GetFromJsonAsync<CharacterSummary[]>($"/accounts/{accountId}/characters");

        var character = Assert.Single(characters!);
        Assert.Equal("Xergina", character.Name);
        Assert.Equal("human", character.Race);
        Assert.Equal("paladin", character.Class);
        Assert.Equal(1, character.Level);
    }

    private int SeedAccountWithCharacter(string characterName)
    {
        using var db = api.CreateDbContext();
        var account = new Account { Username = $"account-{characterName}", PasswordHash = "x" };
        account.Characters.Add(new Character { Name = characterName, Race = "human", CharacterClass = "paladin" });
        db.Accounts.Add(account);
        db.SaveChanges();
        return account.AccountId;
    }
}
