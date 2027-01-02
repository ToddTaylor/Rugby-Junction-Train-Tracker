import { Address } from './Address';

export type MapPin = {
    id: string;
    shareCode?: string;
    addresses?: Address[];
    hasDpu?: boolean;
    addressSourceTypes?: string[];
    /** Source type of the address heard most recently. */
    activeSourceType?: string | null;
    beaconID: string;
    beaconName: string;
    latitude: number;
    longitude: number;
    milepost: number;
    /** Timetable direction (N, S, E or W), shown as text. */
    direction: string | null;
    /** Compass bearing of the track, for the arrow only. */
    heading?: number | null;
    moving: Boolean;
    isLocal: boolean;
    railroad: string;
    subdivision: string;
    subdivisionID: string;
    lastUpdate: string;
};
