namespace Web.Server.Middleware;

/// <summary>
/// How long browsers may keep the web client and user guide files.
/// </summary>
public static class StaticFileCaching
{
    /// <summary>Folders whose file names change with their content, so a file never needs to be fetched twice.</summary>
    private static readonly PathString[] HashedFolders = ["/assets", "/docs/assets"];

    /// <summary>Folders with files worth compressing. API responses are left out: see Program.cs.</summary>
    private static readonly PathString[] CompressedFolders = ["/data", .. HashedFolders];

    public static bool IsCompressed(PathString path) => CompressedFolders.Any(folder => path.StartsWithSegments(folder));

    /// <summary>
    /// The Cache-Control value for a file, or null to send none. Pages are checked for a new version on every visit,
    /// because they name the current scripts. So is the map data, whose name stays the same when it changes. A page
    /// may be served for a missing script's address, so the file decides before the folder does.
    /// </summary>
    public static string? CacheControlFor(PathString path, string fileName)
    {
        if (fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/data"))
        {
            return "no-cache";
        }

        return HashedFolders.Any(folder => path.StartsWithSegments(folder)) ? "public, max-age=31536000, immutable" : null;
    }

    public static void Apply(Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext context)
    {
        var cacheControl = CacheControlFor(context.Context.Request.Path, context.File.Name);
        if (cacheControl != null)
        {
            context.Context.Response.Headers.CacheControl = cacheControl;
        }
    }
}
