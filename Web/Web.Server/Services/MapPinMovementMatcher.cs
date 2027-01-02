using Web.Server.Entities;
using Web.Server.Enums;

namespace Web.Server.Services
{
    /// <summary>A stay of a train at one beacon, by the beacon's own clock.</summary>
    public readonly record struct BeaconVisit(int BeaconID, DateTime FirstHeard, DateTime LastHeard);

    /// <summary>
    /// Decides whether a DPU map pin and a HOT/EOT map pin are one train by comparing when they were heard
    /// at the last two beacons. Only times from the same beacon are compared, so the clocks of different
    /// beacon PCs do not have to agree.
    /// </summary>
    public static class MapPinMovementMatcher
    {
        /// <summary>
        /// The longest silence between the two pins' stays at a beacon. Each device is reported at most
        /// once a minute, so the devices of one train are heard within about this time of each other.
        /// </summary>
        public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

        /// <summary>
        /// The most two pins may differ in when they left the previous beacon and reached this one. A
        /// beacon hears a train for several minutes, so the stays of a train and of one following it can
        /// overlap; their departures and arrivals are still a headway apart.
        /// </summary>
        public static readonly TimeSpan MaxOffset = TimeSpan.FromMinutes(5);

        /// <summary>
        /// The train's stays at beacons, newest first. Readings are taken in the order they were processed,
        /// because that is the order in which the map pin moved.
        /// </summary>
        public static List<BeaconVisit> GetVisits(IEnumerable<Telemetry> readings)
        {
            var visits = new List<BeaconVisit>();

            foreach (var reading in readings.OrderByDescending(t => t.ID))
            {
                if (visits.Count > 0 && visits[^1].BeaconID == reading.BeaconID)
                {
                    var visit = visits[^1];
                    visits[^1] = visit with
                    {
                        FirstHeard = reading.CreatedAt < visit.FirstHeard ? reading.CreatedAt : visit.FirstHeard,
                        LastHeard = reading.CreatedAt > visit.LastHeard ? reading.CreatedAt : visit.LastHeard
                    };
                }
                else
                {
                    visits.Add(new BeaconVisit(reading.BeaconID, reading.CreatedAt, reading.CreatedAt));
                }
            }

            return visits;
        }

        /// <summary>
        /// Whether one pin has only HOT/EOT addresses and the other only DPUs.
        /// </summary>
        public static bool AreComplementary(MapPin first, MapPin second) =>
            (IsHotEotOnly(first) && IsDpuOnly(second)) || (IsDpuOnly(first) && IsHotEotOnly(second));

        public static bool IsHotEotOnly(MapPin mapPin) =>
            mapPin.Addresses is { Count: > 0 } && mapPin.Addresses.All(a => a.Source == SourceEnum.HOT || a.Source == SourceEnum.EOT);

        public static bool IsDpuOnly(MapPin mapPin) =>
            mapPin.Addresses is { Count: > 0 } && mapPin.Addresses.All(a => a.Source == SourceEnum.DPU);

        /// <summary>
        /// Whether two known directions contradict each other, such as N and S. N and W do not: two
        /// subdivisions of one line can have different timetable directions.
        /// </summary>
        public static bool AreOppositeDirections(string? first, string? second)
        {
            return Contradict('N', 'S') || Contradict('E', 'W');

            bool Contradict(char one, char other) =>
                (Has(first, one) && Has(second, other)) || (Has(first, other) && Has(second, one));

            static bool Has(string? direction, char letter) =>
                direction?.Contains(letter, StringComparison.OrdinalIgnoreCase) == true;
        }

        /// <summary>
        /// Whether the two pins moved together: the same known direction, and the same last two beacons at
        /// the same times.
        /// </summary>
        public static bool MovedTogether(MapPin first, List<BeaconVisit> firstVisits, MapPin second, List<BeaconVisit> secondVisits)
        {
            return AreComplementary(first, second)
                && !string.IsNullOrWhiteSpace(first.Direction)
                && string.Equals(first.Direction, second.Direction, StringComparison.OrdinalIgnoreCase)
                && firstVisits.Count >= 2
                && secondVisits.Count >= 2
                && firstVisits[0].BeaconID == secondVisits[0].BeaconID
                && firstVisits[1].BeaconID == secondVisits[1].BeaconID
                && ArrivedTogether(firstVisits[0], secondVisits[0])
                && DepartedTogether(firstVisits[1], secondVisits[1]);
        }

        /// <summary>
        /// Whether the two pins might be one train as far as is known, though it is not proven. Used to find
        /// a pin that makes a match ambiguous, so it asks for less than <see cref="MovedTogether"/>: the pin
        /// may have been heard at only one of the two beacons, and its direction may be unknown.
        /// </summary>
        public static bool MightBeSameTrain(
            MapPin first, List<BeaconVisit> firstVisits, MapPin second, List<BeaconVisit> secondVisits, int currentBeaconId, int previousBeaconId)
        {
            if (!AreComplementary(first, second) || AreOppositeDirections(first.Direction, second.Direction))
            {
                return false;
            }

            var atCurrent = Compare(currentBeaconId, ArrivedTogether);
            var atPrevious = Compare(previousBeaconId, DepartedTogether);

            return atCurrent != false && atPrevious != false && (atCurrent == true || atPrevious == true);

            // Null when either pin was not heard at the beacon in its last two stays.
            bool? Compare(int beaconId, Func<BeaconVisit, BeaconVisit, bool> together)
            {
                var firstStay = firstVisits.Take(2).Where(v => v.BeaconID == beaconId).ToList();
                var secondStay = secondVisits.Take(2).Where(v => v.BeaconID == beaconId).ToList();
                return firstStay.Count == 0 || secondStay.Count == 0 ? null : together(firstStay[0], secondStay[0]);
            }
        }

        private static bool ArrivedTogether(BeaconVisit first, BeaconVisit second) =>
            HeardTogether(first, second) && (first.FirstHeard - second.FirstHeard).Duration() <= MaxOffset;

        private static bool DepartedTogether(BeaconVisit first, BeaconVisit second) =>
            HeardTogether(first, second) && (first.LastHeard - second.LastHeard).Duration() <= MaxOffset;

        private static bool HeardTogether(BeaconVisit first, BeaconVisit second) =>
            first.FirstHeard - second.LastHeard <= MaxGap && second.FirstHeard - first.LastHeard <= MaxGap;
    }
}
