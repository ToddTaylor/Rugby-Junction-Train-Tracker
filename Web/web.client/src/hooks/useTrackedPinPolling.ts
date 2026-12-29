import { useEffect } from 'react';
import { LiveConnectionStatus } from '../services/liveConnection';
import { refreshTrackedPinsFromApi, TrackedPin } from '../services/trackedPins';

/** How often to ask for the tracked pins while no live updates arrive. */
export const OFFLINE_REFRESH_MS = 10_000;
/** How often to ask anyway while live updates arrive, in case one was missed. */
export const LIVE_REFRESH_MS = 5 * 60_000;

/**
 * Keeps the tracked pins in step with the user's other devices. The server pushes every change over SignalR, so
 * they are fetched once when the connection opens and then rarely; only while it is down are they polled.
 *
 * `status` comes from `useSignalR`; it is null when nobody is signed in. `onPins` must keep its identity between renders.
 */
export function useTrackedPinPolling(status: LiveConnectionStatus | null, onPins: (pins: TrackedPin[]) => void) {
    const isOffline = status === 'connecting' || status === 'reconnecting';
    const isConnected = status === 'connected';

    useEffect(() => {
        let disposed = false;
        const refresh = () => {
            // Falls back to the cached pins by itself when the request fails.
            refreshTrackedPinsFromApi().then(pins => {
                if (!disposed) {
                    onPins(pins);
                }
            });
        };

        if (isConnected) {
            refresh();
        }
        const interval = setInterval(refresh, isOffline ? OFFLINE_REFRESH_MS : LIVE_REFRESH_MS);

        return () => {
            disposed = true;
            clearInterval(interval);
        };
    }, [isOffline, isConnected, onPins]);
}
