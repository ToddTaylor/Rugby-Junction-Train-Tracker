using MapsterMapper;
using Microsoft.AspNetCore.SignalR;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Hubs;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services.Rules;

namespace Web.Server.Services
{
    public class MapPinService : IMapPinService
    {
        public const int TIME_THRESHOLD_MINUTES = 2;
        public const int TIME_THRESHOLD_DPU_TRAIN_ONLY_MINUTES = 60;
        public const int TIME_THRESHOLD_DPU_EXACT_MINUTES = 360;
        public const int TIME_THRESHOLD_DPU_SAME_BEACON_TRAIN_ONLY_MAX_AGE_MINUTES = 30;
        public const int TIME_THRESHOLD_DPU_MINUTES = TIME_THRESHOLD_DPU_TRAIN_ONLY_MINUTES;
        public const int SPEED_THRESHOLD_MPH = 50;

        private enum DpuMatchStatus
        {
            Matched,
            NoMatch,
            Discarded
        }

        private sealed class DpuMatchResult
        {
            public DpuMatchStatus Status { get; init; }

            public MapPin? MatchedMapPin { get; init; }

            public string? DiscardReason { get; init; }
        }

        private enum MapPinDiscardStatus
        {
            Keep,
            Discard
        }

        private sealed class MapPinDiscardDecision
        {
            public MapPinDiscardStatus Status { get; init; }

            public string? Reason { get; init; }
        }

        private readonly int _stationaryDirectionNullThresholdHours;

        private readonly IBeaconRailroadService _beaconRailroadService;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IMapper _mapper;
        private readonly IMapPinRepository _mapPinRepository;
        private readonly ITimeProvider _timeProvider;
        private readonly ITelemetryRepository _telemetryRepository;
        private readonly IMapPinHistoryService _mapPinHistoryService;
        private readonly IMapPinRuleEngine _mapPinRuleEngine;
        private readonly ITelemetryRuleEngine _telemetryRuleEngine;
        private readonly ISubdivisionTrackageRightRepository _trackageRightRepository;
        private readonly IUserTrackedPinRepository _userTrackedPinRepository;
        private readonly IMapPinMergeService _mapPinMergeService;
        private readonly ILogger<MapPinService> _logger;
        private readonly Dictionary<string, Web.Server.Services.Processors.IMapPinProcessor> _processorMap;

        public MapPinService(
            IBeaconRailroadService beaconRailroadService,
            IMapPinHistoryService mapPinHistoryService,
            IMapPinRepository mapPinRepository,
            IHubContext<NotificationHub> hubContext,
            IMapper mapper,
            ITimeProvider timeProvider,
            ITelemetryRepository telemetryRepository,
            IMapPinRuleEngine mapPinRuleEngine,
            ITelemetryRuleEngine telemetryRuleEngine,
            ISubdivisionTrackageRightRepository trackageRightRepository,
            IUserTrackedPinRepository userTrackedPinRepository,
            IMapPinMergeService mapPinMergeService,
            ILogger<MapPinService> logger,
            IConfiguration configuration,
            Dictionary<string, Web.Server.Services.Processors.IMapPinProcessor> processorMap)
        {
            _beaconRailroadService = beaconRailroadService;
            _hubContext = hubContext;
            _mapper = mapper;
            _mapPinRepository = mapPinRepository;
            _timeProvider = timeProvider;
            _telemetryRepository = telemetryRepository;
            _mapPinHistoryService = mapPinHistoryService;
            _mapPinRuleEngine = mapPinRuleEngine;
            _telemetryRuleEngine = telemetryRuleEngine;
            _trackageRightRepository = trackageRightRepository;
            _userTrackedPinRepository = userTrackedPinRepository;
            _mapPinMergeService = mapPinMergeService;
            _logger = logger;
            _processorMap = processorMap;
            _stationaryDirectionNullThresholdHours = configuration.GetValue<int>("ApplicationSettings:StationaryDirectionNullThresholdHours", 6);
        }

        public async Task<bool> DeleteMapPinAsync(int id)
        {
            var wasDeleted = await _mapPinRepository.DeleteAsync(id);
            if (wasDeleted)
            {
                try
                {
                    await NotifyMapPinRemovedAsync(id);
                }
                catch (Exception ex)
                {
                    // The map pin is gone either way, so the caller must not be told that the delete failed.
                    _logger.LogError(ex, "Map pin {MapPinId} was deleted, but open pages could not be told.", id);
                }
            }

            return wasDeleted;
        }

        /// <summary>
        /// Tells every open page to drop a deleted map pin and any tracking label for it. Its tracked pins were
        /// deleted with it.
        /// </summary>
        private async Task NotifyMapPinRemovedAsync(int mapPinId)
        {
            var allClients = _hubContext.Clients?.All;
            if (allClients != null)
            {
                await allClients.SendCoreAsync(NotificationMethods.MapPinRemoved, [mapPinId], default);
                await allClients.SendCoreAsync(NotificationMethods.TrackedPinRemoved, [mapPinId], default);
            }
        }

        public async Task<IEnumerable<MapPin>> GetMapPinsAsync(int? minutes)
        {
            var mapPins = await _mapPinRepository.GetAllAsync(minutes);

            // Recalculate IsLocal flag for each map pin based on current subdivision settings
            foreach (var mapPin in mapPins)
            {
                if (mapPin.BeaconRailroad?.Subdivision != null && mapPin.Addresses.Any())
                {
                    var primaryAddressID = mapPin.Addresses.First().AddressID;
                    mapPin.IsLocal = LocalTrainEvaluator.IsLocalTrain(primaryAddressID, mapPin.BeaconRailroad.Subdivision);
                }
            }

            return mapPins;
        }

        public async Task<IEnumerable<MapPin>> GetMapPinsLatestAsync()
        {
            // Get latest from current MapPins table
            var mapPins = await _mapPinRepository.GetLatestAsync();

            // Recalculate IsLocal flag for each map pin based on current subdivision settings
            foreach (var mapPin in mapPins)
            {
                if (mapPin.BeaconRailroad?.Subdivision != null && mapPin.Addresses.Any())
                {
                    var primaryAddressID = mapPin.Addresses.First().AddressID;
                    mapPin.IsLocal = LocalTrainEvaluator.IsLocalTrain(primaryAddressID, mapPin.BeaconRailroad.Subdivision);
                }
            }

            // Get latest from MapPinHistory table. A map pin still at a beacon is not necessarily its last train:
            // pins live for 12 hours, so a train parked at a beacon would otherwise hide every train that passed
            // it later and has since moved on. The history entry is used whenever it is newer.
            var historyLatest = await _mapPinHistoryService.GetLatestPerBeaconAsync();

            var currentPinUpdates = mapPins
                .GroupBy(mp => $"{mp.BeaconID}|{mp.SubdivisionId}")
                .ToDictionary(g => g.Key, g => g.Max(mp => mp.LastUpdate));

            var historyMapPins = historyLatest
                .Where(h => !currentPinUpdates.TryGetValue($"{h.BeaconID}|{h.SubdivisionId}", out var pinUpdate)
                    || h.LastUpdate > pinUpdate)
                .Select(h => new MapPin
                {
                    BeaconID = h.BeaconID,
                    SubdivisionId = h.SubdivisionId,
                    CreatedRailroadID = h.CreatedRailroadID,
                    Direction = h.Direction,
                    LastUpdate = h.LastUpdate,
                    BeaconRailroad = h.BeaconRailroad,
                    IsLocal = h.IsLocal
                })
                .ToList();

            // Drop the current pins that a newer history entry replaces, so each beacon reports one last train.
            var supersededKeys = historyMapPins.Select(h => $"{h.BeaconID}|{h.SubdivisionId}").ToHashSet();

            // Concatenate and sort by Direction (northbound, southbound, etc.)
            var allPins = mapPins
                .Where(mp => !supersededKeys.Contains($"{mp.BeaconID}|{mp.SubdivisionId}"))
                .Concat(historyMapPins);

            // Nulls last, then alphabetically
            var sortedPins = allPins.OrderBy(mp => mp.Direction == null ? 1 : 0)
                                   .ThenBy(mp => mp.Direction ?? "");

            return sortedPins;
        }

        public async Task<MapPin?> GetMapPinByIdAsync(int addressID)
        {
            return await _mapPinRepository.GetByAddressIdAsync(addressID);
        }

        public async Task UpsertMapPin(Telemetry telemetry)
        {
            // Get the processor for this telemetry source
            if (!_processorMap.TryGetValue(telemetry.Source, out var processor))
            {
                throw new InvalidOperationException($"No processor registered for telemetry source '{telemetry.Source}'.");
            }

            // Run source-specific matching and validation
            var processorResult = await processor.ProcessAsync(telemetry);

            // If processor recommends discard, mark telemetry as discarded and exit
            if (processorResult.DiscardReason != null)
            {
                await DiscardTelemetryAsync(telemetry, processorResult.DiscardReason);
                return;
            }

            var isSecondTrain = processorResult.SeedTelemetry != null;

            if (processorResult.SeedTelemetry != null)
            {
                // A second train sharing the address is confirmed. Start its map pin at the earlier
                // reading, then move it here as an ordinary update so it gets a direction.
                var secondTrainMapPin = await CreateSecondTrainMapPinAsync(processorResult.SeedTelemetry);
                AddHotOrEotAddressIfMissing(secondTrainMapPin, telemetry);

                processorResult = new Web.Server.Services.Processors.MapPinProcessingResult
                {
                    MapPin = secondTrainMapPin,
                    IsNewMapPin = false
                };
            }

            MapPin? mapPin = null;
            bool isNewMapPin = processorResult.IsNewMapPin;

            if (processorResult.IsNewMapPin)
            {
                // Create new map pin
                // Note: A new map pin will never have a direction as it can't be calculated without a previous map pin.
                mapPin = await this.CreateMapPin(telemetry);
            }
            else
            {
                // Existing map pin found; validate before update
                var existingMapPin = processorResult.MapPin!;

                var discardDecision = await ShouldDiscardMapPin(telemetry, existingMapPin);
                if (discardDecision.Status == MapPinDiscardStatus.Discard)
                {
                    if (!telemetry.Discarded)
                    {
                        await DiscardTelemetryAsync(telemetry, discardDecision.Reason ?? "Map pin discarded.");
                    }
                    return;
                }

                mapPin = await UpdateMapPin(telemetry, existingMapPin);
            }

            if (mapPin == null)
            {
                await DiscardTelemetryAsync(telemetry, "Failed to create or update map pin.");
                return;
            }

            var upsertedMapPin = await _mapPinRepository.UpsertAsync(mapPin, telemetry.LastUpdate);

            if (isSecondTrain)
            {
                AddNote(telemetry, Processors.HotEotMapPinProcessor.SECOND_TRAIN_NOTE);
            }

            upsertedMapPin = await MergeSameTrainPinsAsync(upsertedMapPin, telemetry);

            await UpdateTrackedPinLocationsAsync(upsertedMapPin);

            // Rules compare a train's readings by map pin, since an address ID can be shared.
            telemetry.MapPinID = upsertedMapPin.ID;

            if (telemetry.Note != null)
            {
                await _telemetryRepository.UpdateAsync(telemetry);
            }
            else
            {
                await _telemetryRepository.SetMapPinAsync(telemetry.ID, upsertedMapPin.ID);
            }

            // Save or update history record
            // - For new map pins: creates a new history record
            // - For existing map pins: updates a recent history record with new addresses (if within 5 min)
            await _mapPinHistoryService.CreateOrUpdateHistoryFromMapPin(upsertedMapPin, isNewMapPin);

            var mapPinDTO = _mapper.Map<MapPinDTO>(upsertedMapPin);
            var viewerMapPinDto = CreateViewerMapPinDto(mapPinDTO);

            var clients = _hubContext.Clients;
            var supportGroup = clients?.Group(NotificationHub.SupportUsersGroup);
            if (supportGroup != null)
            {
                await supportGroup.SendCoreAsync(NotificationMethods.MapPinUpdate, [mapPinDTO], default);
            }

            var viewerGroup = clients?.Group(NotificationHub.ViewerUsersGroup);
            if (viewerGroup != null)
            {
                await viewerGroup.SendCoreAsync(NotificationMethods.MapPinUpdate, [viewerMapPinDto], default);
            }
        }

        /// <summary>
        /// Moves the saved location of every user's tracked pin on this map pin to where the map pin is
        /// now, and tells each user's open pages. The map places a tracked train at its saved location
        /// when the map pin is too old to be loaded, so the location must follow the train even when no
        /// page is open to see it move.
        /// </summary>
        private async Task UpdateTrackedPinLocationsAsync(MapPin mapPin)
        {
            var moved = await _userTrackedPinRepository.UpdateLocationByMapPinIdAsync(mapPin.ID, mapPin.BeaconID, mapPin.SubdivisionId)
                ?? [];

            await NotifyTrackedPinsAsync(moved, mapPin);
        }

        /// <summary>
        /// Sends each tracked pin's current values to the user it belongs to.
        /// </summary>
        private async Task NotifyTrackedPinsAsync(IEnumerable<UserTrackedPin>? trackedPins, MapPin mapPin)
        {
            var clients = _hubContext.Clients;
            if (clients == null)
            {
                return;
            }

            foreach (var trackedPin in trackedPins ?? [])
            {
                var userGroup = clients.Group(NotificationHub.GetUserGroup(trackedPin.UserId));
                if (userGroup != null)
                {
                    var dto = _mapper.Map<UserTrackedPinDTO>(trackedPin);
                    dto.MapPinLastUpdate = mapPin.LastUpdate;
                    await userGroup.SendCoreAsync(NotificationMethods.TrackedPinUpdated, [dto], default);
                }
            }
        }

        private async Task<MapPin?> GetExistingHotOrEotMapPinAsync(Telemetry telemetry)
        {
            // Address match is only for HOT/EOT addresses (DpuTrainID == null).
            return await _mapPinRepository.GetByAddressIdAsync(telemetry.AddressID);
        }

        private void AddHotOrEotAddressIfMissing(MapPin existingMapPinToUpdate, Telemetry telemetry)
        {
            var sourceAlreadyPresent = existingMapPinToUpdate.Addresses.Any(a =>
                a.AddressID == telemetry.AddressID &&
                a.DpuTrainID == null &&
                a.Source == telemetry.Source);

            if (!sourceAlreadyPresent)
            {
                // Address matches existing map pin, but this HOT/EOT source is new.
                existingMapPinToUpdate.Addresses.Add(CreateAddress(telemetry));
            }
        }

        private void AddDpuAddressIfMissing(MapPin existingMapPinToUpdate, Telemetry telemetry)
        {
            var dpuAddressAlreadyPresent = existingMapPinToUpdate.Addresses.Any(a =>
                a.AddressID == telemetry.AddressID &&
                a.DpuTrainID == telemetry.TrainID &&
                a.Source == telemetry.Source);

            if (!dpuAddressAlreadyPresent)
            {
                existingMapPinToUpdate.Addresses.Add(CreateAddress(telemetry));
            }
        }

        /// <summary>
        /// The HOT, EOT, and DPUs of one train can start separate map pins, because a DPU reports no
        /// HOT or EOT address. Merges the other pins of the just-upserted map pin's train into it.
        /// </summary>
        private async Task<MapPin> MergeSameTrainPinsAsync(MapPin upsertedMapPin, Telemetry telemetry)
        {
            return upsertedMapPin.BeaconRailroad?.MultipleTracks switch
            {
                false => await MergeSingleTrackDuplicatesAsync(upsertedMapPin, telemetry),
                true => await MergeMovementMatchAsync(upsertedMapPin, telemetry),
                null => upsertedMapPin
            };
        }

        /// <summary>
        /// At a single-track beacon, other map pins updated there in the last TIME_THRESHOLD_MINUTES that
        /// can belong to the same train (see <see cref="CanBeSameTrain"/>) are merged into the
        /// just-upserted one. Pins of another train, such as one in a meet at the beacon, are kept separate.
        /// </summary>
        private async Task<MapPin> MergeSingleTrackDuplicatesAsync(MapPin upsertedMapPin, Telemetry telemetry)
        {
            var allPinsAtBeacon = await _mapPinRepository.GetAllByBeaconAsync(upsertedMapPin.BeaconID, upsertedMapPin.SubdivisionId, TIME_THRESHOLD_MINUTES)
                ?? [];

            var merged = false;

            foreach (var duplicate in allPinsAtBeacon.Where(mp => mp.ID != upsertedMapPin.ID).ToList())
            {
                // Two trains can be at a single-track beacon at once, such as at a meet. Keep a pin
                // that belongs to another train separate.
                if (!CanBeSameTrain(upsertedMapPin, duplicate) ||
                    MapPinMovementMatcher.AreOppositeDirections(upsertedMapPin.Direction, duplicate.Direction))
                {
                    _logger.LogInformation(
                        "Map pin {DuplicateID} at beacon {BeaconID} was not merged into map pin {MapPinID} because they belong to different trains.",
                        duplicate.ID, upsertedMapPin.BeaconID, upsertedMapPin.ID);
                    continue;
                }

                await MergeIntoAsync(upsertedMapPin, duplicate, telemetry, MapPinMergeKind.SingleTrack, []);
                merged = true;
            }

            return merged
                ? await _mapPinRepository.UpsertAsync(upsertedMapPin, telemetry.LastUpdate)
                : upsertedMapPin;
        }

        /// <summary>
        /// At a multiple-track beacon, merges the one map pin that moved here together with the
        /// just-upserted one, if there is one. A failure to look for it never loses the reading.
        /// </summary>
        private async Task<MapPin> MergeMovementMatchAsync(MapPin upsertedMapPin, Telemetry telemetry)
        {
            MapPinMovementMatch? match;
            try
            {
                match = await _mapPinMergeService.FindMovementMatchAsync(upsertedMapPin, telemetry);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not look for a map pin to merge into map pin {MapPinID}.", upsertedMapPin.ID);
                return upsertedMapPin;
            }

            if (match == null)
            {
                return upsertedMapPin;
            }

            await MergeIntoAsync(upsertedMapPin, match.MapPin, telemetry, MapPinMergeKind.Movement, match.Evidence);

            return await _mapPinRepository.UpsertAsync(upsertedMapPin, telemetry.LastUpdate);
        }

        /// <summary>
        /// Merges the duplicate map pin into the surviving one and deletes it. Its addresses, telemetry and
        /// tracked pins move to the surviving pin, which also takes its direction and share code if it has none.
        /// The merge is recorded, and noted on the telemetry that caused it. The caller saves the surviving pin.
        /// </summary>
        private async Task MergeIntoAsync(
            MapPin survivor, MapPin duplicate, Telemetry telemetry, string kind, IReadOnlyList<MapPinMergeEvidenceDTO> evidence)
        {
            // Taken first, while each pin still has only its own addresses.
            var merge = MapPinMergeService.CreateRecord(survivor, duplicate, telemetry, kind, evidence);
            var note = MapPinMergeService.DescribeMerge(duplicate, kind, evidence, survivor.Direction);

            survivor.Addresses ??= [];

            foreach (var address in (duplicate.Addresses ?? []).ToList())
            {
                var sameAddress = survivor.Addresses.FirstOrDefault(a =>
                    a.AddressID == address.AddressID &&
                    a.Source == address.Source &&
                    a.DpuTrainID == address.DpuTrainID);

                if (sameAddress == null)
                {
                    survivor.Addresses.Add(address);
                }
                else if (address.LastUpdate > sameAddress.LastUpdate)
                {
                    sameAddress.LastUpdate = address.LastUpdate;
                }
            }

            // Inherit direction from the duplicate if the merged pin has none.
            if (survivor.Direction == null && duplicate.Direction != null)
            {
                survivor.Direction = duplicate.Direction;
            }

            if (string.IsNullOrWhiteSpace(survivor.ShareCode) && !string.IsNullOrWhiteSpace(duplicate.ShareCode))
            {
                survivor.ShareCode = duplicate.ShareCode;
            }

            // Keep the duplicate's readings with the merged pin so its rule history stays continuous.
            await _telemetryRepository.ReassignMapPinAsync(duplicate.ID, survivor.ID);

            // Delete the duplicate's history so it doesn't create a stale orphan record.
            await _mapPinHistoryService.DeleteHistoryByOriginalMapPinIdAsync(duplicate.ID);

            // Migrate all tracked records from the duplicate to the final merged pin before deleting it.
            await _userTrackedPinRepository.UpdateMapPinIdAsync(duplicate.ID, survivor.ID);

            var wasDeleted = await _mapPinRepository.DeleteAsync(duplicate.ID);
            if (wasDeleted)
            {
                await NotifyMapPinRemovedAsync(duplicate.ID);
                await NotifyTrackedPinsAsync(await _userTrackedPinRepository.GetByMapPinIdAsync(survivor.ID), survivor);
            }
            else
            {
                _logger.LogWarning($"Failed to delete duplicate map pin {duplicate.ID}; skipping removal notifications.");
            }

            AddNote(telemetry, note);

            try
            {
                await _mapPinMergeService.RecordAsync(merge);
            }
            catch (Exception ex)
            {
                // The pins are merged either way, so the reading must still be finished.
                _logger.LogError(ex, "Map pin {DuplicateID} was merged into {MapPinID}, but the merge could not be recorded.", duplicate.ID, survivor.ID);
            }
        }

        private static void AddNote(Telemetry telemetry, string note)
        {
            telemetry.Note = string.IsNullOrWhiteSpace(telemetry.Note) ? note : $"{telemetry.Note}. {note}";
        }

        /// <summary>
        /// Whether two map pins can belong to one train. A train's HOT and EOT report the same address
        /// ID, and its DPUs report the same DPU train ID. When both pins have HOT or EOT addresses and
        /// the IDs differ, or both have DPUs and the train IDs differ, they are different trains.
        /// </summary>
        public static bool CanBeSameTrain(MapPin first, MapPin second)
        {
            return IdsAgree(GetHotEotAddressIds(first), GetHotEotAddressIds(second))
                && IdsAgree(GetDpuTrainIds(first), GetDpuTrainIds(second));

            static bool IdsAgree(HashSet<int> first, HashSet<int> second) =>
                first.Count == 0 || second.Count == 0 || first.SetEquals(second);
        }

        private static HashSet<int> GetHotEotAddressIds(MapPin mapPin) =>
            (mapPin.Addresses ?? [])
                .Where(a => a.Source == SourceEnum.HOT || a.Source == SourceEnum.EOT)
                .Select(a => a.AddressID)
                .ToHashSet();

        private static HashSet<int> GetDpuTrainIds(MapPin mapPin) =>
            (mapPin.Addresses ?? [])
                .Where(a => a.Source == SourceEnum.DPU && a.DpuTrainID.HasValue)
                .Select(a => a.DpuTrainID!.Value)
                .ToHashSet();

        /// <summary>
        /// Creates an Address object from telemetry data.
        /// </summary>
        private Address CreateAddress(Telemetry telemetry)
        {
            return new Address
            {
                AddressID = telemetry.AddressID,
                DpuTrainID = telemetry.TrainID,
                Source = telemetry.Source,
                CreatedAt = telemetry.LastUpdate,
                LastUpdate = telemetry.LastUpdate
            };
        }

        private static MapPinDTO CreateViewerMapPinDto(MapPinDTO source)
        {
            return new MapPinDTO
            {
                ID = source.ID,
                BeaconID = source.BeaconID,
                ShareCode = source.ShareCode,
                BeaconName = source.BeaconName,
                CreatedAt = source.CreatedAt,
                LastUpdate = source.LastUpdate,
                Direction = source.Direction,
                Latitude = source.Latitude,
                Longitude = source.Longitude,
                Milepost = source.Milepost,
                Moving = source.Moving,
                IsLocal = source.IsLocal,
                Railroad = source.Railroad,
                Subdivision = source.Subdivision,
                SubdivisionID = source.SubdivisionID,
                Addresses = null,
                HasDpu = source.HasDpu,
                AddressSourceTypes = source.AddressSourceTypes,
                ActiveSourceType = source.ActiveSourceType
            };
        }

        /// <summary>
        /// Discards telemetry with a specific reason and updates the repository.
        /// </summary>
        private async Task DiscardTelemetryAsync(Telemetry telemetry, string reason)
        {
            telemetry.DiscardReason = reason;
            telemetry.Discarded = true;
            await _telemetryRepository.UpdateAsync(telemetry);
        }

        private async Task<MapPin?> GetDpuMapPinByTrainIdAsync(int trainID)
        {
            // Get an existing map pin with the same DPU train ID within the DPU time threshold,
            // even if it's a different beacon. SoftDPU uses a 1 hour time threshold for the movements window.
            return await _mapPinRepository.GetByTrainIdAsync(trainID, TIME_THRESHOLD_DPU_TRAIN_ONLY_MINUTES);
        }

        private async Task<MapPin?> GetDpuMapPinByAddressAndTrainIdAsync(int addressID, int trainID)
        {
            // Prefer an exact DPU address+train match within the DPU time threshold before falling back
            // to the broader train-only lookup.
            return await _mapPinRepository.GetByAddressAndTrainIdAsync(addressID, trainID, TIME_THRESHOLD_DPU_EXACT_MINUTES);
        }

        private async Task<DpuMatchResult> ResolveDpuMatchAsync(Telemetry telemetry)
        {
            if (!telemetry.TrainID.HasValue)
            {
                return new DpuMatchResult
                {
                    Status = DpuMatchStatus.Discarded,
                    DiscardReason = "DPU Missing TrainID"
                };
            }

            var exactMatchedMapPin = await GetDpuMapPinByAddressAndTrainIdAsync(telemetry.AddressID, telemetry.TrainID.Value);
            if (exactMatchedMapPin != null)
            {
                // Exact match on AddressID + TrainID confirms the same physical DPU device - no speed
                // or railroad validation is needed. Ambiguity about CN train-ID reuse only arises on
                // the train-only path (different AddressID, same TrainID). Post-match ShouldDiscardMapPin
                // still validates the movement via the full rule engine.
                return new DpuMatchResult
                {
                    Status = DpuMatchStatus.Matched,
                    MatchedMapPin = exactMatchedMapPin
                };
            }

            var matchedMapPin = await GetDpuMapPinByTrainIdAsync(telemetry.TrainID.Value);
            if (matchedMapPin == null)
            {
                return new DpuMatchResult
                {
                    Status = DpuMatchStatus.NoMatch
                };
            }

            var validation = await ValidateMatchedDpuMapPinAsync(telemetry, matchedMapPin);
            if (validation.Status == DpuMatchStatus.Matched)
            {
                return new DpuMatchResult
                {
                    Status = DpuMatchStatus.Matched,
                    MatchedMapPin = matchedMapPin
                };
            }

            return validation;
        }

        /// <summary>
        /// Validates that a DPU map pin matched by train ID is still a valid candidate for the incoming telemetry.
        /// Returns an explicit match result status.
        /// </summary>
        private Task<DpuMatchResult> ValidateMatchedDpuMapPinAsync(Telemetry telemetry, MapPin existingMapPinByDpuTrainID)
        {
            // Existing map pin found matching DPU train ID.

            // Train-only fallback can over-merge when train IDs are reused at the same beacon hours later.
            // If this is same-beacon and the existing pin is stale, treat as no-match and start a new logical pin.
            if (telemetry.BeaconID == existingMapPinByDpuTrainID.BeaconID)
            {
                var age = telemetry.CreatedAt - existingMapPinByDpuTrainID.LastUpdate;
                if (age.TotalMinutes > TIME_THRESHOLD_DPU_SAME_BEACON_TRAIN_ONLY_MAX_AGE_MINUTES)
                {
                    return Task.FromResult(new DpuMatchResult
                    {
                        Status = DpuMatchStatus.NoMatch
                    });
                }
            }

            var notTheSameBeacon = !telemetry.Beacon.EnabledBeaconRailroads
                .Any(br =>
                      br.BeaconID == existingMapPinByDpuTrainID.BeaconID &&
                      br.Subdivision.DpuCapable);

            if (notTheSameBeacon)
            {
                // Existing map pin is from different beacon, potentially a different railroad.

                var notTheSameRailroad = !telemetry.Beacon.EnabledBeaconRailroads
                    .Any(br =>
                        br.Subdivision.RailroadID == existingMapPinByDpuTrainID.BeaconRailroad.Subdivision.RailroadID &&
                        br.Subdivision.DpuCapable);

                if (notTheSameRailroad)
                {
                    // No matching railroad found between existing map pin and telemetry.
                    // This is a different railroad's DPU train ID.
                    return Task.FromResult(new DpuMatchResult
                    {
                        Status = DpuMatchStatus.Discarded,
                        DiscardReason = "DPU Invalid Railroad"
                    });
                }

                // Different beacon, same railroad.

                // Apply speed sanity test to make sure the same train ID isn't being used twice
                // on the same railroad on the same day (This DOES happen on CN!)

                // Prefer the DPU-capable row on the SAME subdivision as the existing pin, then fall
                // back to same-railroad. A beacon at a junction has several rows on one railroad, and
                // matching on railroad alone would take a milepost from the wrong subdivision
                // (see issue #80).
                var toBeaconRailroad = telemetry.Beacon.EnabledBeaconRailroads
                    .FirstOrDefault(br => br.SubdivisionID == existingMapPinByDpuTrainID.BeaconRailroad.SubdivisionID && br.Subdivision.DpuCapable)
                    ?? telemetry.Beacon.EnabledBeaconRailroads
                        .FirstOrDefault(br => br.Subdivision.RailroadID == existingMapPinByDpuTrainID.BeaconRailroad.Subdivision.RailroadID && br.Subdivision.DpuCapable);

                if (toBeaconRailroad == null)
                {
                    // The guard above uses a different predicate than this lookup, so a row can pass
                    // there and still not resolve here. Treat as a different train rather than throwing.
                    return Task.FromResult(new DpuMatchResult
                    {
                        Status = DpuMatchStatus.NoMatch
                    });
                }

                var reachable = TrainSpeedSanityMath.IsReachable(
                    existingMapPinByDpuTrainID.BeaconRailroad,
                    existingMapPinByDpuTrainID.LastUpdate,
                    toBeaconRailroad,
                    telemetry.CreatedAt,
                    SPEED_THRESHOLD_MPH);

                if (!reachable)
                {
                    // The existing map pin and telemetry are too far apart given the time difference, indicating that the
                    // same train ID is being used for different trains on the same railroad.

                    // Treat as no-match so a new map pin can be created.
                    return Task.FromResult(new DpuMatchResult
                    {
                        Status = DpuMatchStatus.NoMatch
                    });
                }
            }

            // Existing map pin is from same railroad as the telemetry.
            return Task.FromResult(new DpuMatchResult
            {
                Status = DpuMatchStatus.Matched
            });
        }

        /// <summary>
        /// Creates and saves the map pin for a confirmed second train sharing an address ID, at the
        /// pending reading that first suggested it. That reading is restored from discarded, noted as
        /// a second train, and attached to the new pin.
        /// </summary>
        private async Task<MapPin> CreateSecondTrainMapPinAsync(Telemetry seedTelemetry)
        {
            var mapPin = await CreateMapPin(seedTelemetry);
            var beaconRailroad = mapPin.BeaconRailroad;

            var upsertedMapPin = await _mapPinRepository.UpsertAsync(mapPin, seedTelemetry.LastUpdate);

            // Inserting clears the navigation property; the following update needs it.
            upsertedMapPin.BeaconRailroad ??= beaconRailroad;

            await _mapPinHistoryService.CreateOrUpdateHistoryFromMapPin(upsertedMapPin, true);

            seedTelemetry.Discarded = false;
            seedTelemetry.DiscardReason = null;
            AddNote(seedTelemetry, Processors.HotEotMapPinProcessor.SECOND_TRAIN_NOTE);
            seedTelemetry.MapPinID = upsertedMapPin.ID;
            await _telemetryRepository.UpdateAsync(seedTelemetry);

            return upsertedMapPin;
        }

        /// <summary>
        /// Creates a new map pin.
        /// - Direction cannot be determined without a previous map pin.
        /// - CreatedRailroadID is set once at creation and never updated.
        /// </summary>
        private async Task<MapPin> CreateMapPin(Telemetry telemetry)
        {
            var mapPin = _mapper.Map<MapPin>(telemetry);

            mapPin.Addresses =
            [
                new Address {
                    AddressID = telemetry.AddressID,
                    DpuTrainID = telemetry.TrainID,
                    Source = telemetry.Source,
                    CreatedAt = telemetry.LastUpdate,
                    LastUpdate = telemetry.LastUpdate
                }
            ];

            var singleRailroadBeacon = telemetry.Beacon.EnabledBeaconRailroads.Count == 1;

            var beaconRailroad = telemetry.Beacon.EnabledBeaconRailroads.First();

            if (singleRailroadBeacon)
            {
                mapPin.BeaconRailroad = beaconRailroad;
                mapPin.BeaconID = beaconRailroad.BeaconID;
                mapPin.SubdivisionId = beaconRailroad.Subdivision.ID;
                mapPin.CreatedRailroadID = beaconRailroad.Subdivision.RailroadID;
                mapPin.IsLocal = LocalTrainEvaluator.IsLocalTrain(telemetry.AddressID, beaconRailroad.Subdivision);
            }
            else
            {
                // Railroad cannot be determined without a previous map pin.

                // HACK: Use the first beacon railroad with no direction as a temporary solution.

                mapPin.BeaconRailroad = beaconRailroad;
                mapPin.BeaconID = beaconRailroad.BeaconID;
                mapPin.SubdivisionId = beaconRailroad.Subdivision.ID;
                mapPin.CreatedRailroadID = beaconRailroad.Subdivision.RailroadID;
                mapPin.IsLocal = LocalTrainEvaluator.IsLocalTrain(telemetry.AddressID, beaconRailroad.Subdivision);
            }

            if (telemetry.Moving.HasValue)
            {
                mapPin.Moving = telemetry.Moving;
            }

            await this.UpdateBeaconTimestamp(beaconRailroad);

            return mapPin;
        }

        /// <summary>
        /// If a train has been at the same beacon for longer than the configured threshold,
        /// its direction should be removed (set to null).
        /// </summary>
        private async Task ResetStationaryTrainDirection(MapPin mapPin)
        {
            var currentMapPinHistory = await _mapPinHistoryService.GetHistoryByOriginalMapPinIdAsync(mapPin.ID);

            if (currentMapPinHistory == null) return;

            var timeSinceCreated = _timeProvider.UtcNow - currentMapPinHistory.CreatedAt;

            if (timeSinceCreated.TotalHours >= _stationaryDirectionNullThresholdHours)
            {
                mapPin.Direction = null;
            }
        }

        /// <summary>
        /// Resolves which of the telemetry beacon's beacon railroads the train has arrived on ("to"),
        /// given the map pin's current position ("from").
        ///
        /// Prefers the subdivision the pin is already on, because a train normally stays on its
        /// subdivision and a beacon at a junction has several rows on the SAME railroad. Matching on
        /// railroad alone would pick an arbitrary one of those and yield a milepost from the wrong
        /// subdivision (see issue #80). Falls back to same-railroad, then to trackage rights.
        /// </summary>
        private async Task<BeaconRailroad?> ResolveToBeaconRailroad(Telemetry telemetry, MapPin existingMapPinToUpdate)
        {
            if (telemetry.Beacon.EnabledBeaconRailroads.Count() == 1)
            {
                return telemetry.Beacon.EnabledBeaconRailroads.First();
            }

            // The existing map pin has a known beacon railroad ("from" beacon). Use its subdivision
            // first, then its railroad, to pick the matching "to" beacon railroad.
            var fromSubdivisionId = existingMapPinToUpdate.SubdivisionId;
            var fromRailroadId = existingMapPinToUpdate.BeaconRailroad?.Subdivision?.RailroadID;

            var toBeaconRailroad = telemetry.Beacon.EnabledBeaconRailroads
                .FirstOrDefault(br => br.SubdivisionID == fromSubdivisionId);

            if (toBeaconRailroad == null && fromRailroadId != null)
            {
                toBeaconRailroad = telemetry.Beacon.EnabledBeaconRailroads
                    .FirstOrDefault(br => br.Subdivision.RailroadID == fromRailroadId);
            }

            if (toBeaconRailroad == null)
            {
                // Check trackage rights rules before discarding due to missing beacon railroad.

                var trackageRights = await _trackageRightRepository.GetByFromSubdivisionAsync(fromSubdivisionId);

                if (trackageRights != null)
                {
                    var hasRights = trackageRights.Where(tr => telemetry.Beacon.EnabledBeaconRailroads.Any(br => br.SubdivisionID == tr.ToSubdivisionID)).FirstOrDefault();

                    if (hasRights != null)
                    {
                        toBeaconRailroad = telemetry.Beacon.EnabledBeaconRailroads
                            .Where(br => br.Subdivision.ID == hasRights.ToSubdivisionID)
                            .FirstOrDefault();
                    }
                }
            }

            return toBeaconRailroad;
        }

        private async Task<MapPinDiscardDecision> ShouldDiscardMapPin(Telemetry telemetry, MapPin existingMapPinToUpdate)
        {
            var toBeaconRailroad = await ResolveToBeaconRailroad(telemetry, existingMapPinToUpdate);

            if (toBeaconRailroad == null)
            {
                return new MapPinDiscardDecision
                {
                    Status = MapPinDiscardStatus.Discard,
                    Reason = $"To beacon railroad not found for map pin ID {existingMapPinToUpdate.ID}. Telemetry BeaconID: {telemetry.BeaconID}, SubdivisionID: {existingMapPinToUpdate.SubdivisionId}"
                };
            }

            // Update the timestamp for discarding rules that rely on the time between beacons.
            toBeaconRailroad.LastUpdate = _timeProvider.UtcNow;

            var fromBeaconRailroad = await _beaconRailroadService.GetByIdAsync(existingMapPinToUpdate.BeaconID, existingMapPinToUpdate.SubdivisionId);

            if (fromBeaconRailroad == null)
            {
                return new MapPinDiscardDecision
                {
                    Status = MapPinDiscardStatus.Discard,
                    Reason = $"From beacon railroad not found for map pin ID {existingMapPinToUpdate.ID}. MapPin BeaconID: {existingMapPinToUpdate.BeaconID}, SubdivisionID: {existingMapPinToUpdate.SubdivisionId}"
                };
            }

            var differentBeacon = toBeaconRailroad.BeaconID != fromBeaconRailroad.BeaconID;

            if (differentBeacon)
            {
                // Ping pong telemetry rules.

                var context = new TelemetryRuleContext
                {
                    Telemetry = telemetry,
                    RailroadId = toBeaconRailroad.Subdivision.RailroadID,
                    ToBeaconRailroad = toBeaconRailroad,
                    FromBeaconRailroad = fromBeaconRailroad,
                    MapPinId = existingMapPinToUpdate.ID
                };

                var telemetryRuleResult = await _telemetryRuleEngine.ShouldDiscardAsync(context);

                if (telemetryRuleResult.ShouldDiscard)
                {
                    // Rule failed
                    telemetry.DiscardReason = telemetryRuleResult.Reason;
                    telemetry.Discarded = true;

                    await _telemetryRepository.UpdateAsync(telemetry);

                    return new MapPinDiscardDecision
                    {
                        Status = MapPinDiscardStatus.Discard,
                        Reason = telemetryRuleResult.Reason
                    };
                }

                // Train speed sanity check and trackage right rules.

                var ruleContext = new MapPinRuleContext
                {
                    FromBeaconRailroad = fromBeaconRailroad,
                    ToBeaconRailroad = toBeaconRailroad,
                    CreatedRailroadID = existingMapPinToUpdate.CreatedRailroadID!.Value,
                };

                var mapPinRuleResult = await _mapPinRuleEngine.ShouldDiscardAsync(ruleContext);

                if (mapPinRuleResult.ShouldDiscard)
                {
                    // Rule failed
                    telemetry.DiscardReason = mapPinRuleResult.Reason;
                    telemetry.Discarded = true;

                    await _telemetryRepository.UpdateAsync(telemetry);

                    return new MapPinDiscardDecision
                    {
                        Status = MapPinDiscardStatus.Discard,
                        Reason = mapPinRuleResult.Reason
                    };
                }
            }

            return new MapPinDiscardDecision
            {
                Status = MapPinDiscardStatus.Keep
            };
        }

        private async Task<MapPin?> UpdateMapPin(Telemetry telemetry, MapPin existingMapPinToUpdate)
        {
            var toBeaconRailroad = await ResolveToBeaconRailroad(telemetry, existingMapPinToUpdate);

            if (toBeaconRailroad == null)
            {
                _logger.LogError($"To beacon railroad not found for map pin ID {existingMapPinToUpdate.ID}. Telemetry BeaconID: {telemetry.BeaconID}, MapPin SubdivisionID: {existingMapPinToUpdate.SubdivisionId}");

                return null;
            }

            var differentBeacon = telemetry.BeaconID != existingMapPinToUpdate.BeaconID;

            // Clone existing map pin to modify.
            var newMapPin = existingMapPinToUpdate.Clone();

            if (differentBeacon)
            {
                // Direction can be calculated since the beacon changed.

                var fromBeaconRailroad = await _beaconRailroadService.GetByIdAsync(existingMapPinToUpdate.BeaconID, existingMapPinToUpdate.SubdivisionId);

                if (fromBeaconRailroad == null)
                {
                    _logger.LogError($"From beacon railroad not found for map pin ID {existingMapPinToUpdate.ID}. MapPin BeaconID: {existingMapPinToUpdate.BeaconID}, SubdivisionID: {existingMapPinToUpdate.SubdivisionId}");

                    return null;
                }

                newMapPin.Direction = CalculateDirection(fromBeaconRailroad, toBeaconRailroad);
                newMapPin.SubdivisionId = toBeaconRailroad.Subdivision.ID;

                // Don't assume previous beacon's moving status.
                newMapPin.Moving = null;
            }
            else
            {
                // Beacon has not changed.

                // Check if the map pin has been stationary for configured threshold.

                await ResetStationaryTrainDirection(newMapPin);
            }

            newMapPin.BeaconRailroad = toBeaconRailroad;
            newMapPin.BeaconID = telemetry.BeaconID;

            // Update IsLocal flag based on new subdivision
            newMapPin.IsLocal = LocalTrainEvaluator.IsLocalTrain(telemetry.AddressID, toBeaconRailroad.Subdivision);
            newMapPin.Moving = CalculateMotion(existingMapPinToUpdate, telemetry);

            await this.UpdateBeaconTimestamp(toBeaconRailroad);

            return newMapPin;
        }

        private static string CalculateDirection(BeaconRailroad fromBeaconRailroad, BeaconRailroad toBeaconRailroad)
        {
            var fromGeoCoordinate = new GeoCoordinate(fromBeaconRailroad.Latitude, fromBeaconRailroad.Longitude);
            var toGeoCoordinate = new GeoCoordinate(toBeaconRailroad.Latitude, toBeaconRailroad.Longitude);

            var constrainedDirection = DirectionService.GetDirection(fromGeoCoordinate, toGeoCoordinate, toBeaconRailroad.Direction);

            if (!string.IsNullOrWhiteSpace(constrainedDirection))
            {
                return constrainedDirection;
            }

            // Fallback to unrestricted geometry so direction is still populated when beacon direction
            // constraints are missing/misaligned for an otherwise valid move.
            return DirectionService.GetDirection(fromGeoCoordinate, toGeoCoordinate, Direction.All);
        }

        private static bool? CalculateMotion(MapPin existingMapPin, Telemetry telemetry)
        {
            var sameBeacon = existingMapPin.BeaconID == telemetry.BeaconID;
            var sourceContainsNoMovementInfo = (telemetry.Source == SourceEnum.HOT) || (telemetry.Source == SourceEnum.DPU && telemetry.BrakePipePressure == null);

            if (sameBeacon && sourceContainsNoMovementInfo)
            {
                return existingMapPin.Moving;
            }

            var minimumBrakePSI = 82;

            if (telemetry.Source == SourceEnum.DPU && telemetry.BrakePipePressure.HasValue)
            {
                return telemetry.BrakePipePressure.Value >= minimumBrakePSI;
            }

            if (telemetry.Source == SourceEnum.EOT && telemetry.Moving.HasValue)
            {
                return telemetry.Moving.Value;
            }

            // No brake pipe pressure, no movement status, or moving status is unknown HOT - default to null (unknown).
            return null;
        }

        /// <summary>
        /// Records that the physical beacon is transmitting, for beacon health calculations.
        ///
        /// Detecting a train proves the radio is alive for every subdivision through the location,
        /// so all of the beacon's rows are stamped. A junction beacon carries one row per
        /// subdivision, and stamping only the detected one would let the others report offline
        /// while the radio is transmitting.
        /// </summary>
        private async Task UpdateBeaconTimestamp(BeaconRailroad beaconRailroad)
        {
            var timestampUtc = _timeProvider.UtcNow;
            beaconRailroad.LastUpdate = timestampUtc;
            await _beaconRailroadService.TouchBeaconHealthAsync(beaconRailroad.BeaconID, timestampUtc);
        }
    }
}
