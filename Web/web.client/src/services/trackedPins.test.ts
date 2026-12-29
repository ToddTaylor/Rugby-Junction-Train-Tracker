import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { applyTrackedPinAddedOrUpdatedFromServer, applyTrackedPinRemovedFromServer, getTrackedMapPins, refreshTrackedPinsFromApi } from './trackedPins';

vi.mock('./auth', () => ({ getAuthToken: () => Promise.resolve('token') }));

const pin = (mapPinId: number) => ({
    mapPinId,
    color: '#FF3366',
    expiresUtc: new Date(Date.now() + 3_600_000).toISOString()
});
const answer = (...ids: number[]) => new Response(JSON.stringify({ data: ids.map(pin) }));
const cachedIds = () => getTrackedMapPins().map(p => p.id);

describe('tracked pins pushed by the server', () => {
    beforeEach(() => {
        localStorage.clear();
        window.mapPins = [{ id: 5, shareCode: 'ABC', addresses: [{ addressID: 123, source: 'EOT' }] }];
    });

    afterEach(() => {
        vi.unstubAllGlobals();
        delete window.mapPins;
    });

    it('adds a pin tracked on another device, with the share code and addresses of its train', () => {
        const [added] = applyTrackedPinAddedOrUpdatedFromServer(pin(5));

        expect(added).toMatchObject({ id: '5', shareCode: 'ABC', addresses: [{ id: '123', source: 'EOT' }] });
        expect(cachedIds()).toEqual(['5']);
    });

    it('is not undone by an older answer that arrives after the change', async () => {
        applyTrackedPinAddedOrUpdatedFromServer(pin(5));
        const fetchPins = vi.fn()
            .mockImplementationOnce(async () => {
                applyTrackedPinRemovedFromServer(5);
                return answer(5);
            })
            .mockImplementation(async () => answer());
        vi.stubGlobal('fetch', fetchPins);

        expect(await refreshTrackedPinsFromApi()).toEqual([]);
        expect(fetchPins).toHaveBeenCalledTimes(2);
        expect(cachedIds()).toEqual([]);
    });
});
