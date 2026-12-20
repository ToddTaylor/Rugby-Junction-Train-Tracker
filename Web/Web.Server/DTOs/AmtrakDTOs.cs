namespace Web.Server.DTOs
{
    public class AmtrakTrackedTrainDTO
    {
        public int ID { get; set; }
        public required string TrainNumber { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUpdate { get; set; }
    }

    public class CreateAmtrakTrackedTrainDTO
    {
        public required string TrainNumber { get; set; }
    }

    public class AmtrakPollingConfigurationDTO
    {
        public int ID { get; set; }
        public int PollIntervalSeconds { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUpdate { get; set; }
    }

    public class UpdateAmtrakPollingConfigurationDTO
    {
        public int PollIntervalSeconds { get; set; }
    }

    public class PassengerMapPinDTO
    {
        public int ID { get; set; }
        public required string Provider { get; set; }
        public required string RouteName { get; set; }
        public required string TrainNum { get; set; }
        public required string TrainId { get; set; }
        public required string Heading { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public int Velocity { get; set; }

        /// <summary>When the train's GPS position was reported (UTC).</summary>
        public DateTime UpdatedAt { get; set; }

        /// <summary>
        /// The track ahead of the train as [latitude, longitude] pairs, starting at the reported position
        /// moved onto the track. The map moves the pin along it at the reported speed until the next report.
        /// Empty when the route's track is unknown.
        /// </summary>
        public IReadOnlyList<double[]> PathAhead { get; set; } = [];
        public bool IsStale { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUpdate { get; set; }
    }
}