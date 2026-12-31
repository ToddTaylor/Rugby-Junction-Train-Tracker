using System.Text.Json;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.Server.Services
{
    public class MapPinMergeService : IMapPinMergeService
    {
        public const int MaxPageSize = 100;

        /// <summary>How far back a pin's readings are read. Long enough for a train held at the previous beacon.</summary>
        public const int READINGS_WINDOW_HOURS = 6;

        /// <summary>How recently a pin must have been heard to make a match ambiguous.</summary>
        public const int RIVAL_WINDOW_MINUTES = 15;

        private readonly IMapPinMergeRepository _mergeRepository;
        private readonly IMapPinRepository _mapPinRepository;
        private readonly ITelemetryRepository _telemetryRepository;
        private readonly ITimeProvider _timeProvider;

        public MapPinMergeService(
            IMapPinMergeRepository mergeRepository,
            IMapPinRepository mapPinRepository,
            ITelemetryRepository telemetryRepository,
            ITimeProvider timeProvider)
        {
            _mergeRepository = mergeRepository;
            _mapPinRepository = mapPinRepository;
            _telemetryRepository = telemetryRepository;
            _timeProvider = timeProvider;
        }

        public async Task<MapPinMovementMatch?> FindMovementMatchAsync(MapPin mapPin, Telemetry telemetry)
        {
            // Checked first because they need no query: most readings end here.
            if (string.IsNullOrWhiteSpace(mapPin.Direction) ||
                !(MapPinMovementMatcher.IsDpuOnly(mapPin) || MapPinMovementMatcher.IsHotEotOnly(mapPin)) ||
                !await _mergeRepository.GetMovementMergeEnabledAsync())
            {
                return null;
            }

            var railroadId = mapPin.BeaconRailroad?.Subdivision?.RailroadID;
            var pinsHere = await GetPinsAtBeaconAsync(telemetry.Beacon, railroadId);

            var partnerCutoff = _timeProvider.UtcNow.AddMinutes(-MapPinService.TIME_THRESHOLD_MINUTES);
            var candidates = pinsHere
                .Where(p => p.ID != mapPin.ID &&
                    p.SubdivisionId == mapPin.SubdivisionId &&
                    p.LastUpdate >= partnerCutoff &&
                    MapPinMovementMatcher.AreComplementary(mapPin, p))
                .ToList();

            if (candidates.Count == 0)
            {
                return null;
            }

            // The reading being processed is linked to its map pin only after merging, so it is added here.
            var readings = await GetReadingsAsync(mapPin.ID);
            readings.RemoveAll(t => t.ID == telemetry.ID);
            readings.Add(telemetry);

            var visitsByPin = new Dictionary<int, List<BeaconVisit>> { [mapPin.ID] = MapPinMovementMatcher.GetVisits(readings) };
            var visits = visitsByPin[mapPin.ID];

            MapPin? partner = null;
            foreach (var candidate in candidates)
            {
                if (MapPinMovementMatcher.MovedTogether(mapPin, visits, candidate, await GetVisitsAsync(candidate)))
                {
                    if (partner != null)
                    {
                        return null;
                    }

                    partner = candidate;
                }
            }

            if (partner == null)
            {
                return null;
            }

            // A pin that has not reached this beacon yet can be the real partner, such as the HOT/EOT pin of
            // the DPUs' own train, so pins still at the previous beacon count too.
            var previousBeacon = readings.OrderByDescending(t => t.ID).First(t => t.BeaconID == visits[1].BeaconID).Beacon;
            var pinsAtPrevious = await GetPinsAtBeaconAsync(previousBeacon, railroadId);

            foreach (var rival in pinsHere.Concat(pinsAtPrevious).DistinctBy(p => p.ID))
            {
                if (rival.ID == mapPin.ID || rival.ID == partner.ID)
                {
                    continue;
                }

                // A rival is of the other kind than one of the two, and competes for that one.
                var wanted = MapPinMovementMatcher.AreComplementary(rival, mapPin) ? mapPin
                    : MapPinMovementMatcher.AreComplementary(rival, partner) ? partner
                    : null;

                if (wanted != null && MapPinMovementMatcher.MightBeSameTrain(
                        rival, await GetVisitsAsync(rival), wanted, await GetVisitsAsync(wanted), visits[0].BeaconID, visits[1].BeaconID))
                {
                    return null;
                }
            }

            var partnerVisits = await GetVisitsAsync(partner);

            return new MapPinMovementMatch(partner,
            [
                CreateEvidence(previousBeacon?.Name, visits[1], partnerVisits[1]),
                CreateEvidence(telemetry.Beacon?.Name, visits[0], partnerVisits[0])
            ]);

            async Task<List<BeaconVisit>> GetVisitsAsync(MapPin pin)
            {
                if (!visitsByPin.TryGetValue(pin.ID, out var pinVisits))
                {
                    visitsByPin[pin.ID] = pinVisits = MapPinMovementMatcher.GetVisits(await GetReadingsAsync(pin.ID));
                }

                return pinVisits;
            }
        }

        private async Task<List<Telemetry>> GetReadingsAsync(int mapPinId) =>
            [.. await _telemetryRepository.GetRecentsForMapPinAsync(mapPinId, _timeProvider.UtcNow.AddHours(-READINGS_WINDOW_HOURS)) ?? []];

        /// <summary>
        /// The recent map pins at a beacon on any of the railroad's subdivisions there. A train first heard
        /// at a junction can be placed on another subdivision than the one it is on.
        /// </summary>
        private async Task<List<MapPin>> GetPinsAtBeaconAsync(Beacon? beacon, int? railroadId)
        {
            var pins = new List<MapPin>();

            foreach (var beaconRailroad in beacon?.EnabledBeaconRailroads ?? [])
            {
                if (beaconRailroad.Subdivision?.RailroadID == railroadId)
                {
                    pins.AddRange(await _mapPinRepository.GetAllByBeaconAsync(beaconRailroad.BeaconID, beaconRailroad.SubdivisionID, RIVAL_WINDOW_MINUTES) ?? []);
                }
            }

            return pins;
        }

        private static MapPinMergeEvidenceDTO CreateEvidence(string? beaconName, BeaconVisit surviving, BeaconVisit removed) =>
            new(beaconName ?? $"Beacon {surviving.BeaconID}", surviving.FirstHeard, surviving.LastHeard, removed.FirstHeard, removed.LastHeard);

        /// <summary>
        /// The record of a merge. Call it before the addresses are moved to the surviving pin.
        /// </summary>
        public static MapPinMerge CreateRecord(
            MapPin survivor, MapPin removed, Telemetry telemetry, string kind, IReadOnlyList<MapPinMergeEvidenceDTO> evidence)
        {
            return new MapPinMerge
            {
                Kind = kind,
                BeaconID = survivor.BeaconID,
                BeaconName = telemetry.Beacon?.Name ?? string.Empty,
                SubdivisionID = survivor.SubdivisionId,
                SubdivisionName = survivor.BeaconRailroad?.Subdivision?.Name ?? string.Empty,
                Direction = survivor.Direction ?? removed.Direction,
                SurvivingMapPinID = survivor.ID,
                RemovedMapPinID = removed.ID,
                SurvivingAddressesJson = SerializeAddresses(survivor),
                RemovedAddressesJson = SerializeAddresses(removed),
                EvidenceJson = JsonSerializer.Serialize(evidence)
            };
        }

        /// <summary>
        /// The note for the telemetry log on the reading that caused a merge.
        /// </summary>
        public static string DescribeMerge(MapPin removed, string kind, IReadOnlyList<MapPinMergeEvidenceDTO> evidence, string? direction)
        {
            var addresses = removed.Addresses ?? [];
            var devices = new List<string>();
            var hotEotIds = addresses.Where(a => a.DpuTrainID == null).Select(a => a.AddressID).Distinct().ToList();
            var dpuTrainIds = addresses.Where(a => a.DpuTrainID != null).Select(a => a.DpuTrainID).Distinct().ToList();

            if (hotEotIds.Count > 0)
            {
                devices.Add($"HOT/EOT {string.Join(", ", hotEotIds)}");
            }
            if (dpuTrainIds.Count > 0)
            {
                devices.Add($"DPU train {string.Join(", ", dpuTrainIds)}");
            }

            var reason = kind == MapPinMergeKind.Movement
                ? $"heard together at {string.Join(" and ", evidence.Select(e => e.BeaconName))}, both {direction}"
                : $"heard at this single-track beacon within {MapPinService.TIME_THRESHOLD_MINUTES} minutes";

            return $"Combined pin {removed.ID} ({string.Join("; ", devices)}) into this pin: {reason}";
        }

        public Task RecordAsync(MapPinMerge merge) => _mergeRepository.AddAsync(merge);

        public async Task<MapPinMergePageDTO> GetPageAsync(int page, int pageSize)
        {
            var (items, totalCount) = await _mergeRepository.GetPageAsync(
                Math.Clamp(page, 0, int.MaxValue / MaxPageSize), Math.Clamp(pageSize, 1, MaxPageSize));

            return new MapPinMergePageDTO(items.Select(ToDto).ToList(), totalCount);
        }

        public async Task<MapPinMergeSettingsDTO> GetSettingsAsync() =>
            new() { MovementMergeEnabled = await _mergeRepository.GetMovementMergeEnabledAsync() };

        public async Task<MapPinMergeSettingsDTO> UpdateSettingsAsync(bool movementMergeEnabled)
        {
            await _mergeRepository.SetMovementMergeEnabledAsync(movementMergeEnabled);
            return await GetSettingsAsync();
        }

        private static string SerializeAddresses(MapPin mapPin) =>
            JsonSerializer.Serialize((mapPin.Addresses ?? []).Select(a => new MapPinMergeAddressDTO(a.AddressID, a.DpuTrainID, a.Source)));

        private static MapPinMergeDTO ToDto(MapPinMerge merge) => new()
        {
            ID = merge.ID,
            CreatedAt = merge.CreatedAt,
            Kind = merge.Kind,
            BeaconName = merge.BeaconName,
            SubdivisionName = merge.SubdivisionName,
            Direction = merge.Direction,
            SurvivingMapPinID = merge.SurvivingMapPinID,
            RemovedMapPinID = merge.RemovedMapPinID,
            SurvivingAddresses = JsonSerializer.Deserialize<List<MapPinMergeAddressDTO>>(merge.SurvivingAddressesJson) ?? [],
            RemovedAddresses = JsonSerializer.Deserialize<List<MapPinMergeAddressDTO>>(merge.RemovedAddressesJson) ?? [],
            Evidence = JsonSerializer.Deserialize<List<MapPinMergeEvidenceDTO>>(merge.EvidenceJson) ?? []
        };
    }
}
