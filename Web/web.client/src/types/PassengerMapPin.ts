export type PassengerMapPin = {
  id: number;
  provider: string;
  routeName: string;
  trainNum: string;
  trainId: string;
  heading: string;
  latitude: number;
  longitude: number;
  velocity: number;
  /** When the train reported its GPS position. */
  updatedAt: string;
  /**
   * The track ahead of the train as [latitude, longitude] pairs, starting at the reported position moved onto
   * the track. Empty when the server does not know the route's track.
   */
  pathAhead?: [number, number][] | null;
  isStale: boolean;
  createdAt: string;
  lastUpdate: string;
};
