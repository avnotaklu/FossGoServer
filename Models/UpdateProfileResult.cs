using BadukServer;
using BadukServer.Dto;

public class UpdateProfileResult
{
    public UserProfileDto User { get; set; }

    public UpdateProfileResult(User user)
    {
        User = UserProfileDto.FromUser(user);
    }
}
