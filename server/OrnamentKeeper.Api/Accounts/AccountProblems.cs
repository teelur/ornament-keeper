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
            nameof(IdentityErrorDescriber.DuplicateEmail)
            or nameof(IdentityErrorDescriber.DuplicateUserName) => ForField(
                "email",
                "This email already has an account."
            ),
            nameof(IdentityErrorDescriber.InvalidEmail)
            or nameof(IdentityErrorDescriber.InvalidUserName) => ForField(
                "email",
                "Enter a valid email address."
            ),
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
