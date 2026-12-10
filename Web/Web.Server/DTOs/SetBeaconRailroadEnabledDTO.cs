namespace Web.Server.DTOs
{
    /// <summary>
    /// Body of the request that enables or disables a beacon railroad.
    /// </summary>
    public class SetBeaconRailroadEnabledDTO
    {
        /// <summary>
        /// True to enable the beacon railroad, false to disable it.
        /// </summary>
        public bool Enabled { get; set; }
    }
}
