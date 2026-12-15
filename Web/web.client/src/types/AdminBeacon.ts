export interface AdminBeacon {
  id: number;
  ownerID: number;
  name: string;
  /** Two-letter postal abbreviation of the state, such as WI. */
  state: string;
  createdAt: string;
  lastUpdate: string;
  /** Web page with a read-only view of the beacon PC's desktop. Null when there is none or you may not see it. */
  remoteViewUrl?: string | null;
  beaconRailroads: BeaconRailroad[];
}

export interface BeaconRailroad {
  beaconID: number;
  beaconName: string;
  railroadID: number;
  railroadName: string;
  subdivisionID: number;
  subdivisionName: string;
  latitude: number;
  longitude: number;
  milepost: number;
  direction: string;
  online: boolean;
}

export interface CreateBeacon {
  ownerID: number;
  name: string;
  state: string;
  /** Blank or null removes it. */
  remoteViewUrl?: string | null;
}

export interface UpdateBeacon {
  id: number;
  ownerID: number;
  name: string;
  state: string;
  /** Blank or null removes it. */
  remoteViewUrl?: string | null;
}
