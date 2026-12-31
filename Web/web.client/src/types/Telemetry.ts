export type Telemetry = {
    id: string;
    beaconID: number;
    beaconName: string;
    addressID: number;
    trainID: number;
    moving: boolean;
    source: string;
    createdAt: string;
    lastUpdate: string;
    discarded: boolean;
    discardReason?: string | null;
    // A message about a reading that was not discarded, such as a map pin merge it caused.
    note?: string | null;
    // Map pin (train) the reading was applied to; differs between trains sharing an address ID.
    mapPinID?: number | null;
};
