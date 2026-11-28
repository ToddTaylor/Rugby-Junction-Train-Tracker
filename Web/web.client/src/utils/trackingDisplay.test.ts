import { describe, expect, it } from 'vitest';
import { buildTrackingLookup, findMapPinForTrackedPin, sameTrackedPins, trackedPinNeedsRefresh } from './trackingDisplay';
import { propsEqualWithShallowPin } from './shallowEqual';
import type { MapPin } from '../types/MapPin';
import type { TrackedPin } from '../services/trackedPins';

const tracked = (id: string, extra: Partial<TrackedPin> = {}): TrackedPin => ({ id, color: '#f00', expires: 1, ...extra });
const mapPin = (id: string, shareCode?: string) => ({ id, shareCode }) as MapPin;

describe('buildTrackingLookup', () => {
  it('marks a train tracked, with its color and symbol, when a tracked pin has its ID', () => {
    const lookup = buildTrackingLookup([tracked('5', { color: '#0f0', symbol: 'M342' })]);

    expect(lookup(mapPin('5'))).toEqual({ isTracked: true, trackColor: '#0f0', trackedSymbol: 'M342' });
  });

  it('takes only the symbol from a tracked pin matched by share code', () => {
    const lookup = buildTrackingLookup([tracked('9', { shareCode: 'ABC', symbol: 'Q119' })]);

    expect(lookup(mapPin('5', 'ABC'))).toEqual({ isTracked: false, trackColor: undefined, trackedSymbol: 'Q119' });
  });

  it('uses the first tracked pin when two share an ID', () => {
    const lookup = buildTrackingLookup([tracked('5', { color: '#111' }), tracked('5', { color: '#222' })]);

    expect(lookup(mapPin('5')).trackColor).toBe('#111');
  });

  it('reports an untracked train as not tracked', () => {
    expect(buildTrackingLookup([])(mapPin('5'))).toEqual({ isTracked: false, trackColor: undefined, trackedSymbol: undefined });
  });
});

describe('sameTrackedPins', () => {
  it('treats lists with the same data as the same', () => {
    expect(sameTrackedPins([tracked('1')], [tracked('1')])).toBe(true);
  });

  it('notices a changed field', () => {
    expect(sameTrackedPins([tracked('1')], [tracked('1', { symbol: 'X' })])).toBe(false);
  });
});

describe('propsEqualWithShallowPin', () => {
  const addresses = [{ addressID: 1, source: 'EOT' }];

  it('treats a rebuilt pin with the same fields as equal', () => {
    expect(propsEqualWithShallowPin({ pin: { id: '1', addresses }, size: 20 }, { pin: { id: '1', addresses }, size: 20 })).toBe(true);
  });

  it('notices a changed pin field', () => {
    expect(propsEqualWithShallowPin({ pin: { id: '1', direction: 'N' } }, { pin: { id: '1', direction: 'S' } })).toBe(false);
  });

  it('notices a changed prop other than the pin', () => {
    expect(propsEqualWithShallowPin({ pin: { id: '1' }, size: 20 }, { pin: { id: '1' }, size: 22 })).toBe(false);
  });
});

const livePin = (id: string, extra: Partial<MapPin> = {}) =>
  ({ id, beaconID: '1', subdivisionID: '4', lastUpdate: '2026-11-28T12:00:00Z', ...extra }) as MapPin;
const eot = (addressID: number) => ({ addressID, source: 'EOT' });

describe('findMapPinForTrackedPin', () => {
  it('prefers the map pin with the tracked ID over an earlier pin sharing an address', () => {
    const trackedPin = tracked('7', { addresses: [{ id: '500', source: 'EOT' }] });
    const stale = livePin('3', { beaconID: '1', addresses: [eot(500)], lastUpdate: '2026-11-28T11:00:00Z' });
    const moved = livePin('7', { beaconID: '2', addresses: [eot(500)] });

    expect(findMapPinForTrackedPin(trackedPin, [stale, moved])).toBe(moved);
  });

  it('falls back to a pin with the same share code', () => {
    const byShareCode = livePin('9', { shareCode: 'ABC' });

    expect(findMapPinForTrackedPin(tracked('7', { shareCode: 'ABC' }), [livePin('3'), byShareCode])).toBe(byShareCode);
  });

  it('falls back to the most recently updated pin sharing an address', () => {
    const trackedPin = tracked('7', { addresses: [{ id: '500', source: 'EOT' }] });
    const older = livePin('3', { addresses: [eot(500)], lastUpdate: '2026-11-28T11:00:00Z' });
    const newer = livePin('4', { addresses: [eot(500)], lastUpdate: '2026-11-28T12:00:00Z' });

    expect(findMapPinForTrackedPin(trackedPin, [older, newer])).toBe(newer);
  });

  it('finds nothing when no pin matches', () => {
    expect(findMapPinForTrackedPin(tracked('7'), [livePin('3')])).toBeUndefined();
  });
});

describe('trackedPinNeedsRefresh', () => {
  it('treats numeric IDs from the server as equal to the saved string IDs', () => {
    const pin = { ...livePin('7'), beaconID: 1, subdivisionID: 4 } as unknown as MapPin;

    expect(trackedPinNeedsRefresh(tracked('7', { lastBeaconID: '1', lastSubdivisionID: '4' }), pin)).toBe(false);
  });

  it('reports a move to another beacon', () => {
    const pin = { ...livePin('7'), beaconID: 2, subdivisionID: 4 } as unknown as MapPin;

    expect(trackedPinNeedsRefresh(tracked('7', { lastBeaconID: '1', lastSubdivisionID: '4' }), pin)).toBe(true);
  });
});
