# Contributions

Users get access to the train tracker in return for supporting it. A `Contribution` records one thing a user gave and what it does to their access. Admins record contributions by hand from the Contributions tab of Edit User on the Users page. Custodians can see every contribution but not change one.

## Kinds
| Kind | Recorded | Default access in the form |
|---|---|---|
| Money | Amount, payment method, optional reference | Until one year after the date received |
| Hardware | What was donated, optional estimated value | Until one year after the date received |
| HostFinder (shown as Beacon Host Finder) | The beacon at the host they found (required) | Lifetime |
| BeaconHost | The beacon (required), when hosting started and, once it stops, when it stopped | While Hosting |
| Other | Description, optional estimated value | Record only |

A beacon host has not donated; hosting earns access while it lasts. That is why the feature is called contributions.

## Access grant
Each contribution has an `AccessGrant`: `None` (shown as "Record only - Does not affect access": the contribution is counted but gives no access), `UntilDate` (with `AccessUntil`), `NoExpiration`, or `WhileHosting` (beacon hosts only). `NoExpiration` is shown as **Lifetime**: the user never needs to give again to keep access.

## Access status
`ContributionService.Summarize` works out a user's status from all of their contributions. The best grant wins, in this order:
1. `Hosting`: a WhileHosting row with no `EndedOn` whose beacon is in service (`!Beacon.IsDisabled`).
2. `NoExpiration`.
3. `Current` or `DueSoon`: the latest end date is today or later; DueSoon when it is `DueSoonDays` (30) or fewer days away. A WhileHosting row with `EndedOn` counts as access until that day.
4. `HostBeaconDisabled`: a WhileHosting row whose beacon has every railroad disabled or was deleted.
5. `Lapsed`: the latest end date has passed.
6. `None`.

`SummarizeForUser` makes Admins and Custodians `Exempt` whatever they gave. Their totals are still counted.

`UserDTO.ContributionSummary` carries the status and totals. `UsersController.GetUsers` fills it for every user from one read of the contributions (`GetSummariesAsync`).

## Enforcement
A user whose status is `Lapsed` cannot use the tracker (`ContributionService.IsAccessLapsedAsync`). `IsActive` is not changed, so recording a new contribution gives access back at once.
- `send-code` sends no code and answers `{ success: true, accessLapsed: true }`. This tells anyone who types the address that it has a lapsed account; the owner chose that so the page can say why.
- `verify-code` refuses a code sent before the lapse, with `accessLapsed: true`.
- `AuthTokenMiddleware` deletes the token of a lapsed user and answers 401 with `{ errors, accessLapsed: true }`. `fetchWithAuth` keeps that in sessionStorage before going to the sign-in page.
- The sign-in page then shows "Your access has ended" and asks the user to consider a new donation (`utils/accessLapsed.ts`).

Not blocked: Admins and Custodians (Exempt), users with no contribution that sets access (None), and hosts whose beacon is disabled (HostBeaconDisabled), which an Admin should look at instead. An open map tab learns of the block on its next request to the server; an open live-update connection is not closed.

To cut off a user for any other reason, an Admin clears Active on Details, as before.

## Data rules
- Dates are calendar days stored as UTC midnight. The client sends `yyyy-mm-dd` and reads the day from the text (`formatDay`) so no time zone moves it.
- `ContributionService` clears fields that do not apply to the kind, such as a payment method on hardware. Only host finders and beacon hosts keep a beacon, and they keep no description: the beacon says where the host is.
- Beacons are named with their state, such as "WI - Owen" (`BeaconState.Label`). `Beacon.State` is a required two-letter abbreviation; the migration that added it gave every existing beacon WI.
- Deleting a user sets `UserID` to null and keeps the row under `ContributorName`, which is copied from the user on every save. Deleting a beacon or the recorder clears `BeaconID` or `RecordedByUserID` the same way.
- `Amount` is summed in C#, because SQLite stores EF `decimal` as text.

## Pages
- Users: Access column, Access filter (`?access=attention` and others). Custodians get View instead of Edit, with both tabs read-only.
- Edit User: Details and Contributions tabs. Creating a user leaves the dialog open on Contributions.
- Contributions (`/admin/contributions`): every contribution, including deleted users', with totals for a chosen year. A row opens the user's Contributions tab (`/admin/users?edit=<id>`), or, for Admins, the contribution form of a deleted user's row. Custodians cannot open a deleted user's row.

## Later: online donations
An online payment would add one `Money` row per payment with an `UntilDate` grant, recorded by the payment handler instead of a person. Nothing in the status rules needs to change.
