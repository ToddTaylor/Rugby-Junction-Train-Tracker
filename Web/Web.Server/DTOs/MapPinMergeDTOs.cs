namespace Web.Server.DTOs
{
    public class MapPinMergeDTO
    {
        public int ID { get; set; }
        public DateTime CreatedAt { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string BeaconName { get; set; } = string.Empty;
        public string SubdivisionName { get; set; } = string.Empty;
        public string? Direction { get; set; }
        public int SurvivingMapPinID { get; set; }
        public int RemovedMapPinID { get; set; }
        public List<MapPinMergeAddressDTO> SurvivingAddresses { get; set; } = [];
        public List<MapPinMergeAddressDTO> RemovedAddresses { get; set; } = [];
        public List<MapPinMergeEvidenceDTO> Evidence { get; set; } = [];
    }

    public record MapPinMergeAddressDTO(int AddressID, int? DpuTrainID, string Source);

    /// <summary>When the two pins of a merge were first and last heard at one beacon, in UTC.</summary>
    public record MapPinMergeEvidenceDTO(
        string BeaconName,
        DateTime SurvivingFirstHeard,
        DateTime SurvivingLastHeard,
        DateTime RemovedFirstHeard,
        DateTime RemovedLastHeard);

    /// <summary>One page of merges, newest first, and how many there are in all.</summary>
    public record MapPinMergePageDTO(List<MapPinMergeDTO> Items, int TotalCount);

    public class MapPinMergeSettingsDTO
    {
        public bool MovementMergeEnabled { get; set; }
    }

    public class UpdateMapPinMergeSettingsDTO
    {
        // Nullable and required, so a body without it is refused rather than read as "off".
        [System.ComponentModel.DataAnnotations.Required]
        public bool? MovementMergeEnabled { get; set; }
    }
}
