namespace Web.Server.DTOs
{
    /// <summary>
    /// Which telemetry to return. A filter with several values matches any of them; an empty filter matches all.
    /// </summary>
    public class TelemetryLogQuery
    {
        public const int DefaultPageSize = 25;
        public const int MaxPageSize = 100;

        /// <summary>Zero-based page number.</summary>
        public int Page { get; set; }

        /// <summary>Rows per page, 1 to 100.</summary>
        public int PageSize { get; set; } = DefaultPageSize;

        public List<string> BeaconNames { get; set; } = [];
        public List<string> Sources { get; set; } = [];
        public List<int> AddressIDs { get; set; } = [];
        public List<int> TrainIDs { get; set; } = [];
        public List<int> MapPinIDs { get; set; } = [];

        /// <summary>A TelemetryDTO property name in camel case. Anything else sorts by lastUpdate.</summary>
        public string? SortBy { get; set; }

        public bool Descending { get; set; } = true;
    }

    /// <summary>
    /// One page of telemetry, with what the log needs to show its pager and beacon filter.
    /// </summary>
    public class TelemetryLogResponse(IEnumerable<TelemetryDTO> data, List<string> errors)
        : MessageEnvelope<IEnumerable<TelemetryDTO>>(data, errors)
    {
        /// <summary>How many rows match the filters, over all pages.</summary>
        public int TotalCount { get; set; }

        /// <summary>The beacons that have any telemetry, whatever the filters.</summary>
        public List<string> BeaconNames { get; set; } = [];
    }
}
