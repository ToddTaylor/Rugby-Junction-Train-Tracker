using System.Text.RegularExpressions;

namespace Services.ConsoleClient
{
    /// <summary>
    /// The version.txt published beside the ConsoleApp on the assets site, in the format Train SDR uses:
    /// <code>
    /// version = 1.2.0
    /// sha256 = &lt;64 hex digits&gt;
    /// </code>
    /// </summary>
    public partial record ReleaseManifest(Version Version, string Sha256)
    {
        [GeneratedRegex(@"^\s*version\s*=\s*(\d+\.\d+\.\d+)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
        private static partial Regex VersionLine();

        [GeneratedRegex(@"^\s*sha256\s*=\s*([0-9A-Fa-f]{64})\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
        private static partial Regex Sha256Line();

        /// <summary>Returns the manifest, or null when the text has no version or SHA-256.</summary>
        public static ReleaseManifest? Parse(string text)
        {
            var version = VersionLine().Match(text);
            var sha256 = Sha256Line().Match(text);
            if (!version.Success || !sha256.Success)
            {
                return null;
            }
            return new ReleaseManifest(Version.Parse(version.Groups[1].Value), sha256.Groups[1].Value.ToLowerInvariant());
        }

        /// <summary>
        /// Writes the manifest text. The publish script writes the same format.
        /// </summary>
        public override string ToString() => $"version = {Version.ToString(3)}\nsha256 = {Sha256}\n";

        /// <summary>
        /// True if this release is newer than <paramref name="installed"/>, comparing the first three numbers only,
        /// so 1.2.0 and the assembly version 1.2.0.0 are the same.
        /// </summary>
        public bool IsNewerThan(Version installed) => Normalize(Version) > Normalize(installed);

        private static Version Normalize(Version version) =>
            new(version.Major, version.Minor, Math.Max(version.Build, 0));
    }
}
