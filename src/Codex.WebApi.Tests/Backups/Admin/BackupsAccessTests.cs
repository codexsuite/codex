using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Codex.Application.Features.Print.Render;
using Codex.Application.Identity;
using Codex.Contracts;
using Codex.Contracts.Errors;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Dapper;

namespace Codex.WebApi.Tests.Backups.Admin;

// The backup routes are for signed-in admins only.
[TestFixture]
public class BackupsAccessTests : ApiFixture
{
    private static readonly string[] Routes =
    [
        "GET /api/admin/backups",
        "PUT /api/admin/backups",
        "POST /api/admin/backups/test",
        "POST /api/admin/backups/schedule",
        "POST /api/admin/backups/run",
    ];

    // Web, so the admin's own "run" starts nothing.
    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    [TestCaseSource(nameof(Routes))]
    public async Task Routes_WhenNotAnAdmin_ShouldBeRefused(string route)
    {
        var other = Guid.NewGuid();
        await TestUsers.CreateAsync(ConnectionString, $"{other:N}@example.test", "Not An Admin", id: other);
        var token = await TestTokens.CreateAsync(ConnectionString, SeedIds.Users.Jd, $"token {other:N}", [ApiTokenScopes.Read]);
        using var signedOut = Host.CreateClient().ActingAs(null);
        using var user = Host.CreateClient().ActingAs(other);
        using var agent = Host.CreateClient().ActingAs(null);
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Secret);

        await ShouldBeRefusedAsync(signedOut, route, HttpStatusCode.Unauthorized);
        await ShouldBeRefusedAsync(user, route, HttpStatusCode.Forbidden);
        await ShouldBeRefusedAsync(agent, route, HttpStatusCode.Unauthorized);

        // The admin gets past the door.
        using var admitted = await SendAsync(Client, route);
        admitted.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
        admitted.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
        admitted.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string route)
    {
        var parts = route.Split(' ');
        var request = new HttpRequestMessage(new HttpMethod(parts[0]), parts[1])
        {
            Content = parts[0] == "GET" ? null : JsonContent.Create(new { }),
        };
        return client.SendAsync(request);
    }

    private static async Task ShouldBeRefusedAsync(HttpClient client, string route, HttpStatusCode status)
    {
        using var response = await SendAsync(client, route);

        (await response.ReadApiErrorAsync(status)).Code.ShouldBe(
            status == HttpStatusCode.Forbidden ? ApiErrorCodes.Forbidden : ApiErrorCodes.Unauthorized);
    }
}
