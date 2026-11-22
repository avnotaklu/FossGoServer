namespace BadukServer.Dto;

public sealed record UserProfileDto(
    string? Id,
    string? Email,
    bool GoogleSignIn,
    string UserName,
    string? FullName,
    string? Bio,
    string? Avatar,
    string? Nationality,
    DateTime CreationDate,
    DateTime LastSeen)
{
    public static UserProfileDto FromUser(User user) => new(
        user.Id,
        user.Email,
        user.GoogleSignIn,
        user.UserName,
        user.FullName,
        user.Bio,
        user.Avatar,
        user.Nationality,
        user.CreationDate,
        user.LastSeen);
}
