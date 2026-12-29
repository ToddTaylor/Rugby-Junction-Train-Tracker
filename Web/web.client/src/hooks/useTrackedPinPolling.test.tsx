import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { LIVE_REFRESH_MS, OFFLINE_REFRESH_MS, useTrackedPinPolling } from './useTrackedPinPolling';
import { refreshTrackedPinsFromApi } from '../services/trackedPins';
import type { LiveConnectionStatus } from '../services/liveConnection';

vi.mock('../services/trackedPins', () => ({ refreshTrackedPinsFromApi: vi.fn() }));

const refresh = vi.mocked(refreshTrackedPinsFromApi);
const onPins = vi.fn();
let root: Root;

function Harness({ status }: { status: LiveConnectionStatus | null }) {
    useTrackedPinPolling(status, onPins);
    return null;
}

const show = (status: LiveConnectionStatus | null) => act(async () => root.render(<Harness status={status} />));
const wait = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms); });

describe('useTrackedPinPolling', () => {
    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        vi.useFakeTimers();
        refresh.mockReset().mockResolvedValue([]);
        onPins.mockReset();
        root = createRoot(document.createElement('div'));
    });

    afterEach(async () => {
        await act(async () => root.unmount());
        vi.useRealTimers();
    });

    it('fetches once when live updates start, then rarely', async () => {
        await show('connected');
        expect(refresh).toHaveBeenCalledTimes(1);
        expect(onPins).toHaveBeenCalledWith([]);

        await wait(LIVE_REFRESH_MS - 1);
        expect(refresh).toHaveBeenCalledTimes(1);
        await wait(1);
        expect(refresh).toHaveBeenCalledTimes(2);
    });

    it('polls while live updates are down, and stops when they are back', async () => {
        await show('reconnecting');
        await wait(OFFLINE_REFRESH_MS * 3);
        expect(refresh).toHaveBeenCalledTimes(3);

        await show('connected');
        await wait(OFFLINE_REFRESH_MS * 3);
        expect(refresh).toHaveBeenCalledTimes(4);
    });
});
