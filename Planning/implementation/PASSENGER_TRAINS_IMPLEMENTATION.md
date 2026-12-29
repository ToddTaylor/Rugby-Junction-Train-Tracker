# Passenger Trains (Amtrak)

## Problem
Amtrak trains move at up to 79–125 mph, but their position reaches the map late: a train reports GPS every 3–5 minutes, Amtraker re-reads Amtrak's feed about every 3 minutes, and the server used to poll every 2 minutes. Measured on 2026-12-20, a report was 1.5–3.5 minutes old when it reached the server and up to about 7 minutes old before the next one replaced it. Polling every 30 seconds trims the server's share of that delay; moving the pin between reports covers the rest. A pin could sit several miles behind the train. There is no push feed to subscribe to: Amtrak has no public API, and Amtraker only answers requests.

## Data flow
1. `PassengerRailPollingService` asks `AmtrakerPassengerProviderClient` for each active `AmtrakTrackedTrain` every `PollIntervalSeconds` (15–1800, default 30). The 20261220170137 migration turned minutes into seconds and moved rows still on the old 2-minute default to 30 seconds.
2. The client reads `lastValTS` (GPS report time) into `UpdatedAtUtc`, falling back to `updatedAt`, and `eventCode` (next station) into `NextStationCode`.
3. Pins of the train number whose train ID the provider no longer lists (an earlier day's run of a daily train) are deleted (`DeleteMissingRunsAsync`); before this they stayed on the map at their last position. A report 15 minutes old deletes the pin (`PassengerPinRemoved`). Otherwise `PassengerMapPinService.UpsertAsync` saves it and sends `PassengerPinUpdate`, unless the stored pin already holds the same report, in which case it does nothing and returns null.
4. `PassengerMapPinDTO.PathAhead` is built for Amtrak pins from `IPassengerRouteShapeStore.Current`:
   - Candidates: the GTFS shapes of trips whose `trip_short_name` is the train number; if none, shapes of routes whose `route_long_name` contains or is contained in the route name ("Hiawatha" matches "Hiawatha Service"). Bus routes (`route_type` 3) are left out.
   - The reported position is projected onto each candidate. Candidates farther than 2 km are dropped. A candidate whose direction is more than 90° from the reported heading loses to one that agrees; then the nearest wins.
   - The path starts at the projected point and runs in shape order (the direction of travel) for up to 25 miles, ending early at the end of the shape or at the next station when that station projects onto the track within 1.5 km ahead of the train.
5. `AmtrakGtfsRefreshService` loads the GTFS zip at startup and every 24 hours. Parsing the full feed takes about a second and holds about 11 MB. Until it loads, `PathAhead` is empty.

## Client estimate
`estimatePassengerPosition(pin, now)` in `Web/web.client/src/utils/passengerPosition.ts`:
- Starts at `pathAhead[0]` (the reported position on the track), or the reported position when there is no path.
- Moves `velocity × elapsed` along the path, capped at 10 minutes and at the path's end. With no path, moves along the 8-point heading for at most 3 minutes. A stopped train, an unknown heading, or a report time ahead of the browser clock leaves the pin at the report.
- `PassengerTelemetryMarkers` re-renders every 2 seconds while any train is moving. The popup is built when opened and refreshed each tick.

## Edge cases
- When a request to Amtraker fails after its retries, the train's pins stay on the map until their last report is 15 minutes old (`DeleteStaleAsync`). Only a successful response that lists no trains removes them at once.
- Trains not in Amtrak's GTFS (San Joaquins, VIA, Brightline) get no path and use the straight-line estimate.
- The browser clock is trusted; a clock that is minutes off shifts the estimate until the 10-minute cap.
- The estimate does not slow for stations it does not know about; the next report corrects it.

## Tests
- `Web/Web.ServerTests/Services/PassengerRoutePathCalculatorTests.cs`, `AmtrakGtfsParserTests.cs`, `PassengerMapPinServiceTests.cs`, `AmtrakConfigurationServiceTests.cs`, `AmtrakerPassengerProviderClientTests.cs`
- `Web/Web.ServerTests/BackgroundServices/PassengerRailPollingServiceTests.cs`
- `Web/web.client/src/utils/passengerPosition.test.ts`
