using Web.Server.Entities;

namespace Web.Server.Services
{
    /// <summary>
    /// Rules for the state a beacon is in, kept as a two-letter postal abbreviation such as WI.
    /// </summary>
    public static class BeaconState
    {
        public const int Length = 2;

        /// <summary>
        /// The state given to beacons that had none, since every beacon was in Wisconsin when states were added.
        /// </summary>
        public const string Default = "WI";

        /// <summary>
        /// Checks a state entered by an admin.
        /// </summary>
        /// <returns>True with the upper-case abbreviation; false with a message the admin can act on.</returns>
        public static bool TryNormalize(string? input, out string state, out string? error)
        {
            state = string.Empty;
            error = null;

            var trimmed = input?.Trim() ?? string.Empty;
            if (trimmed.Length != Length || !trimmed.All(char.IsAsciiLetter))
            {
                error = "Enter the state as its two-letter abbreviation, such as WI.";
                return false;
            }

            state = trimmed.ToUpperInvariant();
            return true;
        }

        /// <summary>
        /// How a beacon is named in lists that mix beacons from several states, such as "WI - Owen".
        /// </summary>
        public static string Label(Beacon beacon) =>
            string.IsNullOrWhiteSpace(beacon.State) ? beacon.Name : $"{beacon.State} - {beacon.Name}";
    }
}
