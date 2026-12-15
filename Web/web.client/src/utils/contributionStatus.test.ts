import { describe, expect, it } from 'vitest';
import { ContributionSummary } from '../types/Contribution';
import {
  describeAccess,
  describeAccessDetail,
  beaconLabel,
  describeAmount,
  describeDetails,
  describeGrant,
  describeTotals,
  formatDay,
  matchesAccessFilter,
  oneYearAfter,
  todayInput,
} from './contributionStatus';

const summary = (overrides: Partial<ContributionSummary>): ContributionSummary => ({
  status: 'None',
  accessUntil: null,
  hostedBeaconName: null,
  hostingSince: null,
  count: 0,
  moneyTotal: 0,
  hardwareCount: 0,
  hardwareValueTotal: 0,
  hostFinderCount: 0,
  otherCount: 0,
  lastReceivedOn: null,
  ...overrides,
});

describe('formatDay', () => {
  it('reads the calendar day from the text so no time zone moves it a day back', () => {
    expect(formatDay('2026-12-15T00:00:00Z')).toBe('12/15/2026');
    expect(formatDay('2027-01-01')).toBe('01/01/2027');
    expect(formatDay(null)).toBe('');
  });
});

describe('oneYearAfter', () => {
  it('keeps the day and turns Feb 29 into Feb 28', () => {
    expect(oneYearAfter('2026-12-15')).toBe('2027-12-15');
    expect(oneYearAfter('2028-02-29')).toBe('2029-02-28');
    expect(oneYearAfter('2027-02-29')).toBe('2028-02-29');
    expect(oneYearAfter('')).toBe('');
  });
});

describe('todayInput', () => {
  it('formats the local date', () => {
    expect(todayInput(new Date(2026, 0, 5, 23, 30))).toBe('2026-01-05');
  });
});

describe('describeAccess', () => {
  it.each([
    [summary({ status: 'Current', accessUntil: '2027-06-30T00:00:00Z' }), 'Until 06/30/2027', 'success'],
    [summary({ status: 'DueSoon', accessUntil: '2026-12-31T00:00:00Z' }), 'Due 12/31/2026', 'warning'],
    [summary({ status: 'Lapsed', accessUntil: '2026-11-01T00:00:00Z' }), 'Lapsed 11/01/2026', 'danger'],
    [summary({ status: 'Hosting' }), 'Hosting', 'success'],
    [summary({ status: 'HostBeaconDisabled' }), 'Beacon Disabled', 'warning'],
    [summary({ status: 'NoExpiration' }), 'Lifetime', 'success'],
    [summary({ status: 'Exempt' }), 'Not Required', 'muted'],
    [summary({ status: 'None' }), '-', 'muted'],
    [null, '-', 'muted'],
  ])('labels %o', (value, label, tone) => {
    expect(describeAccess(value)).toEqual({ label, tone });
  });
});

describe('describeAccessDetail', () => {
  it('names the hosted beacon and when hosting started', () => {
    expect(describeAccessDetail(summary({ status: 'Hosting', hostedBeaconName: 'Slinger', hostingSince: '2026-11-02T00:00:00Z' })))
      .toBe('Hosting (Slinger beacon, since 11/02/2026)');
  });

  it('says when an Admin or Custodian needs no contribution', () => {
    expect(describeAccessDetail(summary({ status: 'Exempt' }))).toContain('Not required');
  });
});

describe('describeTotals', () => {
  it('lists each kind given', () => {
    expect(describeTotals(summary({ count: 4, moneyTotal: 100, hardwareCount: 1, hardwareValueTotal: 150, hostFinderCount: 1 })))
      .toBe('Money $100 · Hardware 1 item (est. $150) · Found 1 host');
  });

  it('counts a beacon host who gave nothing else', () => {
    expect(describeTotals(summary({ count: 1 }))).toBe('1 contribution');
  });

  it('says when there is nothing yet', () => {
    expect(describeTotals(summary({}))).toBe('No contributions yet');
  });
});

describe('matchesAccessFilter', () => {
  it('treats due, lapsed and disabled host beacons as needing attention, and never exempt users', () => {
    expect(matchesAccessFilter(summary({ status: 'DueSoon' }), 'attention')).toBe(true);
    expect(matchesAccessFilter(summary({ status: 'Lapsed' }), 'attention')).toBe(true);
    expect(matchesAccessFilter(summary({ status: 'HostBeaconDisabled' }), 'attention')).toBe(true);
    expect(matchesAccessFilter(summary({ status: 'Current' }), 'attention')).toBe(false);
    expect(matchesAccessFilter(summary({ status: 'Exempt' }), 'attention')).toBe(false);
    expect(matchesAccessFilter(summary({ status: 'Exempt' }), 'none')).toBe(false);
  });

  it('matches a user with no summary as having no contribution', () => {
    expect(matchesAccessFilter(undefined, 'none')).toBe(true);
    expect(matchesAccessFilter(undefined, 'all')).toBe(true);
  });
});

describe('beaconLabel', () => {
  it('puts the state before the name', () => {
    expect(beaconLabel({ name: 'Owen', state: 'WI' })).toBe('WI - Owen');
    expect(beaconLabel({ name: 'Owen', state: '' })).toBe('Owen');
  });
});

describe('contribution columns', () => {
  it('names the beacon for host finders and beacon hosts', () => {
    expect(describeDetails({ kind: 'HostFinder', paymentMethod: null, description: null, beaconName: 'WI - Owen' })).toBe('WI - Owen beacon');
    expect(describeDetails({ kind: 'BeaconHost', paymentMethod: null, description: null, beaconName: null })).toBe('Beacon removed');
  });

  it('marks hardware values as estimates', () => {
    expect(describeAmount({ kind: 'Money', amount: 50 })).toBe('$50');
    expect(describeAmount({ kind: 'Hardware', amount: 150.5 })).toBe('$150.50 est.');
    expect(describeAmount({ kind: 'BeaconHost', amount: null })).toBe('-');
  });

  it('shows access while hosting, or when hosting ended', () => {
    expect(describeGrant({ accessGrant: 'WhileHosting', accessUntil: null, endedOn: null })).toBe('While Hosting');
    expect(describeGrant({ accessGrant: 'WhileHosting', accessUntil: null, endedOn: '2027-03-01T00:00:00Z' })).toBe('Ended 03/01/2027');
    expect(describeGrant({ accessGrant: 'UntilDate', accessUntil: '2027-12-15T00:00:00Z', endedOn: null })).toBe('12/15/2027');
    expect(describeGrant({ accessGrant: 'None', accessUntil: null, endedOn: null })).toBe('Record Only');
  });
});
