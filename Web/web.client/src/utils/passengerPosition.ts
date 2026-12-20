import type { PassengerMapPin } from '../types/PassengerMapPin';

/**
 * Amtrak trains report their GPS position every few minutes, and Amtraker passes it on about every 3 minutes,
 * so a report is often 2 to 7 minutes old. Between reports the map moves the pin forward at the reported speed, along the track ahead
 * (`pathAhead`, from the server) or, when the track is unknown, in a straight line along the heading.
 */

/** The estimate stops moving the pin this long after the report, so a train that stopped is not run on far. */
export const MAX_ESTIMATE_SECONDS = 10 * 60;

/** Without a track to follow, a straight line drifts off curves quickly, so it is used for less time. */
export const MAX_STRAIGHT_LINE_ESTIMATE_SECONDS = 3 * 60;

/** How often the map moves estimated pins. */
export const ESTIMATE_TICK_MS = 2000;

const EARTH_RADIUS_MILES = 3958.8;

export type PassengerPosition = {
  latitude: number;
  longitude: number;
  /** True when the pin was moved from the reported position. */
  estimated: boolean;
  /** Seconds since the train reported its position, 0 or more. */
  reportAgeSeconds: number;
};

const HEADING_BEARINGS: Record<string, number> = {
  NORTHBOUND: 0,
  NORTHEASTBOUND: 45,
  EASTBOUND: 90,
  SOUTHEASTBOUND: 135,
  SOUTHBOUND: 180,
  SOUTHWESTBOUND: 225,
  WESTBOUND: 270,
  NORTHWESTBOUND: 315,
};

function toRadians(degrees: number): number {
  return degrees * Math.PI / 180;
}

export function distanceMiles(lat1: number, lon1: number, lat2: number, lon2: number): number {
  const dLat = toRadians(lat2 - lat1);
  const dLon = toRadians(lon2 - lon1);
  const a = Math.sin(dLat / 2) ** 2
    + Math.cos(toRadians(lat1)) * Math.cos(toRadians(lat2)) * Math.sin(dLon / 2) ** 2;
  return EARTH_RADIUS_MILES * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
}

/** The point `miles` along `path`, or its last point when the path is shorter. */
export function pointAlongPath(path: [number, number][], miles: number): [number, number] {
  let remaining = Math.max(0, miles);
  for (let i = 1; i < path.length; i++) {
    const [aLat, aLon] = path[i - 1];
    const [bLat, bLon] = path[i];
    const segment = distanceMiles(aLat, aLon, bLat, bLon);
    if (segment >= remaining) {
      const t = segment === 0 ? 0 : remaining / segment;
      return [aLat + t * (bLat - aLat), aLon + t * (bLon - aLon)];
    }
    remaining -= segment;
  }
  return path[path.length - 1];
}

function pointOnBearing(lat: number, lon: number, bearingDegrees: number, miles: number): [number, number] {
  const angular = miles / EARTH_RADIUS_MILES;
  const bearing = toRadians(bearingDegrees);
  const lat1 = toRadians(lat);
  const lon1 = toRadians(lon);
  const lat2 = Math.asin(Math.sin(lat1) * Math.cos(angular) + Math.cos(lat1) * Math.sin(angular) * Math.cos(bearing));
  const lon2 = lon1 + Math.atan2(
    Math.sin(bearing) * Math.sin(angular) * Math.cos(lat1),
    Math.cos(angular) - Math.sin(lat1) * Math.sin(lat2));
  return [lat2 * 180 / Math.PI, lon2 * 180 / Math.PI];
}

function validPath(pin: PassengerMapPin): [number, number][] | null {
  const path = pin.pathAhead;
  if (!Array.isArray(path) || path.length === 0) {
    return null;
  }
  const valid = path.every(p => Array.isArray(p) && p.length >= 2 && Number.isFinite(p[0]) && Number.isFinite(p[1]));
  return valid ? path : null;
}

/** Where to draw the train at `nowMs`. */
export function estimatePassengerPosition(pin: PassengerMapPin, nowMs: number): PassengerPosition {
  const reportedMs = Date.parse(pin.updatedAt);
  const reportAgeSeconds = Number.isFinite(reportedMs) ? Math.max(0, (nowMs - reportedMs) / 1000) : 0;
  const path = validPath(pin);

  // The first point of the path is the reported position moved onto the track.
  const start: [number, number] = path ? path[0] : [pin.latitude, pin.longitude];
  const atReport = { latitude: start[0], longitude: start[1], estimated: false, reportAgeSeconds };

  if (!(pin.velocity > 0) || reportAgeSeconds === 0) {
    return atReport;
  }

  if (path) {
    const seconds = Math.min(reportAgeSeconds, MAX_ESTIMATE_SECONDS);
    const [latitude, longitude] = pointAlongPath(path, pin.velocity * seconds / 3600);
    return { latitude, longitude, estimated: path.length > 1, reportAgeSeconds };
  }

  const bearing = HEADING_BEARINGS[(pin.heading || '').toUpperCase()];
  if (bearing === undefined) {
    return atReport;
  }

  const seconds = Math.min(reportAgeSeconds, MAX_STRAIGHT_LINE_ESTIMATE_SECONDS);
  const [latitude, longitude] = pointOnBearing(start[0], start[1], bearing, pin.velocity * seconds / 3600);
  return { latitude, longitude, estimated: true, reportAgeSeconds };
}

/** "45 sec" or "3 min", for how old the train's last report is. */
export function formatReportAge(seconds: number): string {
  if (seconds < 60) {
    return `${Math.round(seconds)} sec`;
  }
  return `${Math.floor(seconds / 60)} min`;
}
