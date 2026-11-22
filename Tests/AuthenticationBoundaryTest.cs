using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BadukServer;
using BadukServer.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace Tests;

[TestClass]
public class AuthenticationBoundaryTest
{
    private const string UserId = "507f1f77bcf86cd799439011";
    private const string OtherUserId = "507f1f77bcf86cd799439012";
    private const string SigningKey = "security-tests-only-signing-key-at-least-32-bytes-long";
    private const string HubPath = "/mainHub/negotiate?negotiateVersion=1";
    private readonly Mock<IUsersService> _users = new(MockBehavior.Strict);
    private User _user = null!;
    private IHost _host = null!;
    private HttpClient _client = null!;

    [TestInitialize]
    public async Task StartServer()
    {
        _user = new User("player@example.invalid", false, "player", "Test Player",
            "A valid biography.", null, "IN", DateTime.UnixEpoch, DateTime.UnixEpoch,
            "stored-password-hash", "stored-refresh-token") { Id = UserId };
        _users.Setup(x => x.UpdateUserProfile(UserId, It.IsAny<UpdateProfileDto>()))
            .ReturnsAsync(_user);
        _users.Setup(x => x.GetByIds(It.Is<List<string>>(ids => ids.Count == 1 && ids[0] == UserId)))
            .ReturnsAsync(new List<User> { _user });

        _host = await new HostBuilder()
            .ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Key"] = SigningKey,
                ["JwtSettings:Issuer"] = "security-tests"
            }))
            .ConfigureWebHost(web => web.UseTestServer().UseStartup<Startup>()
                .ConfigureTestServices(services =>
                {
                    services.RemoveAll<IUsersService>();
                    services.RemoveAll<IUserRatingService>();
                    services.RemoveAll<IUserStatService>();
                    services.RemoveAll<IPlayerInfoService>();
                    services.AddSingleton(_users.Object);
                    services.AddSingleton(Mock.Of<IUserRatingService>());
                    services.AddSingleton(Mock.Of<IUserStatService>());
                    services.AddSingleton(Mock.Of<IPlayerInfoService>());
                    services.AddSingleton(Mock.Of<IGrainFactory>());
                    services.AddControllers().AddApplicationPart(typeof(UserController).Assembly);
                }))
            .StartAsync();
        _client = _host.GetTestClient();
    }

    [TestCleanup]
    public async Task StopServer()
    {
        _client?.Dispose();
        if (_host != null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
    }

    [TestMethod]
    public async Task AnonymousProfileUpdateIsRejected()
    {
        using var response = await UpdateProfile("?userId=" + UserId);
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertNoProfileWrite();
    }

    [TestMethod]
    public async Task GuestCannotUpdateRegisteredProfile()
    {
        SetBearer(CreateToken("guest_user"));
        using var response = await UpdateProfile("?userId=" + UserId);
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNoProfileWrite();
    }

    [TestMethod]
    public async Task ProfileUpdateUsesAuthenticatedIdAndReturnsOnlyProfileFields()
    {
        SetBearer(CreateToken());
        using var response = await UpdateProfile("?userId=" + OtherUserId);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var profile = body.RootElement.GetProperty("user");
        Assert.AreEqual(UserId, profile.GetProperty("id").GetString());
        CollectionAssert.AreEquivalent(new[]
        {
            "id", "email", "googleSignIn", "userName", "fullName", "bio", "avatar",
            "nationality", "creationDate", "lastSeen"
        }, profile.EnumerateObject().Select(p => p.Name).ToArray());
        _users.Verify(x => x.UpdateUserProfile(UserId, It.IsAny<UpdateProfileDto>()), Times.Once);
        _users.Verify(x => x.UpdateUserProfile(OtherUserId, It.IsAny<UpdateProfileDto>()), Times.Never);
    }

    [TestMethod]
    public async Task AuthenticationResponseSeparatesProfileFromIssuedCredentials()
    {
        SetBearer(CreateToken());
        using var response = await _client.GetAsync("/Authentication/GetUser");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var profile = body.RootElement.GetProperty("user");
        Assert.IsFalse(profile.TryGetProperty("passwordHash", out _));
        Assert.IsFalse(profile.TryGetProperty("refreshToken", out _));
        Assert.AreEqual("stored-refresh-token", body.RootElement.GetProperty("creds")
            .GetProperty("refreshToken").GetString());
    }

    [DataTestMethod]
    [DataRow("token")]
    [DataRow("access_token")]
    public async Task ProfileEndpointDoesNotAuthenticateQueryTokens(string parameter)
    {
        using var response = await UpdateProfile("?userId=" + UserId + "&" + parameter + "=" + Uri.EscapeDataString(CreateToken()));
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertNoProfileWrite();
    }

    [DataTestMethod]
    [DataRow("header", "normal_user")]
    [DataRow("header", "guest_user")]
    [DataRow("token", "normal_user")]
    [DataRow("token", "guest_user")]
    [DataRow("access_token", "normal_user")]
    [DataRow("access_token", "guest_user")]
    public async Task HubAcceptsValidatedPlayerTokens(string location, string userType)
    {
        var authentication = _host.Services.GetRequiredService<AuthenticationService>();
        var token = userType == "normal_user"
            ? await authentication.GenerateJSONWebTokenForNormalUser(_user)
            : await authentication.GenerateJSONWebTokenGuestUser(new GuestUser(UserId));
        using var response = await Negotiate(location, token);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.IsTrue(body.RootElement.TryGetProperty("connectionToken", out _));
    }

    [TestMethod]
    public async Task HubRejectsAnonymousConnections()
    {
        using var response = await _client.PostAsync(HubPath, null);
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [DataTestMethod]
    [DataRow("header", "unsigned")]
    [DataRow("header", "wrong-key")]
    [DataRow("header", "expired")]
    [DataRow("header", "malformed")]
    [DataRow("token", "unsigned")]
    [DataRow("token", "wrong-key")]
    [DataRow("token", "expired")]
    [DataRow("token", "malformed")]
    [DataRow("access_token", "unsigned")]
    [DataRow("access_token", "wrong-key")]
    [DataRow("access_token", "expired")]
    [DataRow("access_token", "malformed")]
    public async Task HubRejectsInvalidTokens(string location, string kind)
    {
        var token = kind switch
        {
            "unsigned" => CreateToken(signed: false),
            "wrong-key" => CreateToken(key: "a-different-test-key-at-least-32-bytes-long"),
            "expired" => CreateToken(expired: true),
            _ => "not-a-jwt"
        };
        using var response = await Negotiate(location, token);
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [DataTestMethod]
    [DataRow("missing-id")]
    [DataRow("missing-role")]
    [DataRow("invalid-type")]
    [DataRow("refresh")]
    [DataRow("oauth-signup")]
    public async Task HubRejectsSignedTokensWithoutPlayerIdentity(string kind)
    {
        var claims = PlayerClaims();
        switch (kind)
        {
            case "missing-id": claims.RemoveAll(c => c.Type == "user_id"); break;
            case "missing-role": claims.RemoveAll(c => c.Type == ClaimTypes.Role); break;
            case "invalid-type":
                claims.RemoveAll(c => c.Type == "user_type");
                claims.Add(new Claim("user_type", "unknown"));
                break;
            case "oauth-signup": claims = new List<Claim> { new(ClaimTypes.Role, "new_oauth") }; break;
            default: claims.Clear(); break;
        }
        using var response = await Negotiate("token", WriteToken(claims));
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [DataTestMethod]
    [DataRow("token")]
    [DataRow("access_token")]
    public async Task ValidHeaderTakesPrecedenceOverInvalidQueryToken(string parameter)
    {
        SetBearer(CreateToken());
        using var response = await Negotiate(parameter, "not-a-jwt");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [DataTestMethod]
    [DataRow("token")]
    [DataRow("access_token")]
    public async Task InvalidHeaderCannotFallBackToQueryToken(string parameter)
    {
        SetBearer("not-a-jwt");
        using var response = await Negotiate(parameter, CreateToken());
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private Task<HttpResponseMessage> UpdateProfile(string query = "") =>
        _client.PostAsJsonAsync("/User/UpdateUserProfile" + query,
            new UpdateProfileDto("Test Player", "A valid biography.", "IN"));

    private Task<HttpResponseMessage> Negotiate(string location, string token)
    {
        if (location == "header")
        {
            SetBearer(token);
            return _client.PostAsync(HubPath, null);
        }
        return _client.PostAsync(HubPath + "&" + location + "=" + Uri.EscapeDataString(token), null);
    }

    private void SetBearer(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private void AssertNoProfileWrite() =>
        _users.Verify(x => x.UpdateUserProfile(It.IsAny<string>(), It.IsAny<UpdateProfileDto>()), Times.Never);

    private static List<Claim> PlayerClaims(string userType = "normal_user") => new()
    {
        new("user_id", UserId), new("user_type", userType), new(ClaimTypes.Role, "player")
    };

    private static string CreateToken(string userType = "normal_user", bool signed = true,
        string key = SigningKey, bool expired = false) => WriteToken(PlayerClaims(userType), signed, key, expired);

    private static string WriteToken(IEnumerable<Claim> claims, bool signed = true,
        string key = SigningKey, bool expired = false)
    {
        var expires = DateTime.UtcNow.AddMinutes(expired ? -10 : 60);
        var credentials = signed
            ? new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256)
            : null;
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "security-tests", "security-tests", claims, expires.AddMinutes(-60), expires, credentials));
    }
}
