import { describe, expect, it } from 'vitest';
import { accessEndingMessage, accessEndingOf } from './accessEnding';

describe('accessEndingOf', () => {
  it('reads the warning from the session answer', () => {
    expect(accessEndingOf({ authenticated: true, accessEnding: { endsOn: '2027-01-10T00:00:00Z', reason: 'MinorReviewDue' } }))
      .toEqual({ endsOn: '2027-01-10T00:00:00Z', reason: 'MinorReviewDue' });
  });

  it('gives nothing when there is no warning or it is malformed', () => {
    expect(accessEndingOf({ authenticated: true, accessEnding: null })).toBeNull();
    expect(accessEndingOf({ authenticated: true })).toBeNull();
    expect(accessEndingOf({ accessEnding: { endsOn: '2027-01-10', reason: 'Unknown' } })).toBeNull();
    expect(accessEndingOf(null)).toBeNull();
  });
});

describe('accessEndingMessage', () => {
  it('asks a donor to donate, giving the last day', () => {
    expect(accessEndingMessage({ endsOn: '2027-01-10T00:00:00Z', reason: 'DonationExpired' }, '2026-12-18'))
      .toBe('Your access to the train tracker ends after 01/10/2027. To keep your access, please consider a new donation.');
  });

  it('asks a minor to have their age verified', () => {
    expect(accessEndingMessage({ endsOn: '2027-01-10T00:00:00Z', reason: 'MinorReviewDue' }, '2026-12-18'))
      .toBe('Your free access ends after 01/10/2027. Please reach out to the Rugby Junction team to have your age verified for another year of free access.');
  });

  it('says today on the last day', () => {
    expect(accessEndingMessage({ endsOn: '2026-12-18T00:00:00Z', reason: 'ExemptionEnded' }, '2026-12-18'))
      .toBe('Your free access ends today. Please reach out to the Rugby Junction team to ask about renewing it.');
  });
});
