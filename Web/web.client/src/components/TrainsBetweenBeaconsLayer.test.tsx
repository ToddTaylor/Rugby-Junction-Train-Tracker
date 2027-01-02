import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { MapContainer, useMap } from 'react-leaflet';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import TrainsBetweenBeaconsLayer, { LIT_TRACK_PANE } from './TrainsBetweenBeaconsLayer';
import { addTrackedMapPin, refreshTrackedPinsFromApi, type TrackedPin } from '../services/trackedPins';
import type { Beacon } from '../types/Beacon';
import type { BeaconSegment, TrainBetweenBeacons } from '../types/TrainsBetweenBeacons';

vi.mock('../services/trackedPins', () => ({
    addTrackedMapPin: vi.fn(),
    refreshTrackedPinsFromApi: vi.fn(),
    removeTrackedMapPin: vi.fn(),
    updateTrackedPinSymbol: vi.fn(),
}));

const NOW = Date.parse('2027-01-01T12:09:00Z');
const beacons = [
    { beaconID: '24', beaconName: 'Lomira', latitude: 43.58, longitude: -88.44, online: true },
    { beaconID: '23', beaconName: 'Fond du Lac', latitude: 43.78, longitude: -88.44, online: true },
] as Beacon[];
const segments: BeaconSegment[] = [
    { id: '1:23-24', fromBeaconID: 23, toBeaconID: 24, miles: 14.2, path: [[43.78, -88.44], [43.58, -88.44]] },
];
const train = (mapPinID: number, overrides: Partial<TrainBetweenBeacons> = {}): TrainBetweenBeacons => ({
    mapPinID, shareCode: `CODE${mapPinID}`, railroad: 'CN', beaconID: 24, beaconName: 'Lomira', subdivisionID: 1,
    direction: 'N', isLocal: false, lastUpdate: '2027-01-01T12:00:00Z', status: 'BetweenBeacons', reportedStopped: false,
    nextBeacons: [{ beaconID: 23, beaconName: 'Fond du Lac', segmentID: '1:23-24', miles: 14.2 }], aheadPath: null, ...overrides,
});

function Panes() {
    const map = useMap();
    for (const name of [LIT_TRACK_PANE, 'telemetryPane']) if (!map.getPane(name)) map.createPane(name);
    return null;
}

describe('TrainsBetweenBeaconsLayer', () => {
    let container: HTMLDivElement;
    let root: Root;
    const onTrackedPinsChanged = vi.fn();

    const show = (trains: TrainBetweenBeacons[], trackedPins: TrackedPin[] = []) => act(async () => root.render(
        <MapContainer center={[43.68, -88.44]} zoom={11} style={{ height: 600, width: 600 }}>
            <Panes />
            <TrainsBetweenBeaconsLayer trains={trains} segments={segments} beacons={beacons} normalPins={{}} trackedPins={trackedPins}
                zoom={11} size={28} mapTheme="dark" trainColor="white" hourFormat="24" now={NOW} onTrackedPinsChanged={onTrackedPinsChanged} />
        </MapContainer>
    ));
    const pins = () => container.querySelectorAll<HTMLElement>('.unheard-train-marker');
    const litLines = () => container.querySelectorAll('.leaflet-litTrack-pane path');
    const openPopup = () => act(async () => { pins()[0].dispatchEvent(new MouseEvent('click', { bubbles: true })); });

    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        vi.clearAllMocks();
        vi.mocked(refreshTrackedPinsFromApi).mockResolvedValue([]);
        container = document.createElement('div');
        document.body.appendChild(container);
        root = createRoot(container);
    });
    afterEach(async () => {
        await act(async () => root.unmount());
        container.remove();
    });

    it('draws one pin with a count for trains on the same track, and lights it', async () => {
        await show([train(1), train(2)]);
        expect(pins()).toHaveLength(1);
        expect(pins()[0].textContent).toBe('2');
        expect(litLines().length).toBeGreaterThan(0);
    });

    it('lights no track for a train with no direction', async () => {
        await show([train(1, { status: 'DirectionUnknown', direction: null, nextBeacons: [] })]);
        expect(pins()).toHaveLength(1);
        expect(litLines()).toHaveLength(0);
    });

    it('takes the pin and the track off when the train is gone', async () => {
        await show([train(1)]);
        await show([]);
        expect(pins()).toHaveLength(0);
        expect(litLines()).toHaveLength(0);
    });

    it('lists every train in the popup, and shows text from the server as text', async () => {
        await show([train(1), train(2, { shareCode: '<b>X</b>' })]);
        await openPopup();
        const text = container.querySelector('.leaflet-popup-content')!.textContent!;
        expect(text).toContain('2 trains between Lomira and Fond du Lac');
        expect(text).toContain('Train CODE1');
        expect(text).toContain('Train <b>X</b>');
        expect(text).toContain('9 min ago');
        expect(text).toContain('Next: Fond du Lac, 14 miles from Lomira');
    });

    it('says that a train was not moving when last heard', async () => {
        await show([train(1, { reportedStopped: true })]);
        await openPopup();
        const text = container.querySelector('.leaflet-popup-content')!.textContent!;
        expect(text).toContain('Not moving when last heard. May still be at Lomira.');
        expect(text).not.toContain('Left Lomira');
        expect(litLines().length).toBeGreaterThan(0);
    });

    it('marks a tracked train with its color', async () => {
        await show([train(1)], [{ id: '1', color: 'rgb(1, 2, 3)', expires: NOW + 60_000 }]);
        expect(pins()[0].innerHTML).toContain('rgb(1, 2, 3)');
    });

    it('tracks a train from its popup', async () => {
        await show([train(1)]);
        await openPopup();
        await act(async () => container.querySelector<HTMLButtonElement>('.leaflet-popup-content button')!.click());
        const save = Array.from(container.querySelectorAll('button')).find(b => /save|track/i.test(b.textContent ?? '') && !b.closest('.leaflet-popup'));
        await act(async () => save!.click());

        expect(addTrackedMapPin).toHaveBeenCalledWith('1', '24', '1', 'Lomira', undefined);
        expect(refreshTrackedPinsFromApi).toHaveBeenCalled();
        expect(onTrackedPinsChanged).toHaveBeenCalledWith([]);
    });
});
