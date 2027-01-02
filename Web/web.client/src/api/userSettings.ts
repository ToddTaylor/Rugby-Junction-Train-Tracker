import { fetchApi } from './client';
import type { MapSettings } from '../utils/mapSettings';

const ENDPOINT = '/api/v1/UserSettings';
const TIMEOUT_MS = 15_000;

/** The signed-in user's settings. A setting the user never chose is null. */
export const fetchUserSettings = () =>
    fetchApi<{ [name in keyof MapSettings]: unknown }>(ENDPOINT, { signal: AbortSignal.timeout(TIMEOUT_MS) });

/** Saves the given settings and leaves the others as they are. */
export const saveUserSettings = (changes: Partial<MapSettings>) =>
    fetchApi<unknown>(ENDPOINT, { method: 'PATCH', body: JSON.stringify(changes), signal: AbortSignal.timeout(TIMEOUT_MS) });
