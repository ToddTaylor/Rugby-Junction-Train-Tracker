/** The two directions the railroad's timetable uses on a subdivision, whichever way the track runs. */
export type TimetableDirection = 'NorthSouth' | 'EastWest';

export interface Subdivision {
  id: number;
  railroadID: number;
  railroad: string;
  dpuCapable: boolean;
  timetableDirection: TimetableDirection;
  name: string;
  localTrainAddressIDs?: string;
  createdAt: string;
  lastUpdate: string;
  custodianId?: number | null;
}

export interface CreateSubdivision {
  railroadID: number;
  dpuCapable: boolean;
  timetableDirection: TimetableDirection;
  name: string;
  localTrainAddressIDs?: string;
  custodianId?: number | null;
}

export interface UpdateSubdivision {
  id: number;
  railroadID: number;
  dpuCapable: boolean;
  timetableDirection: TimetableDirection;
  name: string;
  localTrainAddressIDs?: string;
  custodianId?: number | null;
}
