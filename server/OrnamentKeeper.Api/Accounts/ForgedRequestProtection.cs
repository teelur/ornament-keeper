namespace OrnamentKeeper.Api.Accounts;

public static class ForgedRequestProtection
{
    public const string HeaderName = "X-Ornament-Keeper";

    /// <summary>
    /// Requires a custom header on API requests that change something. Browsers only let another site
    /// send one if this API allows it through CORS, which it never does.
    /// </summary>
    public static void UseForgedRequestProtection(this WebApplication app) =>
        app.Use(
            async (context, next) =>
            {
                var request = context.Request;
                var isSafe =
                    HttpMethods.IsGet(request.Method)
                    || HttpMethods.IsHead(request.Method)
                    || HttpMethods.IsOptions(request.Method);

                if (
                    !isSafe
                    && request.Path.StartsWithSegments("/api")
                    && !request.Headers.ContainsKey(HeaderName)
                )
                {
                    await Results
                        .Problem($"The {HeaderName} header is missing.", statusCode: 403)
                        .ExecuteAsync(context);
                    return;
                }

                await next();
            }
        );
}
