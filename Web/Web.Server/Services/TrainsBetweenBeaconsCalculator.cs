using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Services.Rules;

namespace Web.Server.Services
{
    /// <summary>
    /// Decides which trains are between beacons, and between which ones, from the map pins and where each has been.
    /// </summary>
    public static class TrainsBetweenBeaconsCalculator
    {
        /// <summary>
        /// A train heard more recently than this is left out. The map removes some pins after 2.5 minutes, and keeps
        /// showing the pin of a train in this list until then.
        /// </summary>
        public static readonly TimeSpan MinimumSilence = TimeSpan.FromMinutes(2);

        /// <summary>The least time a silent train is shown, unless it went past the last beacon.</summary>
        public static readonly TimeSpan MinimumShown = TimeSpan.FromMinutes(60);

        /// <summary>A train that would have averaged less than this to the next beacon is overdue.</summary>
        public const double OverdueMph = 25;

        /// <summary>A train that would have averaged less than this to the next beacon is no longer shown.</summary>
        public const double RemoveMph = 15;

        /// <summary>How far back map pins are needed: the longest time any train is shown.</summary>
        public static TimeSpan GetLookback(BeaconNeighborMap map) =>
            Longest(MinimumShown, TravelTime(map.Segments.Select(s => s.Path.Miles).DefaultIfEmpty().Max(), RemoveMph));

        /// <param name="mapPins">Every map pin updated within <see cref="GetLookback"/>.</param>
        /// <param name="histories">The history records of those map pins: one for each stay at a beacon.</param>
        /// <param name="beaconRailroads">The enabled beacon railroads.</param>
        /// <param name="map">Which of those beacons are next to each other.</param>
        /// <param name="utcNow">The current time.</param>
        public static List<TrainBetweenBeaconsDTO> Calculate(
            IEnumerable<MapPin> mapPins,
            IEnumerable<MapPinHistory> histories,
            IEnumerable<BeaconRailroad> beaconRailroads,
            BeaconNeighborMap map,
            DateTime utcNow)
        {
            var rows = beaconRailroads.ToDictionary(br => (br.BeaconID, br.SubdivisionID));
            var beaconNames = rows.Values.GroupBy(br => br.BeaconID).ToDictionary(g => g.Key, g => g.First().Beacon?.Name ?? string.Empty);
            var visitsByPin = histories
                .Where(h => h.OriginalMapPinID.HasValue)
                .GroupBy(h => h.OriginalMapPinID!.Value)
                .ToDictionary(g => g.Key, g => g.OrderBy(h => h.CreatedAt).ThenBy(h => h.ID).ToList());

            var trains = new List<SilentTrain>();
            var arrivals = new List<Arrival>();

            foreach (var mapPin in mapPins)
            {
                // A pin at a beacon that has been disabled since is not placed.
                if (!rows.TryGetValue((mapPin.BeaconID, mapPin.SubdivisionId), out var row))
                {
                    continue;
                }

                var visits = visitsByPin.GetValueOrDefault(mapPin.ID) ?? [];
                if (GetArrival(mapPin, visits) is Arrival arrival)
                {
                    arrivals.Add(arrival);
                }

                if (utcNow - mapPin.LastUpdate >= MinimumSilence && Place(mapPin, row, visits) is SilentTrain train)
                {
                    trains.Add(train);
                }
            }

            RemoveArrived(trains, arrivals, map);

            return trains
                .Where(train => utcNow - train.MapPin.LastUpdate < train.ShownFor)
                .OrderBy(train => train.MapPin.ID)
                .Select(ToDTO)
                .ToList();

            SilentTrain? Place(MapPin mapPin, BeaconRailroad row, List<MapPinHistory> visits)
            {
                var at = new RailroadBeacon(row.Subdivision.RailroadID, mapPin.BeaconID);

                if (mapPin.Moving == false)
                {
                    return new SilentTrain(mapPin, row, at, TrainBetweenBeaconsStatus.Stopped, null, MinimumShown);
                }

                // The direction is cleared once a train has been at a beacon for hours: it may leave either way.
                var onward = string.IsNullOrWhiteSpace(mapPin.Direction)
                    ? null
                    : map.GetOnward(at, GetPreviousBeacon(mapPin, visits), mapPin.Direction);
                if (onward == null)
                {
                    // At a railroad's only beacon no train ever gets a direction, so marking them all says nothing.
                    return map.HasNeighbors(at)
                        ? new SilentTrain(mapPin, row, at, TrainBetweenBeaconsStatus.DirectionUnknown, null, MinimumShown)
                        : null;
                }

                if (onward.Segments.Count == 0)
                {
                    return onward.Ahead == null
                        ? null
                        : new SilentTrain(mapPin, row, at, TrainBetweenBeaconsStatus.PastLastBeacon, onward, TravelTime(onward.Ahead.Miles, RemoveMph));
                }

                var miles = onward.Segments.Max(s => s.Path.Miles);
                var status = utcNow - mapPin.LastUpdate > TravelTime(miles, OverdueMph)
                    ? TrainBetweenBeaconsStatus.Overdue
                    : TrainBetweenBeaconsStatus.BetweenBeacons;
                return new SilentTrain(mapPin, row, at, status, onward, Longest(MinimumShown, TravelTime(miles, RemoveMph)));
            }

            RailroadBeacon? GetPreviousBeacon(MapPin mapPin, List<MapPinHistory> visits)
            {
                var previous = visits.LastOrDefault(v => v.BeaconID != mapPin.BeaconID);
                return previous == null ? null : ToRailroadBeacon(previous);
            }

            RailroadBeacon? ToRailroadBeacon(MapPinHistory visit) =>
                rows.TryGetValue((visit.BeaconID, visit.SubdivisionId), out var row)
                    ? new RailroadBeacon(row.Subdivision.RailroadID, visit.BeaconID)
                    : null;

            Arrival? GetArrival(MapPin mapPin, List<MapPinHistory> visits)
            {
                if (visits.Count == 0 || ToRailroadBeacon(visits[0]) is not RailroadBeacon at)
                {
                    return null;
                }

                var next = visits.FirstOrDefault(v => v.BeaconID != at.BeaconID);
                return new Arrival(mapPin, at, visits[0].CreatedAt, next == null ? null : ToRailroadBeacon(next));
            }

            TrainBetweenBeaconsDTO ToDTO(SilentTrain train) => new()
            {
                MapPinID = train.MapPin.ID,
                ShareCode = train.MapPin.ShareCode,
                Railroad = train.Row.Subdivision.Railroad.Name,
                BeaconID = train.MapPin.BeaconID,
                BeaconName = beaconNames[train.MapPin.BeaconID],
                SubdivisionID = train.MapPin.SubdivisionId,
                Direction = train.MapPin.Direction,
                IsLocal = train.MapPin.IsLocal,
                LastUpdate = train.MapPin.LastUpdate,
                Status = train.Status,
                NextBeacons = (train.Onward?.Segments ?? []).Select(segment => new NextBeaconDTO
                {
                    BeaconID = segment.Other(train.At).BeaconID,
                    BeaconName = beaconNames[segment.Other(train.At).BeaconID],
                    SegmentID = segment.ID,
                    Miles = Math.Round(segment.Path.Miles, 1)
                }).ToList(),
                AheadPath = train.Onward?.Ahead == null ? null : ToPoints(train.Onward.Ahead)
            };
        }

        public static IReadOnlyList<double[]> ToPoints(TrackPath path) =>
            path.Points.Select(point => new[] { point.Latitude, point.Longitude }).ToList();

        /// <summary>
        /// Drops trains that have probably reached the next beacon under a new map pin, as when its HOT was heard at
        /// one beacon and its DPU at the next. Each pin that started at a beacon accounts for one train expected
        /// there: the one that has waited longest, if the two can be one train and it had time to get there.
        /// </summary>
        private static void RemoveArrived(List<SilentTrain> trains, List<Arrival> arrivals, BeaconNeighborMap map)
        {
            var expected = trains
                .Where(train => train.Onward is { Segments.Count: > 0 })
                .OrderBy(train => train.MapPin.LastUpdate)
                .ToList();

            foreach (var arrival in arrivals.OrderBy(a => a.At))
            {
                var arrived = expected.FirstOrDefault(train =>
                    train.MapPin.ID != arrival.MapPin.ID
                    && MapPinService.CanBeSameTrain(train.MapPin, arrival.MapPin)
                    && train.Onward!.Segments.Any(segment =>
                        segment.Other(train.At) == arrival.Beacon && HadTimeToArrive(train, segment, arrival))
                    && !WentToward(arrival, train.At));
                if (arrived != null)
                {
                    expected.Remove(arrived);
                    trains.Remove(arrived);
                }
            }

            bool WentToward(Arrival arrival, RailroadBeacon beacon) =>
                arrival.Next is RailroadBeacon next && map.GetNeighborToward(arrival.Beacon, next) == beacon;
        }

        private static bool HadTimeToArrive(SilentTrain train, BeaconSegment segment, Arrival arrival)
        {
            // No speed means no time passed: the pin started before the train was last heard.
            var mph = TrainSpeedSanityMath.TryGetSpeedMph(
                TrainSpeedSanityMath.GetAdjustedDistanceMiles(segment.Path.Miles), train.MapPin.LastUpdate, arrival.At);
            return mph <= MapPinService.SPEED_THRESHOLD_MPH;
        }

        private static TimeSpan TravelTime(double miles, double mph) => TimeSpan.FromHours(miles / mph);

        private static TimeSpan Longest(TimeSpan first, TimeSpan second) => first > second ? first : second;

        private sealed record SilentTrain(
            MapPin MapPin, BeaconRailroad Row, RailroadBeacon At, TrainBetweenBeaconsStatus Status, OnwardTrack? Onward, TimeSpan ShownFor);

        /// <summary>Where and when a map pin started, and the beacon it went to next, if any.</summary>
        private sealed record Arrival(MapPin MapPin, RailroadBeacon Beacon, DateTime At, RailroadBeacon? Next);
    }
}
