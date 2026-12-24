using Microsoft.Net.Http.Headers;

namespace Isdlc.Api.Common;

/// <summary>
/// Gives the built Angular screens from wwwroot, so the published app has one address (docs/deployment.md). In
/// development wwwroot does not exist and nothing here answers.
/// </summary>
public static class WebAppExtensions
{
    private const string Index = "index.html";

    /// <summary>The screens' files; open to everyone, since the sign-in page is one of them.</summary>
    public static void UseWebApp(this WebApplication app)
    {
        if (HasWebApp(app))
        {
            app.UseStaticFiles(Files());
        }
    }

    /// <summary>Every other address is a page of the Angular app (/projects/14), except under /api and /hubs: a wrong one there is 404.</summary>
    public static void MapWebApp(this WebApplication app)
    {
        if (HasWebApp(app))
        {
            app.MapFallback("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
            app.MapFallback("/hubs/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
            app.MapFallbackToFile(Index, Files()).AllowAnonymous();
        }
    }

    private static bool HasWebApp(WebApplication app) => app.Environment.WebRootFileProvider.GetFileInfo(Index).Exists;

    /// <summary>
    /// Browsers ask again for index.html each time: it names the current version's scripts. Those carry a hash in their
    /// names, so a changed one has a new name.
    /// </summary>
    private static StaticFileOptions Files() => new()
    {
        OnPrepareResponse = context =>
        {
            var headers = context.Context.Response.Headers;
            headers[HeaderNames.CacheControl] = context.File.Name.EndsWith(".js", StringComparison.Ordinal)
                || context.File.Name.EndsWith(".css", StringComparison.Ordinal)
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            headers[HeaderNames.XContentTypeOptions] = "nosniff";
            // No other site may show Specta inside its own page and trick people into clicking (clickjacking).
            headers[HeaderNames.XFrameOptions] = "DENY";
        },
    };
}
