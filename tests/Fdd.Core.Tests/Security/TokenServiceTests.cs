using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Core.Tests.Security;

public sealed class TokenServiceTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _ann;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _ann = await _host.AddPerson("Ann", BuiltInRoles.Developer);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task<T> Tokens<T>(Func<TokenService, Task<T>> use)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<TokenService>());
    }

    [Fact]
    public async Task A_token_signs_its_person_in_to_its_project_and_only_its_hash_is_stored()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "ann@example.test", "laptop", null, Ct));

        Assert.True(issued.IsSuccess);
        Assert.StartsWith(TokenService.TokenPrefix, issued.Value.Token);
        var signedIn = await Tokens(t => t.ValidateAsync(issued.Value.Token, Ct));
        Assert.Equal(new SignedIn(_ann, _host.ProjectId), signedIn);

        var stored = await _host.Db(db => db.PersonTokens.SingleAsync(Ct));
        Assert.NotEqual(issued.Value.Token, stored.Hash);
        Assert.DoesNotContain(issued.Value.Token, stored.Hash);
        Assert.Equal(issued.Value.Token[..10], stored.Prefix);
        Assert.Equal(_host.Clock.Now.UtcDateTime, stored.LastUsedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("fdd_wrong")]
    public async Task Anything_else_signs_nobody_in(string? token) =>
        Assert.Null(await Tokens(t => t.ValidateAsync(token, Ct)));

    [Fact]
    public async Task A_revoked_token_signs_nobody_in()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "ann@example.test", "laptop", null, Ct));

        var revoked = await Tokens(t => t.RevokeAsync(_host.ProjectId, issued.Value.Id, Ct));

        Assert.True(revoked.IsSuccess);
        Assert.Null(await Tokens(t => t.ValidateAsync(issued.Value.Token, Ct)));
        Assert.NotNull((await Tokens(t => t.ListAsync(_host.ProjectId, Ct))).Single().RevokedAt);
    }

    [Fact]
    public async Task An_expired_token_signs_nobody_in()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "ann@example.test", "laptop", 30, Ct));
        Assert.NotNull(await Tokens(t => t.ValidateAsync(issued.Value.Token, Ct)));

        _host.Clock.Now = _host.Clock.Now.AddDays(31);

        Assert.Null(await Tokens(t => t.ValidateAsync(issued.Value.Token, Ct)));
    }

    [Fact]
    public async Task A_token_stops_working_when_its_person_leaves_the_project()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "ann@example.test", "laptop", null, Ct));

        await _host.Db(async db =>
        {
            db.PersonRoles.RemoveRange(db.PersonRoles.Where(pr => pr.PersonId == _ann));
            await db.SaveChangesAsync(Ct);
        });

        Assert.Null(await Tokens(t => t.ValidateAsync(issued.Value.Token, Ct)));
    }

    [Fact]
    public async Task Only_people_in_the_project_get_a_token()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "nobody@example.test", "laptop", null, Ct));

        Assert.False(issued.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, issued.Error.Kind);
    }

    [Fact]
    public async Task Tokens_are_listed_without_the_token()
    {
        var issued = await Tokens(t => t.CreateAsync(_host.ProjectId, "ann@example.test", "laptop", null, Ct));

        var listed = Assert.Single(await Tokens(t => t.ListAsync(_host.ProjectId, Ct)));

        Assert.Equal("Ann", listed.Person);
        Assert.Equal("laptop", listed.Name);
        Assert.NotEqual(issued.Value.Token, listed.Prefix);
    }
}
