# Beacon Label Direction Implementation

## Overview
Beacon labels on the map display the last known train time and an arrow that follows the track. The direction must refresh in sync with the timestamp; stale arrows cause confusion when the timestamp is freshly updated but the direction stays old.

## Current Frontend Behavior

### BeaconLabelPin Component
The component displays beacon status with a label that includes:
1. **Timestamp**: When the last train was detected, formatted with the user's 12- or 24-hour setting.
2. **Direction Arrow**: Turned to the heading of that train, the same as its map pin

### Where the Last Train Comes From
- `RailMap` keeps `beaconLastUpdateMap`, keyed `beaconID|subdivisionID`, holding the latest time, direction and heading for each beacon subdivision.
- It is seeded with one `GET api/v1/MapPins/latest` request on load, again when the tab becomes visible, and after SignalR reconnects. Live `MapPinUpdate` messages and the map pin list keep it current between those.
- `BeaconMarkers` passes each label the latest entry across its subdivisions (`latestBeaconUpdate`). Labels do not fetch history themselves; that used to cost one request per beacon on every page load.
- The label icon is rebuilt only when its own text, tracked trains, size or theme changes. Rebuilding replaces the label's DOM element, so clicks are handled through the Leaflet marker's `click` event, which survives the swap.

### The Stale Arrow Bug
**Symptom**: Timestamp updates (showing "30 seconds ago") but the arrow does not change, making the label appear inconsistent.

**Root Cause**: The component's state dependencies were tracking only `actualLastUpdateTime`, not `arrowRotation`. Leaflet's DivIcon HTML is not refreshed unless both values change together.

**Example**:
```
Before: ⏱ 2 mins ago ▲ N
New data arrives with 30s timestamp but same direction (N)
After (buggy): ⏱ 30s ago ▲ N  <- Timestamp fresh, but if direction *did* change to ◄, it won't show
```

### Correct Fix
The component's rendering logic must depend on **both** `actualLastUpdateTime` AND `arrowRotation`:

```jsx
// In statusText or a similar dependency array
useMemo(() => {
  return `${formatTime(actualLastUpdateTime)} ${getDirectionArrow(arrowRotation)}`;
}, [actualLastUpdateTime, arrowRotation]);  // BOTH must be here!
```

When either value changes, the entire status text is recalculated, and Leaflet's DivIcon re-renders with the fresh arrow.

## Current Server Behavior

### Direction and Heading
`DirectionService.GetMovement` works out both when a map pin moves to another beacon:

- **`Direction`** is the timetable direction: N or S, or E or W, whichever `Subdivision.TimetableDirection` says for the subdivision the train arrived on. It compares latitudes or longitudes. It is the only direction shown as text.
- **`Heading`** is the compass bearing (0 to 359) of the railroad's track at the beacon, measured over the last half mile the train came over. It only turns arrows. It can disagree with the direction: on the CN Superior Sub a northbound train heads west at Hewitt.

Both are measured from the last beacon the train passed along the track (`BeaconNeighborMap.GetArrival`), even when that one did not hear it. A train from Mosinee to Hewitt turns back north at Junction City, so comparing Mosinee with Hewitt would give the wrong direction.

When no track of the railroad joins the two beacons, the heading is that of the track at the beacon, the way closest to a straight line from the previous one. When the beacon is not on the track file either, as outside Wisconsin, or the neighbor map has not been built yet after startup, it is the straight line itself.

A dashed pin between beacons is turned on the client to the track where the pin is drawn (`pinRotations`), not to the heading at the last beacon.

Pins saved before headings were recorded have a compass direction and no heading. Arrows then use the direction (`getArrowRotation`, `DirectionService.GetHeading`). Changing a subdivision's timetable direction affects a train when it reaches its next beacon.

### Direction Update Timing
- Direction is calculated when `MapPinService.UpsertMapPin()` is called.
- The `MapPin` entity stores the direction and heading.
- SignalR sends the latest map pin (with fresh direction) to all connected clients.
- Clients update their local state and should re-render the beacon label.

### Edge Case: Stationary Trains
If a train has not moved in > 6 hours (configurable), the direction is set to null:
```csharp
if ((utcNow - lastUpdate).TotalHours > StationaryDirectionNullThresholdHours)
{
    direction = null;  // and heading
    // Hide stale direction; show "stationary" instead
}
```

## Data Flow: New Telemetry → Beacon Label Refresh

1. **Telemetry Arrives**: API receives a new telemetry packet with beacon and timestamp.
2. **MapPinService.UpsertMapPin()**: Calls DirectionService to calculate direction and heading.
3. **MapPin Updated**: Entity is saved with new LastUpdate, Direction and Heading.
4. **SignalR Broadcast**: NotificationHub.OnMapPinUpdate() sends the updated MapPin DTO to all clients.
5. **Client Receives Update**: `RailMap` updates its map pins and `beaconLastUpdateMap` with the new time, direction and heading.
6. **BeaconLabelPin Re-renders**: Only the label whose `lastUpdate` or `arrowRotation` prop changed re-renders; the others are memoized.
7. **Leaflet Icon HTML Updated**: The new time and direction arrow appear on the map.

## Key Invariants

### Timestamp-Direction Consistency
- **Rule**: If the timestamp is fresh (recent), the direction must be current too. Never show a stale arrow with a fresh timestamp.
- **Implementation**: Both are recalculated together in MapPinService.UpsertMapPin().
- **Client Sync**: Both are included in the MapPin DTO sent over SignalR.

### Null Direction Handling
- **Stationary trains**: If the train has not moved in > 6 hours, direction is null.
- **Display**: Client shows no arrow or a generic symbol (e.g., ● for stationary).
- **Refresh logic**: If a train is stationary, updates refresh the timestamp but do not show a (stale) direction arrow.

### Multi-BeaconRailroad Ambiguity
- A beacon may have multiple (BeaconID, SubdivisionId) entries, each with its own timetable direction and track.
- The direction comes from the subdivision the map pin is on. If the service picks the wrong one, the text can be wrong.

## Testing Coverage

### Server-Side
- **DirectionServiceTests**: [Web/Web.ServerTests/Services/DirectionServiceTests.cs](../../Web/Web.ServerTests/Services/DirectionServiceTests.cs)
  - Tests the timetable direction and the heading between real beacons, on the real track.

- **MapPinServiceTests**: [Web/Web.ServerTests/Services/MapPinServiceTests.cs](../../Web/Web.ServerTests/Services/MapPinServiceTests.cs)
  - Tests direction is recalculated when UpsertMapPin is called.
  - Tests direction is set to null for stationary trains.

### Client-Side
- **mapRenderCost.test.tsx**: Labels show the last train without fetching, follow the hour format, redraw only when their own last train changes, and still open the history modal after redrawing.
- **SignalR Integration**: Should verify that MapPin DTOs with updated directions are received and rendered.

## Common Failure Modes and Recovery

| Issue | Symptom | Root Cause | Fix |
|-------|---------|-----------|-----|
| **Stale Arrow** | Arrow doesn't match new timestamp | Missing direction dependency in useMemo | Add arrowRotation to dependency array |
| **Arrow Disappears** | Arrow was there, now blank | null direction from stationary timeout | Client correctly renders null as no arrow (expected) |
| **Wrong Text** | Northbound shown where the timetable says eastbound | `Subdivision.TimetableDirection` is wrong | Change it on the Subdivisions admin page |
| **Sync Lag** | Timestamp refreshes but arrow lags | SignalR payload doesn't include direction or heading | Check MapPin DTO schema on server and client |

## Data Structure: MapPin DTO
```csharp
public class MapPinDTO
{
    public int ID { get; set; }
    public int BeaconID { get; set; }
    public int SubdivisionId { get; set; }
    public DateTime LastUpdate { get; set; }
    public string? Direction { get; set; }  // Timetable direction: N, S, E, W, or null
    public int? Heading { get; set; }       // Bearing of the track, for the arrow only
    public bool Moving { get; set; }
    public List<Address> Addresses { get; set; }
    // ... other fields
}
```

## Future Enhancements
- Add direction confidence metric (high, medium, low) to indicate if calculation was ambiguous.
- Store direction history in MapPinHistory to track when direction last changed.
- Add direction-change alerts when a train reverses unexpectedly.
