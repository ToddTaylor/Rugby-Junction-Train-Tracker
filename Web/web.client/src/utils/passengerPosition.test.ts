import { describe, expect, it } from 'vitest';
import {
  MAX_ESTIMATE_SECONDS,
  MAX_STRAIGHT_LINE_ESTIMATE_SECONDS,
  distanceMiles,
  estimatePassengerPosition,
  formatReportAge,
  pointAlongPath,
} from './passengerPosition';
import type { PassengerMapPin } from '../types/PassengerMapPin';

const REPORTED_AT = Date.parse('2026-12-20T16:50:00Z');

// A straight track running east along latitude 43, about 50 miles long.
const EAST_PATH: [number, number][] = [[43, -88], [43, -87.5], [43, -87]];

const pin = (extra: Partial<PassengerMapPin> = {}): PassengerMapPin => ({
  id: 1,
  provider: 'Amtrak',
  routeName: 'Hiawatha',
  trainNum: '331',
  trainId: '331-20',
  heading: 'Eastbound',
  latitude: 43.001,
  longitude: -88,
  velocity: 60,
  updatedAt: new Date(REPORTED_AT).toISOString(),
  pathAhead: EAST_PATH,
  isStale: false,
  createdAt: '',
  lastUpdate: '',
  ...extra,
});

const minutes = (m: number) => REPORTED_AT + m * 60_000;

describe('pointAlongPath', () => {
  it('walks across path points', () => {
    const firstLeg = distanceMiles(43, -88, 43, -87.5);
    const [lat, lon] = pointAlongPath(EAST_PATH, firstLeg + 1);

    expect(lat).toBeCloseTo(43, 6);
    expect(distanceMiles(43, -87.5, lat, lon)).toBeCloseTo(1, 3);
  });

  it('stops at the end of the path', () => {
    expect(pointAlongPath(EAST_PATH, 500)).toEqual([43, -87]);
  });
});

describe('estimatePassengerPosition', () => {
  it('starts at the reported position moved onto the track', () => {
    const position = estimatePassengerPosition(pin(), REPORTED_AT);

    expect(position).toEqual({ latitude: 43, longitude: -88, estimated: false, reportAgeSeconds: 0 });
  });

  it('moves the train along the track at its reported speed', () => {
    const position = estimatePassengerPosition(pin(), minutes(2));

    expect(position.estimated).toBe(true);
    expect(position.reportAgeSeconds).toBe(120);
    expect(position.latitude).toBeCloseTo(43, 6);
    expect(distanceMiles(43, -88, position.latitude, position.longitude)).toBeCloseTo(2, 3);
  });

  it('stops moving the train after the longest estimate', () => {
    const atLimit = estimatePassengerPosition(pin({ velocity: 30 }), minutes(MAX_ESTIMATE_SECONDS / 60));
    const later = estimatePassengerPosition(pin({ velocity: 30 }), minutes(MAX_ESTIMATE_SECONDS / 60 + 4));

    expect(later.latitude).toBe(atLimit.latitude);
    expect(later.longitude).toBe(atLimit.longitude);
    expect(later.reportAgeSeconds).toBe(MAX_ESTIMATE_SECONDS + 240);
  });

  it('does not run past the end of the path, such as the next station', () => {
    const toStation: [number, number][] = [[43, -88], [43, -87.99]];
    const position = estimatePassengerPosition(pin({ pathAhead: toStation }), minutes(5));

    expect(position.longitude).toBe(-87.99);
  });

  it('keeps a stopped train where it reported', () => {
    const position = estimatePassengerPosition(pin({ velocity: 0 }), minutes(3));

    expect(position).toMatchObject({ latitude: 43, longitude: -88, estimated: false });
  });

  it('does not move a train whose report is in the future of this clock', () => {
    const position = estimatePassengerPosition(pin(), minutes(-1));

    expect(position).toMatchObject({ latitude: 43, longitude: -88, estimated: false, reportAgeSeconds: 0 });
  });

  it('marks a one-point path as not estimated, since there is no track ahead to follow', () => {
    const position = estimatePassengerPosition(pin({ pathAhead: [[43, -88]] }), minutes(2));

    expect(position).toMatchObject({ latitude: 43, longitude: -88, estimated: false });
  });

  describe('without a track', () => {
    it('moves the train in a straight line along its heading', () => {
      const position = estimatePassengerPosition(pin({ pathAhead: [], heading: 'Northbound' }), minutes(1));

      expect(position.estimated).toBe(true);
      expect(position.longitude).toBeCloseTo(-88, 6);
      expect(position.latitude).toBeGreaterThan(43.001);
      expect(distanceMiles(43.001, -88, position.latitude, position.longitude)).toBeCloseTo(1, 3);
    });

    it('stops sooner than along a track', () => {
      const atLimit = estimatePassengerPosition(pin({ pathAhead: null }), minutes(MAX_STRAIGHT_LINE_ESTIMATE_SECONDS / 60));
      const later = estimatePassengerPosition(pin({ pathAhead: null }), minutes(MAX_STRAIGHT_LINE_ESTIMATE_SECONDS / 60 + 2));

      expect(later.longitude).toBe(atLimit.longitude);
    });

    it('keeps the train where it reported when the heading is unknown', () => {
      const position = estimatePassengerPosition(pin({ pathAhead: undefined, heading: 'Unknown' }), minutes(2));

      expect(position).toMatchObject({ latitude: 43.001, longitude: -88, estimated: false });
    });
  });
});

describe('formatReportAge', () => {
  it('shows seconds under a minute and whole minutes after', () => {
    expect(formatReportAge(42.4)).toBe('42 sec');
    expect(formatReportAge(150)).toBe('2 min');
  });
});
