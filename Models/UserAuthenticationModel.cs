using BadukServer;
using BadukServer.Dto;



public class UserAuthenticationModel
{
    public UserProfileDto User {get;set;}
    public AuthCreds Creds {get;set;}

    public UserAuthenticationModel(User user, AuthCreds creds)
    {
        User = UserProfileDto.FromUser(user);
        Creds = creds;
    }
}
