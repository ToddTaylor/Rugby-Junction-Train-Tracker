import { describe, expect, it } from 'vitest';
import { MapPinMerge } from '../types/MapPinMerge';
import { describeDevices, describeEvidence } from './mapPinMerge';

const merge: MapPinMerge = {
  id: 1, createdAt: '2026-12-31T12:20:00', kind: 'Movement', beaconName: 'Rugby Jct', subdivisionName: 'Waukesha', direction: 'N',
  survivingMapPinID: 10, removedMapPinID: 11, survivingAddresses: [], removedAddresses: [],
  evidence: [{
    beaconName: 'Sussex',
    survivingFirstHeard: '2026-12-31T12:00:00', survivingLastHeard: '2026-12-31T12:04:30',
    removedFirstHeard: '2026-12-31T12:01:00', removedLastHeard: '2026-12-31T12:01:00',
  }],
};

describe('describeDevices', () => {
  it('lists each HOT/EOT address and DPU train once', () => {
    expect(describeDevices([
      { addressID: 84976, dpuTrainID: null, source: 'HOT' },
      { addressID: 84976, dpuTrainID: null, source: 'EOT' },
      { addressID: 25535, dpuTrainID: 112, source: 'DPU' },
      { addressID: 25536, dpuTrainID: 112, source: 'DPU' },
    ])).toBe('HOT/EOT 84976; DPU train 112');
  });
});

describe('describeEvidence', () => {
  it('gives the times of both pins at each beacon', () => {
    expect(describeEvidence(merge)).toEqual(['Sussex: kept pin heard 12:00:00–12:04:30, combined pin heard 12:01:00']);
  });

  it('explains a single-track merge, which has no times', () => {
    expect(describeEvidence({ ...merge, kind: 'SingleTrack', evidence: [] })).toEqual(['Both pins were at this single-track beacon at the same time.']);
  });
});
