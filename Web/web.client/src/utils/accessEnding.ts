import { AccessLapseReason } from './accessLapsed';
import { formatDay } from './contributionStatus';

/**
 * Sent by the server's session check when the signed-in user's access ends within a month (the same window as
 * Due Soon on the admin pages). endsOn is the last day of access, UTC midnight; reason says what runs out.
 */
export interface AccessEnding {
  endsOn: string;
  reason: AccessLapseReason;
}

const DISMISSED_KEY = 'rjtt_access_ending_dismissed';

const REASONS: readonly AccessLapseReason[] = ['DonationExpired', 'MinorReviewDue', 'ExemptionEnded'];

/** The warning in a session answer, or null when there is none or it is not one this client understands. */
export function accessEndingOf(body: unknown): AccessEnding | null {
  const ending = typeof body === 'object' && body !== null ? (body as { accessEnding?: unknown }).accessEnding : null;
  if (typeof ending !== 'object' || ending === null) {
    return null;
  }

  const { endsOn, reason } = ending as { endsOn?: unknown; reason?: unknown };
  if (typeof endsOn !== 'string' || !REASONS.includes(reason as AccessLapseReason)) {
    return null;
  }

  return { endsOn, reason: reason as AccessLapseReason };
}

/** What the banner says: when access ends and what to do about it. today is "yyyy-mm-dd". */
export function accessEndingMessage(ending: AccessEnding, today: string): string {
  const lastDay = ending.endsOn.slice(0, 10);
  const when = lastDay === today ? 'today' : `after ${formatDay(ending.endsOn)}`;

  switch (ending.reason) {
    case 'MinorReviewDue':
      return `Your free access ends ${when}. Please reach out to the Rugby Junction team to have your age verified for another year of free access.`;
    case 'ExemptionEnded':
      return `Your free access ends ${when}. Please reach out to the Rugby Junction team to ask about renewing it.`;
    default:
      return `Your access to the train tracker ends ${when}. To keep your access, please consider a new donation.`;
  }
}

/** Hides the banner for the rest of the day. It comes back tomorrow, and at once if the end date changes. */
export function dismissAccessEnding(ending: AccessEnding, today: string): void {
  try {
    localStorage.setItem(DISMISSED_KEY, `${ending.endsOn}|${today}`);
  } catch {
    // Storage blocked: the banner just shows again next time.
  }
}

export function isAccessEndingDismissed(ending: AccessEnding, today: string): boolean {
  try {
    return localStorage.getItem(DISMISSED_KEY) === `${ending.endsOn}|${today}`;
  } catch {
    return false;
  }
}
