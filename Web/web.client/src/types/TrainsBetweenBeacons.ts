/** A [latitude, longitude] point. */
export type TrackPoint = [number, number];

/** Why a train that has not been heard for a few minutes is still shown. The server decides. */
export type TrainBetweenBeaconsStatus =
    | 'BetweenBeacons'
    /** It should have reached a beacon ahead by now, so it may have stopped. */
    | 'Overdue'
    /** No beacon of its railroad is ahead. */
    | 'PastLastBeacon'
    /** It has been heard at one beacon only, so it is shown there. */
    | 'DirectionUnknown';

export type NextBeacon = {
    beaconID: number;
    beaconName: string;
    /** The BeaconSegment that leads there. */
    segmentID: string;
    miles: number;
};

export type TrainBetweenBeacons = {
    mapPinID: number;
    shareCode?: string | null;
    railroad: string;
    /** The beacon that heard the train last. */
    beaconID: number;
    beaconName: string;
    subdivisionID: number;
    /** Timetable direction (N, S, E or W), shown as text. */
    direction: string | null;
    /** Compass bearing of the track, for the arrow only. */
    heading?: number | null;
    isLocal: boolean;
    /** When the train was last heard (UTC). */
    lastUpdate: string;
    status: TrainBetweenBeaconsStatus;
    /** Its last reading said it was not moving. It has probably left since, but may still be at that beacon. */
    reportedStopped: boolean;
    /** The beacons it may reach next. More than one past a junction. */
    nextBeacons: NextBeacon[];
    /** For PastLastBeacon, the track leading away from the beacon. */
    aheadPath: TrackPoint[] | null;
};

/** The track between two neighboring beacons. */
export type BeaconSegment = {
    id: string;
    fromBeaconID: number;
    toBeaconID: number;
    miles: number;
    path: TrackPoint[];
};

/** What the server pushes to open maps. */
export type TrainsBetweenBeaconsUpdate = {
    /** Changes when the segments do. A map that holds another version fetches them again. */
    segmentsVersion: string;
    trains: TrainBetweenBeacons[];
};

/** What a map fetches when it opens. */
export type TrainsBetweenBeaconsSnapshot = TrainsBetweenBeaconsUpdate & {
    segments: BeaconSegment[];
};
