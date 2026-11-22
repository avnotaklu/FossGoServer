using System.Text.Json;
using BadukServer;
using MongoDB.Bson;

namespace Tests;

[TestClass]
public class UserSerializationTest
{
    [TestMethod]
    public void StoredUserCredentialsAreExcludedFromJson()
    {
        var json = JsonSerializer.SerializeToElement(CreateUser(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.IsFalse(json.TryGetProperty("passwordHash", out _));
        Assert.IsFalse(json.TryGetProperty("refreshToken", out _));
        Assert.AreEqual("player", json.GetProperty("userName").GetString());
    }

    [TestMethod]
    public void JsonExclusionsDoNotRemoveMongoCredentials()
    {
        var document = CreateUser().ToBsonDocument();
        Assert.AreEqual("stored-password-hash", document[UserFieldNames.PasswordHash].AsString);
        Assert.AreEqual("stored-refresh-token", document[UserFieldNames.RefreshToken].AsString);
    }

    [TestMethod]
    public void ProfileResponseContainsOnlyProfileProperties()
    {
        var response = new UpdateProfileResult(CreateUser());
        var json = JsonSerializer.SerializeToElement(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var profile = json.GetProperty("user");
        CollectionAssert.AreEquivalent(new[]
        {
            "id", "email", "googleSignIn", "userName", "fullName", "bio", "avatar",
            "nationality", "creationDate", "lastSeen"
        }, profile.EnumerateObject().Select(p => p.Name).ToArray());
    }

    private static User CreateUser() => new("player@example.invalid", false, "player", null,
        null, null, null, DateTime.UnixEpoch, DateTime.UnixEpoch,
        "stored-password-hash", "stored-refresh-token");
}
