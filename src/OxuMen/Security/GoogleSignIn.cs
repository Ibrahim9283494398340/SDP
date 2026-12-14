using Microsoft.AspNetCore.Authentication;

namespace OxuMen.Security;

public static class GoogleSignIn
{
    // The Google handler's scheme name.
    public const string Scheme = "Google";

    // Short-lived cookie holding Google's answer until it is linked to
    // an OxuMen account. It never counts as being signed in to OxuMen.
    public const string ExternalScheme = "OxuMen.External";

    // Whether "Sign in with Google" is set up on this server.
    public static async Task<bool> IsAvailableAsync(
        this IAuthenticationSchemeProvider schemes)
    {
        return await schemes.GetSchemeAsync(Scheme) is not null;
    }
}
