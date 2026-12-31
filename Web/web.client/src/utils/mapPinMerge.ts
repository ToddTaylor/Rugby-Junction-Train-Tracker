import { format, parseISO } from 'date-fns';
import { MapPinMerge, MapPinMergeAddress } from '../types/MapPinMerge';

const listIds = (ids: (number | null)[]) => [...new Set(ids)].join(', ');

/** The devices of one pin, such as "HOT/EOT 84976; DPU train 112". */
export function describeDevices(addresses: MapPinMergeAddress[]): string {
  const hotEot = addresses.filter((a) => a.source !== 'DPU');
  const dpus = addresses.filter((a) => a.source === 'DPU');
  return [
    hotEot.length > 0 && `HOT/EOT ${listIds(hotEot.map((a) => a.addressID))}`,
    dpus.length > 0 && `DPU train ${listIds(dpus.map((a) => a.dpuTrainID))}`,
  ].filter(Boolean).join('; ');
}

function timeRange(first: string, last: string): string {
  const from = format(parseISO(first), 'HH:mm:ss');
  const to = format(parseISO(last), 'HH:mm:ss');
  return from === to ? from : `${from}–${to}`;
}

/** Why the pins were combined, one line per beacon, in the browser's time zone. */
export function describeEvidence(merge: MapPinMerge): string[] {
  if (merge.kind === 'SingleTrack') {
    return ['Both pins were at this single-track beacon at the same time.'];
  }
  return merge.evidence.map((e) =>
    `${e.beaconName}: kept pin heard ${timeRange(e.survivingFirstHeard, e.survivingLastHeard)}, ` +
    `combined pin heard ${timeRange(e.removedFirstHeard, e.removedLastHeard)}`);
}
