/**
 * Remembers, for the sign-in page, that the server signed this browser out because the user's access lapsed.
 * Kept in sessionStorage because fetchWithAuth reloads the page to reach /login.
 */
const NOTICE_KEY = 'rjtt_access_lapsed';

export const ACCESS_LAPSED_TITLE = 'Your access has ended';

export const ACCESS_LAPSED_MESSAGE =
  'Your access to the Rugby Junction Train Tracker ended because your donation has expired. ' +
  'The train tracker is kept online by donations from its users.';

export const ACCESS_LAPSED_RENEWAL =
  'To get your access back, please consider a new donation. Once your donation is recorded, you can sign in again.';

export function rememberAccessLapsed(): void {
  try {
    sessionStorage.setItem(NOTICE_KEY, '1');
  } catch {
    // Storage blocked: the sign-in page will learn it again when the user asks for a code.
  }
}

export function hasAccessLapsedNotice(): boolean {
  try {
    return sessionStorage.getItem(NOTICE_KEY) === '1';
  } catch {
    return false;
  }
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
