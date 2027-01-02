import { describe, expect, it } from 'vitest';
import L from 'leaflet';
import {
    chevronsAlong, describeCertainty, describeNext, describePlace, formatAge, groupTrains, pinRotations, placePins, splitPath, trimPath, withoutNormalPin
} from './trainsBetweenBeacons';
import type { Beacon } from '../types/Beacon';
import type { MapPin } from '../types/MapPin';
import type { BeaconSegment, TrackPoint, TrainBetweenBeacons } from '../types/TrainsBetweenBeacons';

const ZOOM = 10;
const SIZE = 26;

const beacon = (beaconID: number, beaconName: string, latitude: number, longitude: number, online = true) =>
    ({ beaconID: beaconID as unknown as string, beaconName, latitude, longitude, online } as Beacon);

// Lomira (24) and Fond du Lac (23) in a north-south line, and Junction City (17) with ways on to 21 and 25.
const beacons = [
    beacon(24, 'Lomira', 43.58, -88.44), beacon(23, 'Fond du Lac', 43.78, -88.44),
    beacon(17, 'Junction City', 44.59, -89.76), beacon(21, 'Amherst', 44.45, -89.29), beacon(25, 'Hewitt', 44.65, -90.1),
];
const segments: BeaconSegment[] = [
    { id: '1:23-24', fromBeaconID: 23, toBeaconID: 24, miles: 14.2, path: [[43.78, -88.44], [43.68, -88.44], [43.58, -88.44]] },
    { id: '1:17-21', fromBeaconID: 17, toBeaconID: 21, miles: 26, path: [[44.59, -89.76], [44.58, -89.75], [44.45, -89.29]] },
    { id: '1:17-25', fromBeaconID: 17, toBeaconID: 25, miles: 17, path: [[44.59, -89.76], [44.58, -89.75], [44.65, -90.1]] },
];

function train(mapPinID: number, overrides: Partial<TrainBetweenBeacons> = {}): TrainBetweenBeacons {
    return {
        mapPinID, shareCode: `CODE${mapPinID}`, railroad: 'CN', beaconID: 24, beaconName: 'Lomira', subdivisionID: 1,
        direction: 'N', isLocal: false, lastUpdate: '2027-01-01T12:00:00Z', status: 'BetweenBeacons', reportedStopped: false,
        nextBeacons: [{ beaconID: 23, beaconName: 'Fond du Lac', segmentID: '1:23-24', miles: 14.2 }],
        aheadPath: null, ...overrides,
    };
}
const southbound = (mapPinID: number, overrides: Partial<TrainBetweenBeacons> = {}) => train(mapPinID, {
    beaconID: 23, beaconName: 'Fond du Lac', direction: 'S',
    nextBeacons: [{ beaconID: 24, beaconName: 'Lomira', segmentID: '1:23-24', miles: 14.2 }], ...overrides,
});
const noDirection = (mapPinID: number) => train(mapPinID, { status: 'DirectionUnknown', direction: null, nextBeacons: [] });
const pastJunction = (mapPinID: number) => train(mapPinID, {
    beaconID: 17, beaconName: 'Junction City', direction: 'S',
    nextBeacons: [
        { beaconID: 21, beaconName: 'Amherst', segmentID: '1:17-21', miles: 26 },
        { beaconID: 25, beaconName: 'Hewitt', segmentID: '1:17-25', miles: 17 },
    ],
});
const pin = (id: number, lastUpdate: string) => ({ id: id as unknown as string, lastUpdate } as MapPin);
const pixels = ([lat, lng]: TrackPoint) => L.CRS.EPSG3857.latLngToPoint(L.latLng(lat, lng), ZOOM);
const distance = (a: TrackPoint, b: TrackPoint) => pixels(a).distanceTo(pixels(b));

describe('withoutNormalPin', () => {
    const trains = [train(1)];

    it('keeps a train whose pin has aged off the map', () => {
        expect(withoutNormalPin(trains, [pin(1, '2027-01-01T12:00:00Z')], [])).toEqual(trains);
        expect(withoutNormalPin(trains, [], [])).toEqual(trains);
    });

    it('leaves out a train whose normal pin is still shown', () => {
        const shown = pin(1, '2027-01-01T12:00:00Z');
        expect(withoutNormalPin(trains, [shown], [shown])).toEqual([]);
    });

    it('leaves out a train heard since the list was made', () => {
        expect(withoutNormalPin(trains, [pin(1, '2027-01-01T12:20:00Z')], [])).toEqual([]);
    });
});

describe('groupTrains', () => {
    it('runs the track from the last beacon to the next one', () => {
        const [group] = groupTrains([train(1)], segments, beacons);
        expect(group).toMatchObject({ key: 'segment:1:23-24', kind: 'segment', oneWay: true, dimmed: false, offlineBeacons: [] });
        expect(group.paths[0][0]).toEqual([43.58, -88.44]);
        expect(group.paths[0][2]).toEqual([43.78, -88.44]);
        expect(segments[0].path[0]).toEqual([43.78, -88.44]); // the shared segment is not turned around
    });

    it('puts trains on the same track in one group, longest unheard first', () => {
        const groups = groupTrains([train(1), southbound(2, { lastUpdate: '2027-01-01T11:50:00Z' })], segments, beacons);
        expect(groups).toHaveLength(1);
        expect(groups[0].trains.map(t => t.mapPinID)).toEqual([2, 1]);
        expect(groups[0].oneWay).toBe(false);
    });

    it('is dimmed only when every train may be standing still', () => {
        const overdue = train(1, { status: 'Overdue', lastUpdate: '2027-01-01T11:00:00Z' });
        expect(groupTrains([overdue], segments, beacons)[0].dimmed).toBe(true);
        expect(groupTrains([overdue, train(2)], segments, beacons)[0].dimmed).toBe(false);
        expect(groupTrains([overdue, train(2, { reportedStopped: true })], segments, beacons)[0].dimmed).toBe(true);
    });

    it('lights both ways past a junction, with the pin where they part', () => {
        const [group] = groupTrains([pastJunction(1)], segments, beacons);
        expect(group.kind).toBe('junction');
        expect(group.paths).toHaveLength(2);
        expect(group.pinPath).toEqual([[44.59, -89.76], [44.58, -89.75]]);
    });

    it('puts a train last reported stopped on its way like any other, dimmed', () => {
        const [group] = groupTrains([train(1, { reportedStopped: true })], segments, beacons);
        expect(group).toMatchObject({ kind: 'segment', dimmed: true });
    });

    it('keeps a train with no direction at its beacon, with no track lit', () => {
        const [group] = groupTrains([noDirection(1)], segments, beacons);
        expect(group).toMatchObject({ kind: 'unknown', paths: [], pinPath: [[43.58, -88.44]], dimmed: false });
    });

    it('follows the track ahead of a train past the last beacon', () => {
        const aheadPath: TrackPoint[] = [[43.58, -88.44], [43.5, -88.4]];
        const [group] = groupTrains([train(1, { status: 'PastLastBeacon', nextBeacons: [], aheadPath })], segments, beacons);
        expect(group).toMatchObject({ kind: 'pastLast', paths: [aheadPath] });
    });

    it('names a next beacon that is offline, and not one that is not loaded', () => {
        const offline = beacons.map(b => b.beaconName === 'Fond du Lac' ? { ...b, online: false } : b);
        expect(groupTrains([train(1)], segments, offline)[0].offlineBeacons).toEqual(['Fond du Lac']);
        expect(groupTrains([train(1)], segments, [])[0].offlineBeacons).toEqual([]);
    });

    it('leaves out a train whose track or beacon is not loaded', () => {
        expect(groupTrains([train(1)], [], beacons)).toEqual([]);
        expect(groupTrains([pastJunction(1)], [segments[1]], beacons)).toEqual([]);
        expect(groupTrains([noDirection(1)], segments, [])).toEqual([]);
    });
});

describe('placePins', () => {
    const place = (trains: TrainBetweenBeacons[], normal: { latitude: number; longitude: number }[] = []) =>
        placePins(groupTrains(trains, segments, beacons), normal, ZOOM, SIZE);

    it('puts the pin halfway along the track', () => {
        const [lat, lng] = place([train(1)]).get('segment:1:23-24')!;
        expect(lat).toBeCloseTo(43.68, 2);
        expect(lng).toBeCloseTo(-88.44, 5);
    });

    it('moves the pin along the track when a normal pin is in the way', () => {
        const middle = { latitude: 43.68, longitude: -88.44 };
        const moved = place([train(1)], [middle]).get('segment:1:23-24')!;
        expect(moved[1]).toBeCloseTo(-88.44, 5);
        expect(distance(moved, [43.68, -88.44])).toBeGreaterThanOrEqual(SIZE);
    });

    it('puts a pin at a beacon beside the normal pin there', () => {
        const [position] = place([noDirection(1)], [{ latitude: 43.58, longitude: -88.44 }]).values();
        expect(distance(position, [43.58, -88.44])).toBeGreaterThanOrEqual(SIZE);
    });
});

describe('placePins beside a row of normal pins', () => {

    // Every zoom, because the pins change size with it. The map spaces normal pins their width plus 2 pixels apart.
    it.each([1, 2, 3, 4].flatMap(count => [7, 10, 12, 16].map(zoom => [count, zoom])))('leaves no gap next to %i pins at zoom %i', (count, zoom) => {
        const size = Math.max(10, Math.min(40, 28 + (zoom - 11) * 2));
        const spacing = size + 2;
        const at = L.CRS.EPSG3857.latLngToPoint(L.latLng(43.58, -88.44), zoom);
        const normal = Array.from({ length: count }, (_, i) => {
            const latLng = L.CRS.EPSG3857.pointToLatLng(L.point(at.x + (i - (count - 1) / 2) * spacing, at.y), zoom);
            return { latitude: latLng.lat, longitude: latLng.lng };
        });

        const placed = [...placePins(groupTrains([noDirection(1)], segments, beacons), normal, zoom, size).values()];
        const row = [...normal.map(p => [p.latitude, p.longitude]), ...placed]
            .map(([lat, lng]) => L.CRS.EPSG3857.latLngToPoint(L.latLng(lat, lng), zoom).x)
            .sort((a, b) => a - b);

        expect(row).toHaveLength(count + 1);
        for (let i = 1; i < row.length; i++) expect(row[i] - row[i - 1]).toBeCloseTo(spacing, 1);
    });
});

describe('pinRotations', () => {
    const rotations = (trains: TrainBetweenBeacons[], pin?: TrackPoint) => {
        const [group] = groupTrains(trains, segments, beacons);
        return pinRotations(group, pin ?? placePins([group], [], ZOOM, SIZE).get(group.key)!, ZOOM);
    };

    it('follows the track, not the heading at the last beacon', () => {
        expect(rotations([train(1, { heading: 40 })])).toEqual([0]);
        expect(rotations([southbound(1, { heading: 200 })])).toEqual([180]);
    });

    it('gives both ways for trains going toward each other', () => {
        expect(rotations([train(1), southbound(2)])).toEqual([0, 180]);
        expect(rotations([southbound(2), train(1)])).toEqual([0, 180]);
    });

    it('turns with the track past a bend', () => {
        const path: TrackPoint[] = [[43.58, -88.44], [43.68, -88.44], [43.68, -88.84]];
        const ahead = train(1, { status: 'PastLastBeacon', nextBeacons: [], aheadPath: path, direction: 'N' });
        expect(rotations([ahead], [43.62, -88.44])).toEqual([0]);
        expect(rotations([ahead], [43.68, -88.7])).toEqual([270]);
    });

    it('uses the heading when two lines part right at the beacon', () => {
        const parting: BeaconSegment[] = [segments[0], { ...segments[1], path: [[44.59, -89.76], [44.45, -89.29]] }, segments[2]];
        const [group] = groupTrains([{ ...pastJunction(1), heading: 283 }], parting, beacons);
        expect(pinRotations(group, [44.59, -89.76], ZOOM)).toEqual([283]);
    });

    it('is empty when the direction is not known', () => {
        expect(rotations([noDirection(1)])).toEqual([]);
    });
});

describe('track geometry', () => {
    const path: TrackPoint[] = [[43.58, -88.44], [43.68, -88.44], [43.78, -88.44]];

    it('trims both ends, and leaves a short path whole', () => {
        const trimmed = trimPath(path, ZOOM, 10, 10);
        expect(distance(trimmed[0], path[0])).toBeCloseTo(10, 3);
        expect(distance(trimmed[trimmed.length - 1], path[2])).toBeCloseTo(10, 3);
        expect(trimPath(path, 3, 10, 10)).toBe(path);
    });

    it('splits a path into pieces that join up', () => {
        const pieces = splitPath(path, ZOOM, 4);
        expect(pieces).toHaveLength(4);
        expect(distance(pieces[0][0], path[0])).toBeCloseTo(0, 3);
        for (let i = 1; i < 4; i++) expect(distance(pieces[i][0], pieces[i - 1][pieces[i - 1].length - 1])).toBeCloseTo(0, 3);
        expect(distance(pieces[3][pieces[3].length - 1], path[2])).toBeCloseTo(0, 3);
    });

    it('points chevrons the way the path runs and keeps them off the pin', () => {
        const chevrons = chevronsAlong(path, ZOOM, [43.68, -88.44], SIZE);
        expect(chevrons.length).toBeGreaterThan(0);
        for (const [left, tip, right] of chevrons) {
            expect(tip[0]).toBeGreaterThan(left[0]);
            expect(tip[0]).toBeGreaterThan(right[0]);
            expect(distance(tip, [43.68, -88.44])).toBeGreaterThan(SIZE * 0.7);
        }
    });

    it('draws no chevrons on a path too short for them, and a limited number on a long one', () => {
        expect(chevronsAlong(path, 5, [43.68, -88.44], SIZE)).toEqual([]);
        expect(chevronsAlong(path, 18, [43.68, -88.44], SIZE).length).toBeLessThanOrEqual(200);
    });
});

describe('popup text', () => {
    const describeGroup = (trains: TrainBetweenBeacons[]) => {
        const [group] = groupTrains(trains, segments, beacons);
        return `${describePlace(group)}. ${describeCertainty(group)}`;
    };

    it('says where the trains are and what is not known', () => {
        expect(describeGroup([train(1)])).toBe('Between Lomira and Fond du Lac. Exact location unknown.');
        expect(describeGroup([train(1), train(2)])).toBe('2 trains between Lomira and Fond du Lac. Exact location unknown.');
        expect(describeGroup([pastJunction(1)])).toBe('Past Junction City. On one of the lit tracks. Exact location unknown.');
        expect(describeGroup([noDirection(1)])).toContain('Last heard at Lomira');
    });

    it('names the next beacons', () => {
        expect(describeNext(train(1))).toBe('Next: Fond du Lac, 14 miles from Lomira');
        expect(describeNext(pastJunction(1))).toBe('Next: Amherst or Hewitt');
        expect(describeNext(train(1, { nextBeacons: [] }))).toBeNull();
    });

    it('gives the time since a train was heard', () => {
        const at = (minutes: number) => Date.parse('2027-01-01T12:00:00Z') + minutes * 60_000;
        expect(formatAge('2027-01-01T12:00:00Z', at(9.9))).toBe('9 min ago');
        expect(formatAge('2027-01-01T12:00:00Z', at(65))).toBe('1 h 5 min ago');
        expect(formatAge('2027-01-01T12:00:00Z', at(-1))).toBe('0 min ago');
    });
});
