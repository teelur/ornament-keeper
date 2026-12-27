using Microsoft.AspNetCore.Identity;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>Turns account mistakes into messages next to the field they are about.</summary>
public static class AccountProblems
{
    public static IResult ToProblem(this IdentityResult result)
    {
        var error = result.Errors.First();
        return error.Code switch
        {
            nameof(IdentityErrorDescriber.DuplicateUserName) => ForField(
                "username",
                "This username is taken."
            ),
            nameof(IdentityErrorDescriber.InvalidUserName) => ForField("username", error.Description),
            nameof(IdentityErrorDescriber.PasswordTooShort) => ForField(
                "password",
                "Use at least 12 characters."
            ),
            _ => ForField("password", error.Description),
        };
    }

    public static IResult ForField(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
