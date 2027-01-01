# Trains Between Beacons

A map pin leaves the map 5 minutes after the last reading, or 2.5 for EOT and DPU-only pins, but beacons are 9 to 45 miles apart. This feature says which trains are between beacons, and which beacons, so the map can show them without claiming to know where they are.

**Status:** the server part is done. The map does not use it yet.

## Data flow
1. `TrainsBetweenBeaconsMonitorService` runs every 30 seconds. It is on a timer because most changes come from time passing, not from a reading.
2. `TrainsBetweenBeaconsStore` (singleton) keeps the `BeaconNeighborMap`, and rebuilds it when an enabled beacon railroad is added, moved, disabled or enabled.
3. `TrainsBetweenBeaconsCalculator` decides which trains to show from the map pins and their history records, one record for each stay at a beacon.
4. When the list changes, `TrainsBetweenBeaconsUpdate` goes to every open map. It has the trains and a `segmentsVersion`, not the track.
5. `GET api/v1/MapPins/BetweenBeacons` returns the same list plus `segments`, the track between each pair of neighbors. A map fetches it when it opens, on reconnect, and when a message has another `segmentsVersion`.

Nothing is stored in the database. The list has no addresses, so every user gets the same one.

## Neighboring beacons
- `TrackNetwork` reads `rail-lines-wi.geojson`, the file the map draws, which is embedded in the server. A railroad's `Name` must match an owner code in it (`CN`, `CPKC`, `WSOR`, `UP`).
- Two beacons are neighbors when the shortest way between them on the railroad's own track passes no other beacon of that railroad. The subdivision is ignored: Fond du Lac and Oshkosh are neighbors.
- Track of another railroad is not followed, so trackage rights do not make neighbors. WSOR's Eagle has none.

## Where a train is going
- It keeps going away from the beacon it was at before. The compass direction is used only when that beacon is not on this railroad's track, because a line can wind.
- Past a junction there can be more than one next beacon, as for a train from Amherst at Junction City.
- With no beacon ahead, `aheadPath` is about 5 miles of track leading away.

## Status and time limits
| Status | When | Shown until |
|---|---|---|
| `BetweenBeacons` | Moving, with a beacon ahead | It becomes `Overdue` |
| `Overdue` | Longer than the trip takes at 25 mph | The trip at 15 mph or 60 minutes, whichever is longer |
| `PastLastBeacon` | No beacon ahead | The track ahead at 15 mph, about 20 minutes |
| `Stopped` | The last reading said not moving | 60 minutes |
| `DirectionUnknown` | The map pin has no direction | 60 minutes |

Times count from the map pin's `LastUpdate`. Past a junction, the longest way counts. A train with no direction at a railroad's only beacon is left out, as no train there ever gets one.

## Edge cases
- **The list and the normal pin overlap.** A train is listed after 2 minutes. The map must show the normal pin while it has one, and drop a train from the list as soon as a `MapPinUpdate` or `MapPinRemoved` for it arrives.
- **New map pin at the next beacon.** A train can get a new pin there, as when one beacon hears its HOT and the next its DPU. Each pin that started at a beacon removes the one train expected there that has waited longest, if the two can be one train (`MapPinService.CanBeSameTrain`), it had time to arrive, and the new pin did not go on toward where that train came from. A pin with a different HOT/EOT address never removes it.
- **Two pins for one train.** A HOT/EOT pin and a DPU pin that have not merged are listed as two trains.
- **Beacon offline.** The server does not consider it. The map knows each beacon's status and can draw that segment differently.

## Tests
`BeaconNeighborMapTests`, `TrainsBetweenBeaconsCalculatorTests` and `TrainsBetweenBeaconsMonitorServiceTests` use the real track file and real beacon positions (`TestBeacons`).
