namespace Web.Server.Entities
{
    /// <summary>
    /// A problem on a beacon PC that a support user cleared because it needs no action, for example a startup
    /// task that reported a failure even though it did its job. Stored as JSON on BeaconServerState.
    /// </summary>
    public class ClearedServerAlert
    {
        /// <summary>
        /// The problem as it was shown when it was cleared.
        /// </summary>
        public string Reason { get; set; } = string.Empty;

        public DateTime ClearedAt { get; set; }

        public string? ClearedBy { get; set; }

        /// <summary>
        /// The part of a problem that identifies it. Details in a trailing "(...)", such as a count, a size or a
        /// result code, can change from one report to the next without making it a different problem.
        /// </summary>
        public static string KeyFor(string reason)
        {
            var trimmed = reason.Trim();
            if (trimmed.EndsWith(')'))
            {
                var open = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
                if (open > 0)
                {
                    trimmed = trimmed[..open];
                }
            }

            return trimmed;
        }

        public bool Matches(string reason) => string.Equals(KeyFor(Reason), KeyFor(reason), StringComparison.OrdinalIgnoreCase);
    }
}
