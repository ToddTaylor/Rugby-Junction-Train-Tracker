import L from 'leaflet';
import type { Beacon } from '../types/Beacon';
import type { MapPin } from '../types/MapPin';
import type { BeaconSegment, TrackPoint, TrainBetweenBeacons } from '../types/TrainsBetweenBeacons';
import { getArrowRotation } from './trainDirection';

/** Where the trains of a group are, which decides how they are drawn. */
export type TrainGroupKind =
    /** On the track between two beacons. */
    | 'segment'
    /** Past a junction, on the way to one of several beacons. */
    | 'junction'
    /** Past the last beacon of the railroad. */
    | 'pastLast'
    /** Heard at one beacon only, so the direction is not known. */
    | 'unknown';

/** Trains drawn as one pin, because nothing is known that tells their locations apart. */
export interface TrainGroup {
    /** Stays the same while the trains on that stretch come and go, so an open popup stays open. */
    key: string;
    kind: TrainGroupKind;
    /** Longest unheard first, which is the one that should arrive first. */
    trains: TrainBetweenBeacons[];
    /** The track to light, each leading away from the beacon that heard the first train. Empty at a beacon. */
    paths: TrackPoint[][];
    /** The stretch the pin stands for: a path, or one point at a beacon. */
    pinPath: TrackPoint[];
    /** Every train goes the way the paths run. */
    oneWay: boolean;
    /** Every train may be standing still: overdue, or not moving when last heard. */
    dimmed: boolean;
    /** Names of the beacons ahead that are not hearing trains. */
    offlineBeacons: string[];
}

/**
 * The trains to draw: those whose normal pin is off the map. The server lists a train a little before its pin goes,
 * and hears of a new reading at the same time as the map, so its list can still hold a train that is back at a beacon.
 */
export function withoutNormalPin(
    trains: TrainBetweenBeacons[],
    mapPins: MapPin[],
    displayedPins: MapPin[]
): TrainBetweenBeacons[] {
    if (trains.length === 0) return trains;
    const displayed = new Set(displayedPins.map(pin => String(pin.id)));
    const pinsById = new Map(mapPins.map(pin => [String(pin.id), pin]));
    return trains.filter(train => {
        const id = String(train.mapPinID);
        const pin = pinsById.get(id);
        return !displayed.has(id) && !(pin && Date.parse(pin.lastUpdate) > Date.parse(train.lastUpdate));
    });
}

/** Groups trains by the stretch of track they are on. A train whose track or beacon is not loaded is left out. */
export function groupTrains(
    trains: TrainBetweenBeacons[],
    segments: BeaconSegment[],
    beacons: Beacon[]
): TrainGroup[] {
    const segmentsById = new Map(segments.map(segment => [segment.id, segment]));
    const beaconsById = new Map<string, Beacon>();
    const online = new Set<string>();
    for (const beacon of beacons) {
        const id = String(beacon.beaconID);
        if (!beaconsById.has(id)) beaconsById.set(id, beacon);
        if (beacon.online) online.add(id);
    }

    const placed = new Map<string, TrainGroup>();
    const oldestFirst = [...trains].sort((a, b) => Date.parse(a.lastUpdate) - Date.parse(b.lastUpdate));
    for (const train of oldestFirst) {
        const place = placeTrain(train, segmentsById, beaconsById);
        if (!place) continue;

        const group = placed.get(place.key) ?? { ...place, trains: [], oneWay: true, dimmed: true, offlineBeacons: [] };
        placed.set(place.key, group);
        group.trains.push(train);
        group.oneWay &&= train.beaconID === group.trains[0].beaconID;
        group.dimmed &&= train.status === 'Overdue' || (train.reportedStopped && train.status !== 'DirectionUnknown');
        for (const next of train.nextBeacons) {
            // A beacon that is not loaded says nothing about its status.
            const id = String(next.beaconID);
            if (beaconsById.has(id) && !online.has(id) && !group.offlineBeacons.includes(next.beaconName)) {
                group.offlineBeacons.push(next.beaconName);
            }
        }
    }
    return [...placed.values()].sort((a, b) => a.key.localeCompare(b.key));
}

type Place = Pick<TrainGroup, 'key' | 'kind' | 'paths' | 'pinPath'>;

function placeTrain(
    train: TrainBetweenBeacons,
    segmentsById: Map<string, BeaconSegment>,
    beaconsById: Map<string, Beacon>
): Place | null {
    if (train.status === 'DirectionUnknown') {
        const beacon = beaconsById.get(String(train.beaconID));
        if (!beacon) return null;
        return { key: `unknown:${train.beaconID}`, kind: 'unknown', paths: [], pinPath: [[beacon.latitude, beacon.longitude]] };
    }

    if (train.status === 'PastLastBeacon') {
        const path = train.aheadPath;
        if (!path || path.length < 2) return null;
        // A railroad's only beacon has track on both sides, so the end tells the two ways apart.
        return { key: `pastLast:${train.beaconID}:${path[path.length - 1].join(',')}`, kind: 'pastLast', paths: [path], pinPath: path };
    }

    const ahead = train.nextBeacons
        .map(next => segmentsById.get(next.segmentID))
        .filter((segment): segment is BeaconSegment => !!segment && segment.path.length >= 2);
    if (ahead.length === 0 || ahead.length !== train.nextBeacons.length) return null;

    const paths = ahead.map(segment => segment.fromBeaconID === train.beaconID ? segment.path : [...segment.path].reverse());
    if (paths.length === 1) {
        return { key: `segment:${ahead[0].id}`, kind: 'segment', paths, pinPath: paths[0] };
    }
    return {
        key: `junction:${train.beaconID}:${ahead.map(segment => segment.id).sort().join('+')}`,
        kind: 'junction',
        paths,
        pinPath: sharedStart(paths),
    };
}

/** The part all paths have in common, from their shared first point to where they part. */
function sharedStart(paths: TrackPoint[][]): TrackPoint[] {
    const [first, ...others] = paths;
    let shared = 1;
    while (shared < first.length && others.every(path =>
        path[shared] && path[shared][0] === first[shared][0] && path[shared][1] === first[shared][1])) {
        shared++;
    }
    return first.slice(0, shared);
}

// ---- Geometry, in the pixels of one zoom level ----

function project(point: TrackPoint, zoom: number): L.Point {
    return L.CRS.EPSG3857.latLngToPoint(L.latLng(point[0], point[1]), zoom);
}

function unproject(point: L.Point, zoom: number): TrackPoint {
    const latLng = L.CRS.EPSG3857.pointToLatLng(point, zoom);
    return [latLng.lat, latLng.lng];
}

/** How far to each side the track counts for the bearing of a pin, so its arrow fits the line it covers. */
const BEARING_REACH_PX = 10;

/** A path that can be measured and cut by distance along it, in pixels. */
class PixelPath {
    readonly points: L.Point[];
    /** The distance from the start to each point. */
    private readonly distances: number[] = [0];

    constructor(path: TrackPoint[], private readonly zoom: number) {
        this.points = path.map(point => project(point, zoom));
        for (let i = 1; i < this.points.length; i++) {
            this.distances.push(this.distances[i - 1] + this.points[i].distanceTo(this.points[i - 1]));
        }
    }

    get length(): number {
        return this.distances[this.distances.length - 1];
    }

    at(distance: number): L.Point {
        const next = this.distances.findIndex(d => d >= distance);
        if (next < 0) return this.points[this.points.length - 1];
        if (next === 0) return this.points[0];
        const step = this.distances[next] - this.distances[next - 1];
        const part = step === 0 ? 0 : (distance - this.distances[next - 1]) / step;
        const [a, b] = [this.points[next - 1], this.points[next]];
        return L.point(a.x + (b.x - a.x) * part, a.y + (b.y - a.y) * part);
    }

    /** The bearing of the path at the place closest to a point, in whole degrees, or null for a path with no length. */
    bearingNear(point: L.Point): number | null {
        if (this.length === 0) return null;
        let [closest, best] = [0, Infinity];
        for (let i = 1; i < this.points.length; i++) {
            const [a, b] = [this.points[i - 1], this.points[i]];
            const length = this.distances[i] - this.distances[i - 1];
            if (length === 0) continue;
            const part = Math.min(1, Math.max(0, ((point.x - a.x) * (b.x - a.x) + (point.y - a.y) * (b.y - a.y)) / length ** 2));
            const distance = point.distanceTo(L.point(a.x + (b.x - a.x) * part, a.y + (b.y - a.y) * part));
            if (distance < best) {
                [closest, best] = [this.distances[i - 1] + part * length, distance];
            }
        }
        const [before, after] = [this.at(Math.max(0, closest - BEARING_REACH_PX)), this.at(closest + BEARING_REACH_PX)];
        return (Math.round(Math.atan2(after.x - before.x, before.y - after.y) * 180 / Math.PI) + 360) % 360;
    }

    cut(from: number, to: number): TrackPoint[] {
        const between = this.points.filter((_, i) => this.distances[i] > from && this.distances[i] < to);
        return [this.at(from), ...between, this.at(to)].map(point => unproject(point, this.zoom));
    }
}

/** The path without its first and last pixels, so lit track stops short of the beacon dots. Short paths stay whole. */
export function trimPath(path: TrackPoint[], zoom: number, startPx: number, endPx: number): TrackPoint[] {
    const pixels = new PixelPath(path, zoom);
    return pixels.length < 2 * (startPx + endPx) ? path : pixels.cut(startPx, pixels.length - endPx);
}

/** The path cut into equal pieces, so each can be fainter than the one before. */
export function splitPath(path: TrackPoint[], zoom: number, pieces: number): TrackPoint[][] {
    const pixels = new PixelPath(path, zoom);
    const length = pixels.length / pieces;
    return Array.from({ length: pieces }, (_, i) => pixels.cut(i * length, (i + 1) * length));
}

const CHEVRON_SPACING_PX = 90;
const CHEVRON_MAX = 200;
const CHEVRON_ARM_PX = 6;

/** Arrowheads along a path, pointing the way it runs. Each is a short line of three points. */
export function chevronsAlong(path: TrackPoint[], zoom: number, pin: TrackPoint, pinSizePx: number): TrackPoint[][] {
    const pixels = new PixelPath(path, zoom);
    const pairs = Math.floor(pixels.length / (2 * CHEVRON_SPACING_PX));
    // Too short for the usual spacing: one on each side of the pin, if there is room.
    const count = pairs > 0 ? Math.min(2 * pairs, CHEVRON_MAX) : pixels.length >= 3 * pinSizePx ? 2 : 0;
    const pinPoint = project(pin, zoom);

    const chevrons: TrackPoint[][] = [];
    for (let i = 0; i < count; i++) {
        const distance = pixels.length * (i + 0.5) / count;
        const tip = pixels.at(distance);
        if (tip.distanceTo(pinPoint) < pinSizePx * 0.75) continue;
        const before = pixels.at(distance - CHEVRON_ARM_PX);
        const after = pixels.at(distance + CHEVRON_ARM_PX);
        const angle = Math.atan2(after.y - before.y, after.x - before.x);
        const arm = (turn: number) => unproject(L.point(
            tip.x - CHEVRON_ARM_PX * Math.cos(angle + turn) * Math.SQRT2,
            tip.y - CHEVRON_ARM_PX * Math.sin(angle + turn) * Math.SQRT2), zoom);
        chevrons.push([arm(Math.PI / 4), unproject(tip, zoom), arm(-Math.PI / 4)]);
    }
    return chevrons;
}

// Where along its stretch a pin may go, best first. A train could be anywhere on it, so moving the pin along to
// clear another one is no less true.
const PIN_POSITIONS: Record<TrainGroupKind, number[]> = {
    segment: [0.5, 0.42, 0.58, 0.34, 0.66, 0.26, 0.74],
    junction: [1, 0.8, 0.6, 0.4],
    pastLast: [0.35, 0.5, 0.2, 0.65],
    unknown: [0],
};

/**
 * Where to put each group's pin at a zoom level: on its stretch of track, or beside its beacon, clear of the normal
 * pins and of each other where there is room.
 */
export function placePins(
    groups: TrainGroup[],
    normalPins: Pick<MapPin, 'latitude' | 'longitude'>[],
    zoom: number,
    sizePx: number
): Map<string, TrackPoint> {
    const spacing = sizePx + 2; // the gap between normal pins at one beacon
    const taken = normalPins.map(pin => project([pin.latitude, pin.longitude], zoom));
    const isClear = (point: L.Point) => taken.every(other => other.distanceTo(point) >= spacing - 0.5);

    // The places level with a point that just touch a pin already there, nearest first. Normal pins are centered on
    // their beacon as a row, so the next free place is a whole or a half step away, depending on how many there are.
    const beside = (point: L.Point) => taken
        .filter(other => Math.abs(other.y - point.y) < spacing)
        .flatMap(other => {
            const step = Math.sqrt(spacing ** 2 - (other.y - point.y) ** 2);
            return [L.point(other.x + step, point.y), L.point(other.x - step, point.y)];
        })
        .sort((a, b) => Math.abs(a.x - point.x) - Math.abs(b.x - point.x));

    const positions = new Map<string, TrackPoint>();
    for (const group of groups) {
        const path = new PixelPath(group.pinPath, zoom);
        const along = PIN_POSITIONS[group.kind].map(part => path.at(path.length * part));
        const point = along.find(isClear) ?? beside(along[0]).find(isClear) ?? along[0];
        taken.push(point);
        positions.set(group.key, unproject(point, zoom));
    }
    return positions;
}

/**
 * Which ways the arrows of a group's pin point, in degrees clockwise from north: along the track where the pin is.
 * Trains going opposite ways on one stretch give two. Empty when the direction is not known.
 */
export function pinRotations(group: TrainGroup, pin: TrackPoint, zoom: number): number[] {
    if (group.kind === 'unknown') return [];
    const along = new PixelPath(group.pinPath, zoom).bearingNear(project(pin, zoom));
    if (along === null) {
        // Too little track to tell, as when two lines part right at a beacon.
        const rotation = getArrowRotation(group.trains[0].heading, group.trains[0].direction);
        return rotation === null ? [] : [rotation];
    }
    return group.oneWay ? [along] : [along, (along + 180) % 360].sort((a, b) => a - b);
}

// ---- Popup text ----

/** "Between Lomira and Fond du Lac", "3 trains between ...". */
export function describePlace(group: TrainGroup): string {
    const train = group.trains[0];
    const count = group.trains.length;
    const subject = (one: string, many: string) => count === 1 ? one : `${count} trains ${many}`;
    switch (group.kind) {
        case 'segment': return `${subject('Between', 'between')} ${train.beaconName} and ${train.nextBeacons[0].beaconName}`;
        case 'junction':
        case 'pastLast': return `${subject('Past', 'past')} ${train.beaconName}`;
        case 'unknown': return `${subject('Last heard', 'last heard')} at ${train.beaconName}`;
    }
}

/** What is and is not known about where the group's trains are. */
export function describeCertainty(group: TrainGroup): string {
    switch (group.kind) {
        case 'segment': return 'Exact location unknown.';
        case 'junction': return 'On one of the lit tracks. Exact location unknown.';
        case 'pastLast': return 'No antenna ahead. Exact location unknown.';
        case 'unknown': return 'Direction unknown. May have left since.';
    }
}

/** "9 min ago", "1 h 5 min ago". */
export function formatAge(lastUpdate: string, now: number): string {
    const minutes = Math.max(0, Math.floor((now - Date.parse(lastUpdate)) / 60_000));
    const hours = Math.floor(minutes / 60);
    return hours === 0 ? `${minutes} min ago` : `${hours} h ${minutes % 60} min ago`;
}

/** "Next: Fond du Lac, 14 miles from Lomira", or null when no beacon is known to be ahead. */
export function describeNext(train: TrainBetweenBeacons): string | null {
    if (train.nextBeacons.length === 0) return null;
    const names = train.nextBeacons.map(next => next.beaconName);
    if (names.length > 1) return `Next: ${names.slice(0, -1).join(', ')} or ${names[names.length - 1]}`;
    const miles = Math.round(train.nextBeacons[0].miles);
    return `Next: ${names[0]}, ${miles} ${miles === 1 ? 'mile' : 'miles'} from ${train.beaconName}`;
}
