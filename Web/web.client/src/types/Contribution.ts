/**
 * How a user supported the train tracker. A beacon host has not donated, but hosting earns access. An Exemption
 * is not a contribution: it excuses the user from contributing, for an ExemptionReason, and gives access the same way.
 */
export type ContributionKind = 'Money' | 'Hardware' | 'HostFinder' | 'BeaconHost' | 'Other' | 'Exemption';

/**
 * Why a user is exempt. Minor: under 18, reviewed at least once a year because no birth date is kept.
 * UnableToContribute: such as a user with no source of income. Discretionary: an Admin's or Custodian's choice.
 */
export type ContributionExemptionReason = 'Minor' | 'UnableToContribute' | 'Discretionary';

/** What a contribution does to the contributor's access. WhileHosting is for beacon hosts only. */
export type ContributionAccessGrant = 'None' | 'UntilDate' | 'NoExpiration' | 'WhileHosting';

/** A user's access, worked out by the server from all of their contributions. */
export type ContributionAccessStatus =
  | 'None'
  | 'Current'
  | 'DueSoon'
  | 'Lapsed'
  | 'NoExpiration'
  | 'Hosting'
  | 'HostBeaconDisabled'
  | 'Exempt';

export interface Contribution {
  id: number;
  /** Null once the user has been deleted. */
  userID: number | null;
  contributorName: string;
  kind: ContributionKind;
  /** UTC midnight of a calendar day, such as "2026-12-15T00:00:00Z". */
  receivedOn: string;
  endedOn: string | null;
  amount: number | null;
  paymentMethod: string | null;
  description: string | null;
  beaconID: number | null;
  beaconName: string | null;
  /** Exemptions only. */
  exemptionReason: ContributionExemptionReason | null;
  accessGrant: ContributionAccessGrant;
  accessUntil: string | null;
  notes: string | null;
  recordedByName: string | null;
  createdAt: string;
  lastUpdate: string;
}

/** The body of a create or update. Dates are plain days, "yyyy-mm-dd". userID is used on create only. */
export interface SaveContribution {
  userID: number;
  kind: ContributionKind;
  receivedOn: string;
  endedOn: string | null;
  amount: number | null;
  paymentMethod: string | null;
  description: string | null;
  beaconID: number | null;
  exemptionReason: ContributionExemptionReason | null;
  accessGrant: ContributionAccessGrant;
  accessUntil: string | null;
  notes: string | null;
}

export interface ContributionSummary {
  status: ContributionAccessStatus;
  /** The last day of access for Current, DueSoon and Lapsed. */
  accessUntil: string | null;
  hostedBeaconName: string | null;
  hostingSince: string | null;
  count: number;
  moneyTotal: number;
  hardwareCount: number;
  hardwareValueTotal: number;
  hostFinderCount: number;
  otherCount: number;
  exemptionCount: number;
  /** Set when the status comes from an exemption, not from something the user gave. */
  exemptionReason: ContributionExemptionReason | null;
  lastReceivedOn: string | null;
}
