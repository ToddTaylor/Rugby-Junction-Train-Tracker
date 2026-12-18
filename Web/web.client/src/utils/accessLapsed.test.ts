import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  ACCESS_LAPSED_NOTICES,
  accessLapsedNotice,
  clearAccessLapsedNotice,
  hasAccessLapsedNotice,
  isAccessLapsedBody,
  lapseReasonOf,
  rememberAccessLapsed,
} from './accessLapsed';
import { fetchWithAuth } from './fetchWithAuth';

function stubStorage() {
  const store = new Map<string, string>();
  const storage = {
    getItem: (k: string) => store.get(k) ?? null,
    setItem: (k: string, v: string) => { store.set(k, v); },
    removeItem: (k: string) => { store.delete(k); },
  };
  vi.stubGlobal('sessionStorage', storage);
  vi.stubGlobal('localStorage', { ...storage, getItem: () => null });
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('access lapsed notice', () => {
  it('is remembered until cleared', () => {
    stubStorage();
    expect(hasAccessLapsedNotice()).toBe(false);
    rememberAccessLapsed();
    expect(hasAccessLapsedNotice()).toBe(true);
    clearAccessLapsedNotice();
    expect(hasAccessLapsedNotice()).toBe(false);
  });

  it('recognises only the server\'s lapsed answer', () => {
    expect(isAccessLapsedBody({ accessLapsed: true })).toBe(true);
    expect(isAccessLapsedBody({ accessLapsed: 'true' })).toBe(false);
    expect(isAccessLapsedBody(null)).toBe(false);
  });

  it('remembers why access lapsed, and reads a notice stored before reasons as an expired donation', () => {
    stubStorage();
    rememberAccessLapsed('MinorReviewDue');
    expect(accessLapsedNotice()).toBe('MinorReviewDue');
    sessionStorage.setItem('rjtt_access_lapsed', '1');
    expect(accessLapsedNotice()).toBe('DonationExpired');
  });

  it('reads the server\'s reason, and treats a missing or unknown one as an expired donation', () => {
    expect(lapseReasonOf({ accessLapsed: true, accessLapseReason: 'MinorReviewDue' })).toBe('MinorReviewDue');
    expect(lapseReasonOf({ accessLapsed: true, accessLapseReason: 'Something' })).toBe('DonationExpired');
    expect(lapseReasonOf({ accessLapsed: true })).toBe('DonationExpired');
  });

  it('asks a minor to have their age verified rather than to donate', () => {
    const text = ACCESS_LAPSED_NOTICES.MinorReviewDue.paragraphs.join(' ');
    expect(text).toContain('have your age verified for another year of free access');
    expect(text).not.toContain('donation');
  });
});

describe('fetchWithAuth', () => {
  it('remembers a lapsed sign-out before sending the user to the sign-in page', async () => {
    stubStorage();
    const location = { href: '' };
    vi.stubGlobal('window', { location });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ accessLapsed: true }), { status: 401 })));

    await fetchWithAuth('/api/v1/auth/session');

    expect(hasAccessLapsedNotice()).toBe(true);
    expect(location.href).toBe('/login?blocked=1');
  });

  it('remembers the reason the server gave', async () => {
    stubStorage();
    vi.stubGlobal('window', { location: { href: '' } });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(
      new Response(JSON.stringify({ accessLapsed: true, accessLapseReason: 'MinorReviewDue' }), { status: 401 })));

    await fetchWithAuth('/api/v1/auth/session');

    expect(accessLapsedNotice()).toBe('MinorReviewDue');
  });

  it('does not show the notice for any other sign-out', async () => {
    stubStorage();
    vi.stubGlobal('window', { location: { href: '' } });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('', { status: 401 })));

    await fetchWithAuth('/api/v1/auth/session');

    expect(hasAccessLapsedNotice()).toBe(false);
  });
});
