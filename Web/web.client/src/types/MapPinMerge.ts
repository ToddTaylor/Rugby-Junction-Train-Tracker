export type MapPinMergeAddress = {
  addressID: number;
  dpuTrainID: number | null;
  source: string;
};

/** When both pins of a merge were first and last heard at one beacon. */
export type MapPinMergeEvidence = {
  beaconName: string;
  survivingFirstHeard: string;
  survivingLastHeard: string;
  removedFirstHeard: string;
  removedLastHeard: string;
};

export type MapPinMerge = {
  id: number;
  createdAt: string;
  kind: 'SingleTrack' | 'Movement';
  beaconName: string;
  subdivisionName: string;
  direction: string | null;
  survivingMapPinID: number;
  removedMapPinID: number;
  survivingAddresses: MapPinMergeAddress[];
  removedAddresses: MapPinMergeAddress[];
  /** Empty for a single-track merge. */
  evidence: MapPinMergeEvidence[];
};

export type MapPinMergePage = {
  items: MapPinMerge[];
  totalCount: number;
};

export type MapPinMergeSettings = {
  movementMergeEnabled: boolean;
};
