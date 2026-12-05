using Web.Server.Entities;

namespace Web.Server.Services
{
    /// <summary>
    /// Rules for a beacon's remote view URL: the web page with a read-only view of the beacon PC's desktop.
    /// </summary>
    /// <remarks>
    /// Anyone holding the link can watch the desktop, so it is treated like the other beacon PC tools on the Server
    /// Health page: every Admin sees it, and a Custodian sees it only for beacons on the subdivisions they look after.
    /// </remarks>
    public static class BeaconRemoteViewUrl
    {
        public const int MaxLength = 500;

        /// <summary>
        /// Checks a URL entered by an admin. Blank means none, so the result is null. Anything else must be an absolute
        /// http or https URL of at most <see cref="MaxLength"/> characters; other schemes such as javascript: are refused
        /// because the URL is rendered as a link.
        /// </summary>
        /// <returns>True with the trimmed URL, or null for none; false with a message the admin can act on.</returns>
        public static bool TryNormalize(string? input, out string? url, out string? error)
        {
            url = null;
            error = null;

            var trimmed = input?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return true;
            }

            if (trimmed.Length > MaxLength)
            {
                error = $"The remote view URL must be {MaxLength} characters or less.";
                return false;
            }

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                error = "The remote view URL must be a full web address starting with https:// or http://.";
                return false;
            }

            url = trimmed;
            return true;
        }

        /// <summary>
        /// Whether the user may see the beacon's remote view URL: every Admin, and the Custodians of the subdivisions the
        /// beacon serves. The beacon's railroads and their subdivisions must be loaded.
        /// </summary>
        public static bool CanView(User? user, Beacon beacon) =>
            user != null
            && user.IsActive
            && (ServerSupportUsers.HasRole(user, "Admin")
                || (ServerSupportUsers.HasRole(user, "Custodian") && ServerSupportUsers.IsCustodianOf(user, beacon)));
    }
}
