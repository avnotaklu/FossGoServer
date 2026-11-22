The codebase should be fairly easy to understand. I have tried to make the code self-documenting.

However, this also means there are not many comments in the code. If you are studying the code, you can add comments as you go. PRs are welcome in this department.
I will be adding comments, whenever working on that section of the code.

It uses [ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-8.0) framework for web services and the [Orleans](https://learn.microsoft.com/en-us/dotnet/orleans/) Distributed Actor model.

[MongoDB](https://www.mongodb.com/docs/manual/introduction/) is the primary database.

# Authentication contracts

Profile updates require a registered player's bearer token. `POST /User/UpdateUserProfile`
uses the token's `user_id` claim; a `userId` query parameter does not select the account
being updated. User objects in profile and authentication responses contain only profile
fields. Access and refresh tokens belong in the authentication response's `creds` object.

SignalR connections to `/mainHub` require a validated player token. Browser transports can
send it as `access_token` or the existing `token` query parameter. An `Authorization`
header takes precedence when present. Query tokens are accepted only on the hub path.

Run the security regression tests with the .NET 8 runtime installed:

```sh
dotnet test Tests/Tests.csproj --configuration Release --filter 'FullyQualifiedName~AuthenticationBoundaryTest|FullyQualifiedName~UserSerializationTest'
```

# Do this
If you want to fix things or add features, open an issue first so we can discuss it.

If you have variants in mind, let me know that as well. I am looking to design some fun variants for Go and implement them into the server.

I haven't started with localizations yet.
I think they are very important for a good user experience, especially because many go players are from a wide variety of countries.
If you are fluent in languages other than English. Hit me up.
