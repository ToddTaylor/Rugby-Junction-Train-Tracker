# Map Pin Merging Implementation

## Overview
A train can start more than one map pin. Its HOT and EOT report the same address ID, so the HOT/EOT processor keeps them on one pin by address. A DPU reports a DPU train ID instead, so a train's DPUs start a pin of their own. At a single-track beacon, `MapPinService.MergeSingleTrackDuplicatesAsync` joins those pins into one.

## When Merging Occurs
- After each map pin upsert, if the pin's beacon railroad has `MultipleTracks = false`.
- `MapPinRepository.GetAllByBeaconAsync(beaconID, subdivisionID, TIME_THRESHOLD_MINUTES)` returns the pins at the same beacon and subdivision updated in the last 2 minutes. Every one except the just-upserted pin is a merge candidate.
- Pins are never merged at multiple-track beacons or across subdivisions.

## Same-Train Check
Two trains can be at a single-track beacon at once, for example at a meet at a passing siding. A candidate is merged only if `MapPinService.CanBeSameTrain` returns true for it and the just-upserted pin:
- If both pins have HOT or EOT addresses, the sets of address IDs must be equal.
- If both pins have DPU addresses, the sets of DPU train IDs must be equal.
- A pin with no HOT or EOT addresses, or no DPUs, agrees with any pin on that point.

The check applies whatever the source of the incoming reading. A candidate that fails it stays a separate pin.

## Merge Steps
For each candidate that passes:
1. Its addresses are added to the surviving pin, except ones the pin already has (same address ID, source, and DPU train ID). For those, the later `LastUpdate` is kept.
2. The surviving pin takes its direction if it has none, and its share code if it has none.
3. Its telemetry is reassigned to the surviving pin (`ReassignMapPinAsync`), so rules that compare a train's readings stay continuous.
4. Its history is deleted, its tracked pins are moved to the surviving pin (`UpdateMapPinIdAsync`), and it is deleted. Clients get `MapPinRemoved` and `TrackedPinRemoved` for it.

The surviving pin is saved again only if at least one candidate was merged.

## Key Invariants
- A map pin holds at most one HOT/EOT address ID and one DPU train ID, apart from second trains that share an address ID.
- Merging never deletes a pin of another train.
- Tracked pins on a merged pin follow it to the surviving pin.

## Known Limits
- A HOT/EOT address matches its pin for as long as the pin exists, up to 12 hours (`RecordCleanupService`). If a locomotive or EOT device moves to another train within that time, the new train's readings move the old pin.
- Once two trains share a pin, nothing separates them; the pin is deleted after 12 hours without readings.

## Tests
`MapPinServiceTests`:
- `UpsertMapPin_SingleTrackBeacon_MergesExistingMapPinsIntoOne`, `UpsertMapPin_MergeEOTWithHOT_ViaBeaconScan`, and `UpsertMapPin_MergeDPUIntoExistingHOT_ViaBeaconScan` cover merges of one train.
- `UpsertMapPin_HOTWithDifferentHOT_KeptSeparate`, `UpsertMapPin_EOTWithDifferentEOT_KeptSeparate`, and `UpsertMapPin_SingleTrackMeet_TrainsKeptSeparate` cover two trains at a single-track beacon. The meet test uses the trains that were combined at Allenton on 2026-12-16.
- `UpsertMapPin_SingleTrackMerge_DoesNotRepeatAddresses` covers repeated addresses.
- `CanBeSameTrain_ComparesHotEotAddressesAndDpuTrains` covers the same-train check.
