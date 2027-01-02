# RugbyJunctionTrainTracker System Overview

## Purpose
RugbyJunctionTrainTracker is a train telemetry and map-tracking application. It ingests telemetry, applies validation and routing rules, persists current and historical state, pushes live updates to clients, and lets users monitor and track pins in the web UI.

## Solution Map
- `Web/web.client`: React 19 + Vite single-page application.
- `Web/Web.Server`: ASP.NET Core application with REST controllers, SignalR hub, EF Core data access, middleware, and hosted background services.
- `Services`: shared telemetry-support library for deserialization, throttling, subscribers, logging, and resilience policies.
- `ConsoleApp`: desktop telemetry client built on .NET. It tails the Train SDR and SoftEOT logs and hands each packet to every configured subscriber (an API to send telemetry to). Each subscriber sends from its own queue and worker (`TelemetrySendQueue`), so an API that is down or slow does not delay the others; packets that wait more than 5 minutes are dropped, as the server would discard them. It is published by `ConsoleApp/Publish.ps1` as one exe that needs the .NET 10 runtime, uploaded with `version.txt` to `https://assets.rugbyjunction.us/software/consoleapp/`, and installed in `C:\TrainTracker\ConsoleApp` by `ConsoleApp/deploy/Install.ps1`. At each start it updates itself when `version.txt` names a newer version, as Train SDR does (`Services/ConsoleClient/SelfUpdater`). Its settings are kept per Windows account in `%LOCALAPPDATA%\RugbyJunctionTrainTracker`; `--configure` sets them without prompts (`ConsoleOptions`, `SettingsConfigurator`), and Ctrl+U changes them while it runs.
- `Web/Web.ServerTests`: primary server-side unit and service tests.
- `Web/Web.Server.IntegrationTests`: API-flow coverage, including auth and tracked pin flows.
- `Services.UnitTests`: tests for the shared `Services` project.

## Core Backend Flow
1. Telemetry enters the system through server endpoints and background processing paths.
2. `TelemetryService` and the telemetry rule engine validate packets and reject noisy or invalid updates.
3. `MapPinService` matches validated telemetry to beacon and subdivision context, calculates the timetable direction and track heading, applies map-pin rules, and persists current state.
4. Repositories and `TelemetryDbContext` manage SQLite persistence for current entities, history, auth, users, and user-tracked pins.
5. `NotificationHub` publishes live updates to connected clients.
6. Background services handle health checks, cleanup, and telemetry-consumer tasks.

## Frontend Responsibilities
- Fetch and display map, beacon, telemetry, and user-specific tracked pin data.
- Maintain live updates through SignalR. `useSignalR` retries without limit, both when an open connection drops and when the first attempt fails. Messages sent while the connection was down are not replayed, so the map re-fetches train pins, beacons, passenger trains and tracked pins when it reconnects, and shows "Live updates paused. Reconnecting…" while it is down.
- Tracked pin changes arrive over SignalR too. `useTrackedPinPolling` fetches the tracked pins once when the connection opens, every 5 minutes while it is open, and every 10 seconds only while it is down.
- Reflect stale-state recovery and refresh behavior after device or tab wake. The wake refresh and the reconnect refresh are the same function in `RailMap`.
- Draw beacons from the browser's cached list first, then always replace it with the server's list (`loadBeacons`). Statuses last pushed over SignalR are kept in localStorage and laid over either list, because the REST endpoint does not compute `telemetryStale`.
- Keep map pin, beacon label, and tracked pin UI behavior aligned with server semantics.
- Keep the map's settings (`MapMenu`, `useMapSettings`) with the user's account, in the `UserSettings` table through `GET` and `PATCH api/v1/UserSettings`. A null setting was never chosen. The browser keeps a copy so the map opens with it, then takes the account's. It sends only the settings that changed, so a device with an old copy does not undo another's. Settings a browser had before the account did are moved to the account, unless another user signed in there last. Settings are fetched again with the live data (`refreshLiveData`), not pushed.
- Route HTTP access through frontend service modules instead of embedding API logic in components.

## Important Server Boundaries
### Controllers
Controllers under `Web/Web.Server/Controllers/v1` expose HTTP contracts. Keep them thin and delegate behavior to services.

### Services
Service classes under `Web/Web.Server/Services` hold most business logic. This includes auth, map pins, telemetry handling, tracked pin lifecycle, and railroad/subdivision operations.

### Rules
Rule engines under `Web/Web.Server/Services/Rules` enforce telemetry and map-pin constraints. Add or change validation there when behavior is rule-based.

### Repositories And Entities
Repositories under `Web/Web.Server/Repositories` own EF Core persistence logic. Entities under `Web/Web.Server/Entities` model persisted state.

### Real-Time And Background Work
`Web/Web.Server/Hubs/NotificationHub.cs` defines real-time push behavior. Hosted services registered in `Web/Web.Server/Program.cs` are part of the live system behavior and should be considered during planning.

`RecordCleanupService` deletes telemetry and map pins not updated for 12 hours, history not updated for 48 hours, map pin merge records after 30 days, and expired tracked pins and sign-in tokens, with one `DELETE` per table. The database's cascades delete a map pin's addresses and tracked pins.

### Telemetry Log
`GET api/v1/Telemetries` always returns one page (`TelemetryLogQuery`: 25 rows unless asked, 100 at most). The database does the filtering and sorting, and the response adds `totalCount` and `beaconNames` (every beacon with telemetry) to the usual envelope.

`Telemetry.DiscardReason` says why a reading was discarded; `Telemetry.Note` is a message about one that was not, such as a map pin merge it caused. The page shows either one, in full, in its Message column.

### Map Pin Merges
A train's HOT/EOT and DPUs start separate map pins. They are merged at a single-track beacon when both are there, and at a multiple-track beacon only when both moved together between the same two beacons and no other pin could be the match. Admins can turn the second rule off on the Map Pin Merges admin page, which lists every merge of the last 30 days. See `Planning/implementation/MAP_PIN_MERGING_IMPLEMENTATION.md`.

### Trains Between Beacons
`TrainsBetweenBeaconsMonitorService` works out every 30 seconds which trains have gone quiet between two beacons, and sends the list with `TrainsBetweenBeaconsUpdate` when it changes. Neighboring beacons come from following each railroad's own track in the map's rail-lines file, whatever the subdivision. The map lights the track each train may be on and puts one dashed pin on it, once the train's normal pin has left the map. See `Planning/implementation/TRAINS_BETWEEN_BEACONS_IMPLEMENTATION.md`.

### Static Files
`StaticFileCaching` sets the caching of the web client and user guide. Files in `/assets` and `/docs/assets` have a hash in their name and are kept by the browser for a year; pages and `/data` are checked for a new version each time. Those three folders are compressed. API responses never are, because they carry tokens.

### Authorization
- `X-Api-Key` is compiled into the web client, so it is public. It identifies the client and proves nothing about who is calling.
- `AuthTokenMiddleware` turns a valid sign-in token of an active user into `HttpContext.Items["UserId"]` and keeps the loaded user, so filters and controllers get it with `HttpContext.GetSignedInUserAsync` instead of querying again. A request with no token passes through with no user. `User.LastActive` is written at most every 5 minutes (`AuthService.LastActiveRefreshInterval`), not on every request, and doing so does not change `User.LastUpdate`.
- `[RequireRole(...)]` (`Web/Web.Server/Filters/RequireRoleAttribute.cs`) is the gate for admin endpoints: 401 with no signed-in user, 403 when the user holds none of the listed roles. It runs before model binding and keeps the loaded user for the action (`RequireRoleAttribute.GetCurrentUser`).
- A Custodian is an admin whose access to beacon PCs is limited to the subdivisions they are custodian of. Admin or Custodian: the reads of `UsersController`, the reads of `MapPinMergesController`, all of `ContributionsController` (a Custodian is refused, 403, for a user whose contributions an Admin has locked, or for a deleted user), and the writes of `RailroadsController`, `SubdivisionTrackageRightsController` and `DELETE api/v1/MapPins/{id}`. Admin only: creating, changing and deleting users (including the contributions lock), Beacon, BeaconRailroad and Amtrak changes, the map pin merge switch, Subdivision create and delete, server logs, and `DELETE api/v1/MapPins/{id}/addresses`.
- Custodians see users read-only (a View dialog), but may add, edit and delete a user's contributions unless an Admin has locked them. Only Admins can change users, so a Custodian cannot give anyone, themselves included, the Admin role.
- Actions that change data without `[RequireRole]` are listed, each with what protects it instead, in `EndpointAuthorizationTests.ProtectedAnotherWay`. That test fails when a new POST, PUT, PATCH or DELETE action has neither.
- Sign-in is by emailed code (`AuthService`). `send-code` answers the same way for every address, registered or not, except that it reports `accessLapsed` for a user whose access has lapsed (a choice made so the page can say why), and is limited to `MaxSendsPerHour` per address; only an active user is mailed a code. `verify-code` gives one message for every failure and discards a code after `MaxVerifyAttempts` wrong tries. Both exist so the endpoints cannot be used to find out who has an account or to guess a code.
- Swagger and SignalR detailed errors are on in the Development environment only.
- Leaflet popups and divIcons are built from HTML strings. Every value from a user or the server goes through `escapeHtml` (`Web/web.client/src/utils/escapeHtml.ts`) first; train symbols are typed by users and shared between them. The server also limits a symbol to `TrackedPinLimits.MaxSymbolLength`.
- `GET api/v1/auth/session` is what the web client calls to learn whether its stored token is still good; a 401 signs the user out.

### Beacon PC Health
- Each beacon PC runs the ConsoleApp, which posts `POST api/v1/Beacons/Health/{id}` every `HealthPingIntervalMinutes` (2 in the bundled production settings). The body is a diagnostics report built by `Services/Diagnostics/MachineDiagnosticsCollector`: Rugby Junction Train SDR (`RugbyJunctionTrainSDR.exe`, matched by exe name so any version counts) and SoftEOT instance and hung counts, newest write time per log prefix, Task Scheduler results for `MonitoredScheduledTasks`, telemetry send outcomes, uptime, version and free disk space. Older ConsoleApp versions send an empty body, which only records the check-in. On start, `AppSettings.UpdateMonitoredProcesses` drops the retired AirSpy SDR# entries ("SDR#", "SDR# slices") from saved settings and adds Train SDR. A report without a Train SDR entry (a ConsoleApp from before Train SDR) shows its count as unknown rather than not running. Train SDR's own scheduled task restarts it within a minute, so a stop is normally gone before `StatusConfirmMinutes` passes and raises no alert.
- The check-in updates every `BeaconRailroad.LastUpdate`, which is the PC's last check-in time, and the report is stored in `BeaconDiagnostics`, one row per beacon, overwritten each time.
- `BeaconServerStatusEvaluator` turns the last check-in, the report and the beacon's expected program counts (`Beacon.Expected*Count`, null = not checked) into Online, Degraded or Offline with plain-language reasons. Log file ages are shown but never mark a PC Degraded, because Train SDR and SoftEOT only write when they decode a train. A PC is Offline after three missed check-ins, between 5 and 15 minutes. A report older than that threshold is ignored, so a PC that went back to an older ConsoleApp shows as having no diagnostics.
- `ServerHealthController` serves the Server Health admin page. Admins see every beacon; Custodians see beacons on subdivisions where they are the custodian, and may set expected counts and mute alerts only for those.
- Remote view: `Beacon.RemoteViewUrl` is an optional web page with a read-only view of the beacon PC's desktop (for example a VDO.Ninja view link). Admins set it on the Beacons admin page; `BeaconRemoteViewUrl.TryNormalize` accepts only absolute http or https URLs of up to 500 characters, because the URL is rendered as a link. Anyone with the link can watch the desktop, so `GET api/v1/Beacons` returns it only to Admins and the beacon's Custodians (`BeaconRemoteViewUrl.CanView`), and `ServerHealthDTO.RemoteViewUrl` carries it on the Server Health page, which is already limited to those users. The client opens it with a plain `target="_blank"` link (`RemoteViewLink`), which phones and pop-up blockers treat like any other link. The Server Health page's View desktops button opens several at once: the user ticks servers in a dialog and `openDesktopViews` calls `window.open` for each, then clears `opener` on each tab. Browsers usually allow only one new tab per click until pop-ups are allowed for the site, so the dialog stays open with the blocked servers still ticked and says how to allow pop-ups.
- Alerts: `ServerHealthMonitorService` runs `ServerHealthService.DetectStatusChangesAsync` once a minute and sends `ServerStatusChanged` to the `user-{id}` group of every active Admin and of the beacon's active Custodians. `BeaconServerState` (one row per beacon) holds the last announced status, a pending change and the mute. A change to or from Offline is announced at once; a change between Online and Degraded must last `StatusConfirmMinutes` (3) first. The first time the monitor sees a beacon, it records the status without announcing it, so a deploy does not set off a burst of alerts.
- Map status: the map's beacon color comes from the confirmed Server Health status, not from `LastUpdate` alone. `BeaconMapStatus.Resolve` applies `ApplyObservedStatus` to a copy of the beacon's `BeaconServerState`, so the map turns gray on the same rules as the alerts but without waiting for the next monitor run. `BeaconRailroadHealthService` broadcasts it once a minute in `BeaconUpdate`, and `GET api/v1/BeaconRailroads` returns it, as `online` (true only for Online), `serverStatus` and `serverStatusReasons`. Every row of a beacon carries the same status. Degraded and Offline beacons are drawn gray, and the map's info badge shows the status and reasons. `telemetryStale` (the hollow dot) is computed only for online beacons, from `TelemetryStaleHoursOverride` or `TelemetryStaleHoursDefault`.
- Clearing a problem (`POST api/v1/ServerHealth/{id}/cleared-alerts`, body `{ reason }`) stores it in `BeaconServerState.ClearedAlerts` (JSON) so it no longer counts toward Degraded, on the dashboard, in alerts and on the map. Only a problem the PC reports now can be cleared; Offline cannot. Problems match on their text without a trailing "(...)", so a changing count or size stays cleared. A clear ends when a fresh report no longer has the problem (the monitor drops it then, but not while the PC is offline), and a cleared startup task failure counts again once the task runs again after the clear. If nothing else is wrong, clearing sets the announced status to Online at once without a pop-up. `POST .../cleared-alerts/restore` undoes a clear.
- Muting (`PUT`/`DELETE api/v1/ServerHealth/{id}/mute`) lasts until a set time or until alerts are turned back on. Changes on a muted server are still sent, with `alertsMuted: true`, so an open dashboard refreshes; the client shows no pop-up for them. Changes that happen while muted are not replayed when the mute ends.
- `ServerAlertListener`, mounted in `App.tsx`, holds its own SignalR connection for signed-in Admins and Custodians, shows the pop-ups on every page, raises a browser notification when the tab is in the background and the user has allowed it, and re-raises each change as a window event that the Server Health page uses to refresh.
- Remote reboot and restart apps: see `Planning/implementation/SERVER_REMOTE_COMMANDS_IMPLEMENTATION.md`. In short, `ServerCommandService` stores a `BeaconCommand`, the PC receives it in the response to its next check-in (`200 { command }`), reports `Started` before acting and the result after, and the server announces each step as `ServerCommandUpdated`. A beacon with a `BeaconDeviceKey` must send it in `X-Beacon-Key` on every check-in and report, or the request gets 401; commands are only handed to a PC that presents its key and reports `RemoteCommandsEnabled`.
- The command and device key endpoints of `ServerHealthController` carry `[RequireHeaderAuthToken]`: they refuse a sign-in token sent in the `access_token` query string, which `AuthTokenMiddleware` otherwise accepts for SignalR.

### Passenger Trains (Amtrak)
- Amtrak has no public API and no push feed (no webhook or socket). `PassengerRailPollingService` polls Amtraker (`api.amtraker.com`, a community service that reads Amtrak's Track-a-Train data) once per tracked train number every `AmtrakPollingConfiguration.PollIntervalSeconds` (15–1800, default 30, set on the Amtrak admin page). Polls start one interval apart however long a poll takes. One request per train is cheaper than the all-trains response (over 1 MB) at the 25-train limit.
- A passenger map pin's `UpdatedAt` is the train's GPS report time (Amtraker `lastValTS`), not Amtraker's fetch time (`updatedAt`), which can be minutes later. A report 15 minutes old is removed, and so is any pin of a tracked train number whose train ID the provider no longer lists. A failed request to Amtraker removes only pins whose report is already that old. `PassengerMapPinService.UpsertAsync` neither saves nor sends `PassengerPinUpdate` when the poll returns the report the pin already holds.
- `AmtrakGtfsRefreshService` downloads Amtrak's GTFS schedule (`PassengerRailProviders:Amtrak:GtfsUrl`) at startup and every 24 hours (1 hour after a failure, keeping the old data) into the singleton `IPassengerRouteShapeStore`. `PassengerRoutePathCalculator` matches a train to a track line by train number (falling back to route name, with the reported heading picking the direction), and `PassengerMapPinDTO.PathAhead` carries up to 25 miles of track ahead of the reported position, ending early at the train's next station (Amtraker `eventCode`). It is computed when the DTO is built, not stored; only Amtrak-provider pins get one.
- The client (`utils/passengerPosition.ts`) moves each pin along `pathAhead` at the reported speed every 2 seconds, for at most 10 minutes after the report. Without a path it moves the pin in a straight line along the heading for at most 3 minutes. The popup shows "Estimated position" and the report's age. See `Planning/implementation/PASSENGER_TRAINS_IMPLEMENTATION.md`.

## Domain Concepts
- `Beacon`: a fixed trackside detection point, in the state given by `Beacon.State` (two letters, such as WI).
- `BeaconRailroad`: the relationship between a beacon and a subdivision or railroad context, with its location and milepost.
- `Subdivision.TimetableDirection`: whether trains on it are shown as northbound/southbound or eastbound/westbound, as in the railroad's timetable.
- Disabled beacon railroads: an Admin can disable one `BeaconRailroad` row (one beacon on one subdivision) with `PUT api/v1/BeaconRailroads/{beaconId}/{subdivisionId}/enabled`, body `{ enabled }`, from the Beacon Railroads admin page or its Edit dialog. `BeaconRailroad.Enabled` is the only thing that changes; every other setting is kept, and the Edit dialog's Update never changes it. A disabled row:
  - is left out of `GET api/v1/BeaconRailroads` (the map's list) unless `includeDisabled=true` (the admin page), and out of the `BeaconUpdate` broadcast. `BeaconRailroadService.SetEnabledAsync` sends `BeaconRemoved { beaconID, subdivisionID }` on disable so open maps drop it at once, and a one-row `BeaconUpdate` on enable to add it back.
  - takes no part in telemetry processing: `MapPinService`, the processors and the rules read `Beacon.EnabledBeaconRailroads`, never `Beacon.BeaconRailroads`. When every row of a beacon is disabled, `TelemetryService` stores the reading as discarded ("Beacon railroad disabled.") and makes no map pin update.
  - counts toward taking its beacon out of service: when every row of a beacon is disabled (`Beacon.IsDisabled`), `ServerHealthService` leaves the beacon off Server Health and the alert monitor skips it, since its PC is expected to be off. A beacon with no rows at all is still listed.
  - still counts for the beacon PC's health: check-ins stamp its `LastUpdate` with the beacon's other rows. Train map pins already placed at it are left as they are and move on with the train's next reading.
- `MapPin`: the active or recent train location shown on the map.
- `MapPinHistory`: historical snapshots of pin state.
- `UserTrackedPin`: a user-owned tracked map pin with symbol, color, and expiration.
- `Telemetry`: raw packet data from DPU, HOT, or EOT sources.
- `BeaconDiagnostics`: the latest health report from a beacon PC.
- `BeaconServerState`: the alert state of a beacon PC: last announced status, pending change, mute and cleared problems.
- `BeaconDeviceKey`: the SHA-256 hash of the secret a beacon PC sends in `X-Beacon-Key`.
- `BeaconCommand`: a reboot or restart-apps request for a beacon PC and its audit record (who asked, delivery, start, result, cancellation).
- `Subdivision` and `Railroad`: route hierarchy and ownership context.
- `SubdivisionTrackageRight`: rules that affect which railroad context is valid.
- `Contribution`: what a user gave to keep the tracker running (money, hardware, finding a beacon host, or hosting a beacon PC) and the access it grants. An exemption, which excuses a user from contributing (under 18, unable to contribute, or discretionary), is recorded the same way; an under-18 exemption lasts at most a year, so an Admin must review it. `ContributionService.Summarize` works out each user's status. A user whose status is Lapsed is refused sign-in and signed out (`send-code`, `verify-code`, `AuthTokenMiddleware`), and the sign-in page explains how to get access back; for the last 30 days before that, the map warns them with a banner; `IsActive` is not changed. Admins and Custodians are exempt, and a user with no contribution is not blocked. See `Planning/implementation/CONTRIBUTIONS_IMPLEMENTATION.md`.

## Existing Invariants
- Store and compare time in UTC.
- Keep controllers thin and push business logic into services or rule engines.
- Keep persistence logic in repositories.
- `Direction` (N, S, E or W) is the timetable direction and the only one shown as text. `Heading` is the compass bearing of the track and only turns arrows. They can disagree: a northbound train can have an arrow pointing west. See `Planning/implementation/BEACON_LABEL_DIRECTION_IMPLEMENTATION.md`.
- Treat map pin direction, freshness, and merge behavior as correctness-sensitive.
- Treat tracked pin persistence as user-specific behavior with expiration semantics.
- Respect ordered rule execution where rule registration order matters.
- `TelemetryConsumerService` processes one telemetry message at a time. `MapPinService` reads a map pin, decides the update and writes the whole pin back, so two readings for one train processed together could undo a move to the next beacon.
- The anti ping-pong rules compare a reading with its map pin's own history (`TelemetryRuleContext.MapPinId`), never with every reading for the address or DPU train ID, because both are reused by different trains.
- On the map, a tracked train is placed by its live map pin (same ID). The tracked pin's saved beacon is used only when that map pin is not loaded, as after a page load once the train has not been heard for 15 minutes.
- A tracked train not heard for `TRACKED_TRAIN_HIDE_AFTER_MINUTES` (60) is left off the beacon labels until it is heard again; tracking continues until it expires. The last-heard time is the live map pin's `lastUpdate`, or `UserTrackedPinDTO.MapPinLastUpdate` when the pin is not loaded.
- `MapPinService` keeps every `UserTrackedPin.BeaconID` and `SubdivisionID` equal to its map pin's location and sends `TrackedPinUpdated` to the user when it changes. A page does not need to be open for the saved location to follow the train.
- Viewers get map pins without addresses. `MapPinSourceSummary` gives them the source types instead (`AddressSourceTypes`, `HasDpu`, `ActiveSourceType`), in both `GET api/v1/MapPins` and `MapPinUpdate`; the map uses them for the device label and to remove EOT and DPU-only pins after half the usual time.
- Deleting a map pin, by a merge or by an Admin or Custodian, sends `MapPinRemoved` and `TrackedPinRemoved` to every open page.

## Planning Checklist For Future Features
When planning a change, identify:
1. Which API surface or background process receives the input.
2. Which services or rule engines own the business behavior.
3. Which repositories, entities, migrations, or DTOs must change.
4. Whether SignalR payloads or client refresh behavior are affected.
5. Which frontend services, hooks, state flows, or map components need updates.
6. Which unit and integration tests already cover the behavior and which new tests are required.

## Canonical Files To Read First
- `Web/Web.Server/Program.cs`
- `Web/Web.Server/Services/MapPinService.cs`
- `Web/Web.Server/Services/TelemetryService.cs`
- `Web/Web.Server/Hubs/NotificationHub.cs`
- `Web/Web.ServerTests/Services/MapPinServiceTests.cs`
- `TRACKED_PINS_IMPLEMENTATION.md`
- `Web/web.client/src/App.tsx`
- `Web/web.client/src/services/`
- `Web/web.client/README.md`

## Build And Test Entry Points
- `dotnet build RugbyJunctionTrainTracker.sln`
- `dotnet test Web/Web.ServerTests/Web.Server.Tests.csproj`
- `dotnet test Web/Web.Server.IntegrationTests/Web.Server.IntegrationTests.csproj`
- `dotnet test Services.UnitTests/Services.UnitTests.csproj`
- `cd Web/web.client && npm run build`

## Related Notes
- `PASSENGER_TRAINS_IMPLEMENTATION.md` documents Amtrak polling and how passenger pins are moved along the track between reports.
- `TRACKED_PINS_IMPLEMENTATION.md` documents the tracked map pin persistence workflow across API, service, database, and frontend layers.
- Repository memory currently contains known gotchas around map pin merge behavior and beacon label direction refresh. Capture similar invariants in repo docs when new bugs are fixed.
