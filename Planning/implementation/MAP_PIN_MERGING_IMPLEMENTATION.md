# Map Pin Merging Implementation

## Overview
A train can start more than one map pin. Its HOT and EOT report the same address ID, so the HOT/EOT processor keeps them on one pin by address. A DPU reports a DPU train ID instead, so a train's DPUs start a pin of their own. `MapPinService.MergeSameTrainPinsAsync` joins those pins into one, by a different rule at single-track and multiple-track beacons.

## Single-Track Beacons
- `MergeSingleTrackDuplicatesAsync` runs after each map pin upsert if the pin's beacon railroad has `MultipleTracks = false`.
- `MapPinRepository.GetAllByBeaconAsync(beaconID, subdivisionID, TIME_THRESHOLD_MINUTES)` returns the pins at the same beacon and subdivision updated in the last 2 minutes. Every one except the just-upserted pin is a merge candidate.
- Pins are never merged across subdivisions.

### Same-Train Check
Two trains can be at a single-track beacon at once, for example at a meet at a passing siding. A candidate is merged only if `MapPinService.CanBeSameTrain` returns true for it and the just-upserted pin:
- If both pins have HOT or EOT addresses, the sets of address IDs must be equal.
- If both pins have DPU addresses, the sets of DPU train IDs must be equal.
- A pin with no HOT or EOT addresses, or no DPUs, agrees with any pin on that point.

A candidate is also kept separate when the two known directions are opposite (`MapPinMovementMatcher.AreOppositeDirections`). N and W are not opposite, because two subdivisions of one line can have different timetable directions.

The check applies whatever the source of the incoming reading. A candidate that fails it stays a separate pin.

## Multiple-Track Beacons
Being at the same beacon proves nothing here, so a DPU pin and a HOT/EOT pin are merged only when they moved together. `MapPinMergeService.FindMovementMatchAsync` runs after each upsert of a pin that has a direction. All of these must hold:
1. One pin has only HOT/EOT addresses and the other only DPUs.
2. Both are at the beacon on the same subdivision, updated in the last 2 minutes.
3. Both have the same known direction.
4. The last two beacons of both pins are the same.
5. At each of the two beacons, the pins' stays overlap or are at most `MapPinMovementMatcher.MaxGap` (2 minutes) apart, and they left the previous beacon and reached this one within `MaxOffset` (5 minutes) of each other. The second check rejects a train following about 10 minutes behind, whose stay can still overlap.
6. No other pin heard at either beacon in the last 15 minutes might be the partner of either pin (`MightBeSameTrain`). This check asks for less evidence than a match does, so a doubtful case is not merged. The next reading tries again.

Stays are built from the pins' stored readings (`Telemetry.MapPinID`), in the order they were processed. Only times from the same beacon are compared, so the clocks of different beacon PCs do not have to agree. The limits are estimates, not measured from real trains.

An Admin can turn this rule off on the Map Pin Merges admin page (`MapPinMergeConfiguration.MovementMergeEnabled`, on by default). It is read for each reading, so a change takes effect at once. Pins already merged stay merged. The switch does not affect single-track beacons. If looking for a match fails, the error is logged and the reading is processed without a merge.

## Merge Steps
For each candidate that passes (`MergeIntoAsync`):
1. Its addresses are added to the surviving pin, except ones the pin already has (same address ID, source, and DPU train ID). For those, the later `LastUpdate` is kept.
2. The surviving pin takes its direction and heading if it has no direction, and its share code if it has none.
3. Its telemetry is reassigned to the surviving pin (`ReassignMapPinAsync`), so rules that compare a train's readings stay continuous.
4. Its history is deleted, its tracked pins are moved to the surviving pin (`UpdateMapPinIdAsync`), and it is deleted. Clients get `MapPinRemoved` and `TrackedPinRemoved` for it.

5. The merge is stored in `MapPinMerges` for 30 days, with both pins' addresses and, at a multiple-track beacon, when each pin was heard at the two beacons. Admins and Custodians read it on the Map Pin Merges page (`GET api/v1/MapPinMerges`). It is a table because production writes only warnings and errors to the log files.
6. The reading that caused the merge gets a `Telemetry.Note`, shown in the Telemetry Log. `DiscardReason` is only for discarded readings.

The surviving pin is saved again only if at least one candidate was merged.

## Key Invariants
- A map pin holds at most one HOT/EOT address ID and one DPU train ID, apart from second trains that share an address ID.
- Merging never deletes a pin of another train.
- Tracked pins on a merged pin follow it to the surviving pin.

## Undoing
- To stop merging at multiple-track beacons, turn the switch off.
- To separate a wrong merge, delete the map pin; the next readings start new pins. Users tracking it must track it again.

## Known Limits
- Nothing in the radio data links a DPU train ID to a HOT/EOT address. Two trains side by side for two beacons, of which only one's HOT/EOT and only the other's DPUs are heard, would be merged.
- A train whose DPUs were missed at one of two beacons stays on two pins until both are heard at two beacons in a row.
- A HOT/EOT address matches its pin for as long as the pin exists, up to 12 hours (`RecordCleanupService`). If a locomotive or EOT device moves to another train within that time, the new train's readings move the old pin.
- Once two trains share a pin, nothing separates them; the pin is deleted after 12 hours without readings.

## Tests
- `MapPinMovementMatcherTests` covers the multiple-track rule.
- `MapPinMergeReplayTests` replays readings through the real repositories and rules: one train, two trains 10 minutes apart, two trains side by side, the switch, and the merge log.

`MapPinServiceTests`:
- `UpsertMapPin_SingleTrackBeacon_MergesExistingMapPinsIntoOne`, `UpsertMapPin_MergeEOTWithHOT_ViaBeaconScan`, and `UpsertMapPin_MergeDPUIntoExistingHOT_ViaBeaconScan` cover merges of one train.
- `UpsertMapPin_HOTWithDifferentHOT_KeptSeparate`, `UpsertMapPin_EOTWithDifferentEOT_KeptSeparate`, and `UpsertMapPin_SingleTrackMeet_TrainsKeptSeparate` cover two trains at a single-track beacon. The meet test uses the trains that were combined at Allenton on 2026-12-16.
- `UpsertMapPin_SingleTrackMerge_DoesNotRepeatAddresses` covers repeated addresses.
- `CanBeSameTrain_ComparesHotEotAddressesAndDpuTrains` covers the same-train check.
