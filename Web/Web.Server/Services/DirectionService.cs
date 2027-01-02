using Web.Server.Entities;
using Web.Server.Enums;

namespace Web.Server.Services
{
    /// <summary>Which way a train went to reach a beacon.</summary>
    /// <param name="Direction">The timetable direction, N, S, E or W. Shown to users as text.</param>
    /// <param name="Heading">The compass bearing of the track there, 0 to 359. Only for drawing the arrow.</param>
    public sealed record TrainMovement(string Direction, int Heading);

    public static class DirectionService
    {
        /// <summary>
        /// The direction and heading of a train that moved from one beacon to another, or null when they are level
        /// with each other, so that neither timetable direction fits.
        /// </summary>
        public static TrainMovement? GetMovement(BeaconRailroad from, BeaconRailroad to, BeaconNeighborMap map)
        {
            var railroadId = to.Subdivision.RailroadID;
            var at = new RailroadBeacon(railroadId, to.BeaconID);

            // Measured from the last beacon along the track, even when that one did not hear the train: a route that
            // turns back, such as Mosinee to Hewitt through Junction City, ends in another direction than it began.
            var arrival = map.GetArrival(at, new RailroadBeacon(railroadId, from.BeaconID));
            var previous = arrival?.Previous ?? new TrackPoint(from.Latitude, from.Longitude);

            var direction = GetTimetableDirection(previous, new TrackPoint(to.Latitude, to.Longitude), to.Subdivision.TimetableDirection);
            if (direction == null)
            {
                return null;
            }

            var heading = arrival?.Heading;
            if (heading == null)
            {
                var straight = GeoMath.BearingDegrees(previous.Latitude, previous.Longitude, to.Latitude, to.Longitude);
                heading = map.GetTrackHeading(at, straight) ?? straight;
            }

            return new TrainMovement(direction, (int)Math.Round(heading.Value) % 360);
        }

        public static string? GetTimetableDirection(TrackPoint from, TrackPoint to, TimetableDirection timetable)
        {
            return timetable == TimetableDirection.EastWest
                ? Pick(to.Longitude - from.Longitude, "E", "W")
                : Pick(to.Latitude - from.Latitude, "N", "S");

            static string? Pick(double change, string increasing, string decreasing) =>
                change > 0 ? increasing : change < 0 ? decreasing : null;
        }

        /// <summary>
        /// The compass bearing a map pin's arrow points, or null when its direction is not known. A pin saved before
        /// headings were recorded has only a compass direction.
        /// </summary>
        public static double? GetHeading(MapPin mapPin) => mapPin.Heading ?? BearingOf(mapPin.Direction);

        private static double? BearingOf(string? direction) => direction?.Trim().ToUpperInvariant() switch
        {
            "N" => 0,
            "NE" => 45,
            "E" => 90,
            "SE" => 135,
            "S" => 180,
            "SW" => 225,
            "W" => 270,
            "NW" => 315,
            _ => null
        };
    }
}
