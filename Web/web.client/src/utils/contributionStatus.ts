import {
  Contribution,
  ContributionAccessGrant,
  ContributionAccessStatus,
  ContributionExemptionReason,
  ContributionKind,
  ContributionSummary,
} from '../types/Contribution';

export const CONTRIBUTION_KIND_LABELS: Record<ContributionKind, string> = {
  Money: 'Money',
  Hardware: 'Hardware',
  HostFinder: 'Beacon Host Finder',
  BeaconHost: 'Beacon Host',
  Other: 'Other',
  Exemption: 'Exempt',
};

export const CONTRIBUTION_KINDS: readonly ContributionKind[] = ['Money', 'Hardware', 'HostFinder', 'BeaconHost', 'Other', 'Exemption'];

export const EXEMPTION_REASON_LABELS: Record<ContributionExemptionReason, string> = {
  Minor: 'Under 18',
  UnableToContribute: 'Unable to Contribute',
  Discretionary: 'Discretionary',
};

export const EXEMPTION_REASONS: readonly ContributionExemptionReason[] = ['Minor', 'UnableToContribute', 'Discretionary'];

/** What each reason covers, shown under the choices in the form. */
export const EXEMPTION_REASON_HINTS: Record<ContributionExemptionReason, string> = {
  Minor: 'Do not record a birth date. Review within a year: ask whether they are still under 18 and able to contribute.',
  UnableToContribute: 'Such as a user with no source of income.',
  Discretionary: 'Excused by choice, such as a friend of the tracker. Say why in Notes.',
};

export const PAYMENT_METHODS: readonly string[] = ['PayPal', 'Venmo', 'Check', 'Cash', 'Other'];

/** green: has access; warning: needs a look soon; danger: lapsed; muted: nothing set or not required. */
export type AccessTone = 'success' | 'warning' | 'danger' | 'muted';

/** Access filter choices on the Users page. */
export type AccessFilter = 'all' | 'attention' | 'none' | 'hosting' | 'noExpiration' | 'exempt';

export const ACCESS_FILTER_LABELS: Record<AccessFilter, string> = {
  all: 'All',
  attention: 'Needs Attention',
  none: 'No Contribution',
  hosting: 'Hosting',
  noExpiration: 'Lifetime',
  exempt: 'Exempt',
};

/**
 * Formats a server date such as "2026-12-15T00:00:00Z" as 12/15/2026. Contribution dates are calendar days stored
 * as UTC midnight, so the day is read from the text rather than converted to local time, which would show the day before.
 */
export function formatDay(value: string | null | undefined): string {
  if (!value) {
    return '';
  }

  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value);
  return match ? `${match[2]}/${match[3]}/${match[1]}` : value;
}

/** The "yyyy-mm-dd" day of a server date, for an <input type="date">. */
export function toDateInput(value: string | null | undefined): string {
  if (!value) {
    return '';
  }

  const match = /^(\d{4}-\d{2}-\d{2})/.exec(value);
  return match ? match[1] : '';
}

/** Today's local date as "yyyy-mm-dd". */
export function todayInput(now: Date = new Date()): string {
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${now.getFullYear()}-${month}-${day}`;
}

/** The same calendar day one year later, as "yyyy-mm-dd". Feb 29 becomes Feb 28. */
export function oneYearAfter(day: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day);
  if (!match) {
    return '';
  }

  const year = Number(match[1]) + 1;
  const month = match[2];
  const isLeap = (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
  const dayOfMonth = month === '02' && match[3] === '29' && !isLeap ? '28' : match[3];
  return `${year}-${month}-${dayOfMonth}`;
}

export function formatMoney(amount: number | null | undefined): string {
  if (amount === null || amount === undefined) {
    return '';
  }

  return amount.toLocaleString('en-US', {
    style: 'currency',
    currency: 'USD',
    minimumFractionDigits: Number.isInteger(amount) ? 0 : 2,
    maximumFractionDigits: 2,
  });
}

/** The short text and tone of a user's access, as shown in the Users grid. */
export function describeAccess(summary: ContributionSummary | null | undefined): { label: string; tone: AccessTone } {
  const status: ContributionAccessStatus = summary?.status ?? 'None';

  if (summary?.exemptionReason) {
    switch (status) {
      case 'NoExpiration':
        return { label: 'Exempt', tone: 'success' };
      case 'Current':
        return { label: `Exempt to ${formatDay(summary.accessUntil)}`, tone: 'success' };
      case 'DueSoon':
        return { label: `Review ${formatDay(summary.accessUntil)}`, tone: 'warning' };
      case 'Lapsed':
        return { label: `Review Lapsed ${formatDay(summary.accessUntil)}`, tone: 'danger' };
    }
  }

  switch (status) {
    case 'Exempt':
      return { label: 'Not Required', tone: 'muted' };
    case 'Hosting':
      return { label: 'Hosting', tone: 'success' };
    case 'NoExpiration':
      return { label: 'Lifetime', tone: 'success' };
    case 'Current':
      return { label: `Until ${formatDay(summary?.accessUntil)}`, tone: 'success' };
    case 'DueSoon':
      return { label: `Due ${formatDay(summary?.accessUntil)}`, tone: 'warning' };
    case 'HostBeaconDisabled':
      return { label: 'Beacon Disabled', tone: 'warning' };
    case 'Lapsed':
      return { label: `Lapsed ${formatDay(summary?.accessUntil)}`, tone: 'danger' };
    default:
      // No contribution recorded yet: the account has not been brought up to date, which is not the same as no access.
      return { label: '-', tone: 'muted' };
  }
}

/** The longer access line at the top of a user's Contributions tab. */
export function describeAccessDetail(summary: ContributionSummary | null | undefined): string {
  const status = summary?.status ?? 'None';
  const beacon = summary?.hostedBeaconName ? `${summary.hostedBeaconName} beacon` : 'a removed beacon';
  const since = summary?.hostingSince ? `, since ${formatDay(summary.hostingSince)}` : '';

  if (summary?.exemptionReason) {
    const reason = EXEMPTION_REASON_LABELS[summary.exemptionReason].toLowerCase();
    const until = formatDay(summary.accessUntil);
    switch (status) {
      case 'NoExpiration':
        return `Exempt (${reason}), with no end date`;
      case 'Current':
      case 'DueSoon':
        return summary.exemptionReason === 'Minor'
          ? `Exempt (${reason}) until ${until}: ask by then whether they are still under 18`
          : `Exempt (${reason}) until ${until}`;
      case 'Lapsed':
        return `Exemption (${reason}) ended ${until}: sign-in is blocked until it is renewed`;
    }
  }

  switch (status) {
    case 'Exempt':
      return 'Not required: Admins and Custodians need no contribution.';
    case 'Hosting':
      return `Hosting (${beacon}${since})`;
    case 'HostBeaconDisabled':
      return `Hosts ${beacon}${since}, but the beacon is disabled or removed`;
    case 'None':
      return 'No contribution sets access';
    case 'Lapsed':
      return `Lapsed ${formatDay(summary?.accessUntil)}: sign-in is blocked until a new contribution is recorded`;
    default:
      return describeAccess(summary).label;
  }
}

/** Totals for the Contributions tab, such as "Money $100 · Hardware 1 item (est. $150) · Found 1 host". */
export function describeTotals(summary: ContributionSummary | null | undefined): string {
  if (!summary || summary.count === 0) {
    return 'No contributions yet';
  }

  const parts: string[] = [];
  if (summary.moneyTotal > 0) {
    parts.push(`Money ${formatMoney(summary.moneyTotal)}`);
  }
  if (summary.hardwareCount > 0) {
    const items = `${summary.hardwareCount} ${summary.hardwareCount === 1 ? 'item' : 'items'}`;
    parts.push(summary.hardwareValueTotal > 0
      ? `Hardware ${items} (est. ${formatMoney(summary.hardwareValueTotal)})`
      : `Hardware ${items}`);
  }
  if (summary.hostFinderCount > 0) {
    parts.push(`Found ${summary.hostFinderCount} ${summary.hostFinderCount === 1 ? 'host' : 'hosts'}`);
  }
  if (summary.otherCount > 0) {
    parts.push(`${summary.otherCount} other`);
  }
  if (summary.exemptionCount > 0) {
    parts.push(`${summary.exemptionCount} ${summary.exemptionCount === 1 ? 'exemption' : 'exemptions'}`);
  }

  return parts.length > 0 ? parts.join(' · ') : `${summary.count} ${summary.count === 1 ? 'contribution' : 'contributions'}`;
}

/** Whether a user's access matches a filter on the Users page. */
export function matchesAccessFilter(summary: ContributionSummary | null | undefined, filter: AccessFilter): boolean {
  const status = summary?.status ?? 'None';

  switch (filter) {
    case 'attention':
      return status === 'DueSoon' || status === 'Lapsed' || status === 'HostBeaconDisabled';
    case 'none':
      return status === 'None';
    case 'hosting':
      return status === 'Hosting' || status === 'HostBeaconDisabled';
    case 'noExpiration':
      return status === 'NoExpiration' && !summary?.exemptionReason;
    case 'exempt':
      return !!summary?.exemptionReason;
    default:
      return true;
  }
}

/** The amount column: dollars for money, "est." for a hardware or other value, a dash when there is none. */
export function describeAmount(contribution: Pick<Contribution, 'kind' | 'amount'>): string {
  if (contribution.amount === null || contribution.amount === undefined) {
    return '-';
  }

  return contribution.kind === 'Money' ? formatMoney(contribution.amount) : `${formatMoney(contribution.amount)} est.`;
}

/** How a beacon is named in pick lists and details, such as "WI - Owen". The server names it the same way. */
export function beaconLabel(beacon: { name: string; state?: string | null }): string {
  return beacon.state ? `${beacon.state} - ${beacon.name}` : beacon.name;
}

/** The details column: payment method for money, the beacon for hosts, otherwise what was given. */
export function describeDetails(
  contribution: Pick<Contribution, 'kind' | 'paymentMethod' | 'description' | 'beaconName'> & Partial<Pick<Contribution, 'exemptionReason'>>,
): string {
  if (contribution.kind === 'Exemption') {
    return contribution.exemptionReason ? EXEMPTION_REASON_LABELS[contribution.exemptionReason] : '';
  }

  if (contribution.kind === 'HostFinder' || contribution.kind === 'BeaconHost') {
    return contribution.beaconName ? `${contribution.beaconName} beacon` : 'Beacon removed';
  }

  if (contribution.kind === 'Money') {
    return [contribution.paymentMethod, contribution.description].filter(Boolean).join(', ');
  }

  return contribution.description ?? '';
}

/** The access column of one contribution. */
export function describeGrant(contribution: Pick<Contribution, 'accessGrant' | 'accessUntil' | 'endedOn'>): string {
  const grant: ContributionAccessGrant = contribution.accessGrant;
  switch (grant) {
    case 'UntilDate':
      return formatDay(contribution.accessUntil);
    case 'NoExpiration':
      return 'Lifetime';
    case 'WhileHosting':
      return contribution.endedOn ? `Ended ${formatDay(contribution.endedOn)}` : 'While Hosting';
    default:
      return 'Record Only';
  }
}
