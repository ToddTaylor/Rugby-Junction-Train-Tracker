# Trains Between Beacons

A map pin leaves the map 5 minutes after the last reading, or 2.5 for EOT and DPU-only pins, but beacons are 9 to 45 miles apart. This feature says which trains are between beacons, and which beacons, so the map can show them without claiming to know where they are.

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
- It keeps going away from the beacon it was at before. The map pin's heading is used only when that beacon is not on this railroad's track, because a line can wind.
- Past a junction there can be more than one next beacon, as for a train from Amherst at Junction City.
- With no beacon ahead, `aheadPath` is about 5 miles of track leading away.

## Status and time limits
| Status | When | Shown until |
|---|---|---|
| `BetweenBeacons` | A beacon is ahead | It becomes `Overdue` |
| `Overdue` | Longer than the trip takes at 25 mph | The trip at 15 mph or 60 minutes, whichever is longer |
| `PastLastBeacon` | No beacon ahead | The track ahead at 15 mph, about 20 minutes |
| `DirectionUnknown` | The map pin has no direction | 60 minutes |

Times count from the map pin's `LastUpdate`. Past a junction, the longest way counts. A train with no direction at a railroad's only beacon is left out, as no train there ever gets one.

`reportedStopped` is set when the last reading said not moving. It does not change where the train is placed: a train standing at a beacon keeps being heard, so silence means it has probably left. The reading is also weak, because a DPU under 82 psi counts as not moving and a HOT reading keeps the earlier value. A train that stands at a beacon for hours loses its direction, so it becomes `DirectionUnknown`.

## On the map
- `useTrainsBetweenBeacons` holds the trains and segments. An update that arrives during a fetch is kept over the fetched trains.
- `utils/trainsBetweenBeacons.ts` groups trains by stretch of track, places the pins and cuts the track. It uses the pixels of one zoom level and needs no map, so it is tested on its own.
- `TrainsBetweenBeaconsLayer` draws one pin per group, whatever the number of trains, because nothing known tells their locations apart.
- The pin goes halfway along the track. It moves along the track to clear another pin; at a beacon it goes beside the normal pins.
- The lit track is in `litTrackPane`, above the rail lines and below the beacons. Its glow takes clicks, so the popup can be opened when the pin is off the screen.

| Case | Drawn as |
|---|---|
| `BetweenBeacons` | Track lit, with chevrons when every train goes the same way |
| `Overdue`, or `reportedStopped` | Track and pin dimmed, when it is so for every train of the group |
| Two or more next beacons | Each way lit dimly, pin where they part |
| `PastLastBeacon` | Track ahead lit, fading out |
| `DirectionUnknown` | Pin at the beacon, no track lit |
| Next beacon offline | Track in dashes |

## Edge cases
- **The list and the normal pin overlap.** A train is listed after 2 minutes. `withoutNormalPin` leaves it out while the map shows its normal pin, and as soon as a newer `MapPinUpdate` arrives. A `MapPinRemoved` takes it off at once.
- **New map pin at the next beacon.** A train can get a new pin there, as when one beacon hears its HOT and the next its DPU. Each pin that started at a beacon removes the one train expected there that has waited longest, if the two can be one train (`MapPinService.CanBeSameTrain`), it had time to arrive, and the new pin did not go on toward where that train came from. A pin with a different HOT/EOT address never removes it.
- **Two pins for one train.** A HOT/EOT pin and a DPU pin that have not merged are listed as two trains.
- **Beacon offline.** The server does not consider it. The map knows each beacon's status and draws the track in dashes.

## User settings

Users can turn the lit track and dashed pins off and choose their color in the map menu; both are saved with the account (`UserSettings`). When off, the layer is not drawn and the legend leaves the section out, but the client still receives the trains, so turning it on shows them at once. The colors are in `utils/trainColors.ts`, each with a shade per map theme. The server accepts only the same names (`UserSettingsDTO`), so a new color must be added in both. None is the green or red of a moving or stopped train.

## Tests
`BeaconNeighborMapTests`, `TrainsBetweenBeaconsCalculatorTests` and `TrainsBetweenBeaconsMonitorServiceTests` use the real track file and real beacon positions (`TestBeacons`). On the client: `trainsBetweenBeacons.test.ts`, `useTrainsBetweenBeacons.test.tsx` and `TrainsBetweenBeaconsLayer.test.tsx`.
