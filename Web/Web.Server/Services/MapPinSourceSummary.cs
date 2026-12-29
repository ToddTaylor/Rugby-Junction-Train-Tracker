using Web.Server.DTOs;

namespace Web.Server.Services
{
    /// <summary>
    /// Fills in the device types a map pin's readings came from. Viewers do not get the addresses, so the map needs
    /// these for the HOT / EOT / DPU label and for how long the pin stays on the map.
    /// </summary>
    public static class MapPinSourceSummary
    {
        /// <summary>
        /// Runs whenever a map pin is mapped to its DTO, before the addresses are removed for a Viewer.
        /// </summary>
        public static void Apply(MapPinDTO mapPin)
        {
            var addresses = mapPin.Addresses ?? [];
            mapPin.AddressSourceTypes = DistinctTypes(addresses.Select(a => a.Source));
            mapPin.HasDpu = mapPin.AddressSourceTypes.Contains("DPU");
            mapPin.ActiveSourceType = Normalize((addresses.FirstOrDefault(a => a.IsActive) ?? addresses.FirstOrDefault())?.Source);
        }

        public static List<string> DistinctTypes(IEnumerable<string?> sources) =>
            sources.Select(Normalize).OfType<string>().Distinct().OrderBy(source => source).ToList();

        private static string? Normalize(string? source) =>
            string.IsNullOrWhiteSpace(source) ? null : source.Trim().ToUpperInvariant();
    }
}
