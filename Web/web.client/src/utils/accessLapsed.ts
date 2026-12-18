/**
 * Remembers, for the sign-in page, that the server signed this browser out because the user's access lapsed.
 * Kept in sessionStorage because fetchWithAuth reloads the page to reach /login.
 */
const NOTICE_KEY = 'rjtt_access_lapsed';

/**
 * Why access lapsed, as the server says it. DonationExpired: the last donation ran out. MinorReviewDue: an
 * under-18 exemption was not reviewed within its year. ExemptionEnded: any other exemption reached its end date.
 */
export type AccessLapseReason = 'DonationExpired' | 'MinorReviewDue' | 'ExemptionEnded';

const LAPSE_REASONS: readonly AccessLapseReason[] = ['DonationExpired', 'MinorReviewDue', 'ExemptionEnded'];

/** The sign-in page's notice for each reason: a title, then its paragraphs. */
export const ACCESS_LAPSED_NOTICES: Record<AccessLapseReason, { title: string; paragraphs: string[] }> = {
  DonationExpired: {
    title: 'Your access has ended',
    paragraphs: [
      'Your access to the Rugby Junction Train Tracker ended because your donation has expired. ' +
        'The train tracker is kept online by donations from its users.',
      'To get your access back, please consider a new donation. Once your donation is recorded, you can sign in again.',
    ],
  },
  MinorReviewDue: {
    title: 'Your free access has ended',
    paragraphs: [
      'Free access to the Rugby Junction Train Tracker for users under 18 is given one year at a time.',
      'Please reach out to the Rugby Junction team to have your age verified for another year of free access.',
    ],
  },
  ExemptionEnded: {
    title: 'Your free access has ended',
    paragraphs: [
      'Your free access to the Rugby Junction Train Tracker has reached its end date.',
      'Please reach out to the Rugby Junction team to ask about renewing it.',
    ],
  },
};

/** The reason in a server answer, or DonationExpired when the answer gives none it knows. */
export function lapseReasonOf(body: unknown): AccessLapseReason {
  const reason = typeof body === 'object' && body !== null ? (body as { accessLapseReason?: unknown }).accessLapseReason : undefined;
  return LAPSE_REASONS.includes(reason as AccessLapseReason) ? (reason as AccessLapseReason) : 'DonationExpired';
}

export function rememberAccessLapsed(reason: AccessLapseReason = 'DonationExpired'): void {
  try {
    sessionStorage.setItem(NOTICE_KEY, reason);
  } catch {
    // Storage blocked: the sign-in page will learn it again when the user asks for a code.
  }
}

/** The reason remembered for the sign-in page, or null when there is none. */
export function accessLapsedNotice(): AccessLapseReason | null {
  try {
    const stored = sessionStorage.getItem(NOTICE_KEY);
    if (stored === null) {
      return null;
    }
    // '1' was stored before reasons were kept.
    return LAPSE_REASONS.includes(stored as AccessLapseReason) ? (stored as AccessLapseReason) : 'DonationExpired';
  } catch {
    return null;
  }
}

export function hasAccessLapsedNotice(): boolean {
  return accessLapsedNotice() !== null;
}

export function clearAccessLapsedNotice(): void {
  try {
    sessionStorage.removeItem(NOTICE_KEY);
  } catch {
    // Nothing stored.
  }
}

/** True when a 401 body from the server says the user was signed out because their access lapsed. */
export function isAccessLapsedBody(body: unknown): boolean {
  return typeof body === 'object' && body !== null && (body as { accessLapsed?: unknown }).accessLapsed === true;
}
