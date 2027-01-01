import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useTrainsBetweenBeacons } from './useTrainsBetweenBeacons';
import { fetchTrainsBetweenBeacons } from '../api/mapPinsApi';
import type { TrainBetweenBeacons, TrainsBetweenBeaconsSnapshot } from '../types/TrainsBetweenBeacons';

vi.mock('../api/mapPinsApi', () => ({ fetchTrainsBetweenBeacons: vi.fn() }));

const fetchMock = vi.mocked(fetchTrainsBetweenBeacons);
const trains = (...ids: number[]) => ids.map(mapPinID => ({ mapPinID } as TrainBetweenBeacons));
const snapshot = (segmentsVersion: string, ...ids: number[]): TrainsBetweenBeaconsSnapshot => ({
    segmentsVersion, trains: trains(...ids), segments: [{ id: segmentsVersion, fromBeaconID: 1, toBeaconID: 2, miles: 1, path: [] }],
});

let root: Root;
let hook: ReturnType<typeof useTrainsBetweenBeacons>;
function Harness() {
    hook = useTrainsBetweenBeacons();
    return null;
}
const shownIds = () => hook.trainsBetweenBeacons.map(train => train.mapPinID);

describe('useTrainsBetweenBeacons', () => {
    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        fetchMock.mockReset();
        root = createRoot(document.createElement('div'));
    });

    afterEach(async () => { await act(async () => root.unmount()); });

    it('fetches on opening, then takes trains from updates without fetching again', async () => {
        fetchMock.mockResolvedValue(snapshot('a', 1));
        await act(async () => root.render(<Harness />));
        expect(shownIds()).toEqual([1]);

        await act(async () => hook.applyTrainsBetweenBeaconsUpdate({ segmentsVersion: 'a', trains: trains(2, 3) }));
        expect(shownIds()).toEqual([2, 3]);
        expect(fetchMock).toHaveBeenCalledTimes(1);
    });

    it('fetches the track again when an update names another version', async () => {
        fetchMock.mockResolvedValueOnce(snapshot('a', 1)).mockResolvedValueOnce(snapshot('b', 2));
        await act(async () => root.render(<Harness />));
        await act(async () => hook.applyTrainsBetweenBeaconsUpdate({ segmentsVersion: 'b', trains: trains(2) }));

        expect(fetchMock).toHaveBeenCalledTimes(2);
        expect(hook.beaconSegments[0].id).toBe('b');
    });

    it('does not let an answer replace an update that arrived while it was on its way', async () => {
        let answer!: (value: TrainsBetweenBeaconsSnapshot) => void;
        fetchMock.mockResolvedValueOnce(snapshot('a', 1)).mockReturnValueOnce(new Promise(resolve => { answer = resolve; }));
        await act(async () => root.render(<Harness />));

        await act(async () => { hook.refreshTrainsBetweenBeacons(); });
        await act(async () => hook.applyTrainsBetweenBeaconsUpdate({ segmentsVersion: 'a', trains: trains(5) }));
        await act(async () => answer(snapshot('a', 1)));

        expect(shownIds()).toEqual([5]);
    });

    it('takes off a train whose map pin was removed', async () => {
        fetchMock.mockResolvedValue(snapshot('a', 1, 2));
        await act(async () => root.render(<Harness />));
        await act(async () => hook.removeTrainBetweenBeacons(1));
        expect(shownIds()).toEqual([2]);
    });
});
