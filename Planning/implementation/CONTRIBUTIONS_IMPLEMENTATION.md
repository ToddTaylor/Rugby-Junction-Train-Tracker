# Contributions

Users get access to the train tracker in return for supporting it. A `Contribution` records one thing a user gave and what it does to their access. Admins and Custodians record contributions by hand from the Contributions tab of the user dialog on the Users page.

## Who may change contributions
- Admins may add, edit and delete any contribution.
- Custodians may add, edit and delete contributions too, except:
  - those of a user whose contributions an Admin has locked (`User.ContributionsLocked`, the Lock Contributions box on the Details tab, which only Admins can change because only Admins can update users), and
  - those of a deleted user, since there is no user left to check the lock on.
- `ContributionService.ChangeRefusal` makes the decision; `CreateAsync`, `UpdateAsync` and `DeleteAsync` return `Forbidden` and the controller answers 403 with the reason. The endpoints themselves only ask for Admin or Custodian.
- In the user dialog a Custodian sees Details read-only, and the Contributions tab read-only with a lock notice when the user is locked. The Users list marks locked users with a padlock in the Access column.

## Kinds
| Kind | Recorded | Default access in the form |
|---|---|---|
| Money | Amount, payment method, optional reference | Until one year after the date received |
| Hardware | What was donated, optional estimated value | Until one year after the date received |
| HostFinder (shown as Beacon Host Finder) | The beacon at the host they found (required) | Lifetime |
| BeaconHost | The beacon (required), when hosting started and, once it stops, when it stopped | While Hosting |
| Other | Description, optional estimated value | Record only |
| Exemption (shown as Exempt) | Reason (required) | Until one year after the date granted for Under 18; Lifetime otherwise |

A beacon host has not donated; hosting earns access while it lasts. That is why the feature is called contributions.

## Exemptions
An exemption is not a contribution: it excuses a user from contributing. It is kept as a `Contribution` of kind `Exemption` so it gives access, lapses and shows in the lists like any other row. `ExemptionReason` says why:
| Reason | Shown as | Access allowed |
|---|---|---|
| `Minor` | Under 18 | `UntilDate` only, no later than one year after the date granted (`ContributionService.MinorReviewDue`; Feb 29 becomes Feb 28) |
| `UnableToContribute` | Unable to Contribute (such as a user with no source of income) | `UntilDate` or `NoExpiration` |
| `Discretionary` | Discretionary (an Admin's or Custodian's choice, such as a friend; the why goes in Notes) | `UntilDate` or `NoExpiration` |

- An exemption must give access: `None` and `WhileHosting` are refused. It keeps no amount, payment method, description or beacon.
- **No birth date is kept.** The tracker never asks for one, so an under-18 exemption is reviewed instead: within a year an Admin asks the user whether they are still under 18 and able to contribute. To renew, the Admin edits the exemption and sets Date Granted to the day of the review; the Until date moves with it. The exemption shows as DueSoon ("Review", in Needs Attention) for its last `DueSoonDays`, and if it is not renewed the user is Lapsed and blocked like anyone else, but told to have their age verified rather than to donate (see Enforcement).
- `ContributionSummaryDTO.ExemptionReason` is set when the status (NoExpiration, Current, DueSoon or Lapsed) comes only from exemptions. Something the user gave wins a tie, so a lifetime host finder with an exemption is shown as Lifetime. The Users page shows these users as "Exempt", "Exempt to", "Review" or "Review Lapsed", and the Access filter has an Exempt choice; Lifetime no longer includes them.
- This is separate from the `Exempt` status, which is only for Admins and Custodians ("Not Required").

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

## Heads-up before access ends
A user whose status is `DueSoon` (access ends within `DueSoonDays`, 30 days) is warned on the map, so they can act before they are blocked.
- `GET api/v1/auth/session`, which the map calls when it opens, answers `{ authenticated, accessEnding }`. `accessEnding` is `{ endsOn, reason }` from `ContributionService.GetAccessEndingAsync`, or null: always null for Admins and Custodians, and for any status but DueSoon. `reason` is an `AccessLapseReason`, worked out the same way as for a lapse.
- `AccessEndingBanner` shows at the bottom of the map with the last day and what to do: consider a donation, have their age verified (`MinorReviewDue`), or ask about renewing (`ExemptionEnded`). Closing it hides it until the next day (`rjtt_access_ending_dismissed` in localStorage holds the end date and the day); a new end date shows it again.
- No email is sent.

## Enforcement
A user whose status is `Lapsed` cannot use the tracker (`ContributionService.GetAccessLapseAsync`, which also says why: `AccessLapseReason`). `IsActive` is not changed, so recording a new contribution gives access back at once.
- `send-code` sends no code and answers `{ success: true, accessLapsed: true, accessLapseReason }`. This tells anyone who types the address that it has a lapsed account; the owner chose that so the page can say why.
- `verify-code` refuses a code sent before the lapse, with `accessLapsed: true` and the reason (read back from the error by `AuthService.LapseReasonIn`).
- `AuthTokenMiddleware` deletes the token of a lapsed user and answers 401 with `{ errors, accessLapsed: true, accessLapseReason }`. `fetchWithAuth` keeps the reason in sessionStorage before going to the sign-in page.
- The sign-in page then shows the notice for the reason (`ACCESS_LAPSED_NOTICES` in `utils/accessLapsed.ts`):
  - `DonationExpired`: "Your access has ended", and asks the user to consider a new donation.
  - `MinorReviewDue` (an under-18 exemption was not reviewed): "Your free access has ended", and asks the user to reach out to the Rugby Junction team to have their age verified for another year of free access.
  - `ExemptionEnded` (any other exemption ran out): "Your free access has ended", and asks the user to reach out to the team about renewing it.
- The reason comes from what gave the access that ran out: a donation that outlasted an exemption is `DonationExpired`.

Not blocked: Admins and Custodians (Exempt), users with no contribution that sets access (None), and hosts whose beacon is disabled (HostBeaconDisabled), which an Admin should look at instead. An open map tab learns of the block on its next request to the server; an open live-update connection is not closed.

To cut off a user for any other reason, an Admin clears Active on Details, as before.

## Data rules
- Dates are calendar days stored as UTC midnight. The client sends `yyyy-mm-dd` and reads the day from the text (`formatDay`) so no time zone moves it.
- "Today" is the calendar day in Central time (`ContributionService.Today`), so access lasts through midnight Central on its last day.
- `ContributionService` clears fields that do not apply to the kind, such as a payment method on hardware. Only host finders and beacon hosts keep a beacon, and they keep no description: the beacon says where the host is.
- Beacons are named with their state, such as "WI - Owen" (`BeaconState.Label`). `Beacon.State` is a required two-letter abbreviation; the migration that added it gave every existing beacon WI.
- Deleting a user sets `UserID` to null and keeps the row under `ContributorName`, which is copied from the user on every save. Deleting a beacon or the recorder clears `BeaconID` or `RecordedByUserID` the same way.
- `Amount` is summed in C#, because SQLite stores EF `decimal` as text.

## Pages
- Users: Access column (with a padlock for locked users), Access filter (`?access=attention` and others). Custodians get View instead of Edit: Details is read-only, and Contributions is editable unless the user is locked.
- Edit User: Details and Contributions tabs. Creating a user leaves the dialog open on Contributions.
- Contributions (`/admin/contributions`): every contribution, including deleted users', with totals for a chosen year. A row opens the user's Contributions tab (`/admin/users?edit=<id>`), or, for Admins, the contribution form of a deleted user's row. Custodians cannot open a deleted user's row.

## Later: online donations
An online payment would add one `Money` row per payment with an `UntilDate` grant, recorded by the payment handler instead of a person. Nothing in the status rules needs to change.
