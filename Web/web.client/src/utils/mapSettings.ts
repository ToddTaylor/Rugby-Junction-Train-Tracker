import { DEFAULT_SELECTED_OWNERS } from './railroadOwners';
import { TRAIN_COLOR_NAMES, type TrainColor } from './trainColors';

/** What the user chose in the map's menu. Saved with the account, and in the browser so the map opens with it. */
export interface MapSettings {
    trainsBetweenBeaconsVisible: boolean;
    trainsBetweenBeaconsColor: TrainColor;
    milepostsVisible: boolean;
    defectDetectorsVisible: boolean;
    /** Owner codes of the railroads whose tracks are highlighted. */
    selectedRailroads: string[];
    mapTheme: 'dark' | 'light';
    hourFormat: '24' | '12';
}

export const DEFAULT_MAP_SETTINGS: MapSettings = {
    trainsBetweenBeaconsVisible: true,
    trainsBetweenBeaconsColor: 'white',
    milepostsVisible: true,
    defectDetectorsVisible: true,
    selectedRailroads: [...DEFAULT_SELECTED_OWNERS],
    mapTheme: 'dark',
    hourFormat: '24',
};

/** Where each setting is kept in localStorage. Most are older than the account settings, so the names must stay. */
const STORAGE_KEYS: Record<keyof MapSettings, string> = {
    trainsBetweenBeaconsVisible: 'trainsBetweenBeaconsVisible',
    trainsBetweenBeaconsColor: 'trainsBetweenBeaconsColor',
    milepostsVisible: 'milepostLayerVisible',
    defectDetectorsVisible: 'defectDetectorLayerVisible',
    selectedRailroads: 'selectedRailroads',
    mapTheme: 'mapTheme',
    hourFormat: 'hourFormat',
};
const OWNER_KEY = 'mapSettingsUserId';

export const settingNames = Object.keys(STORAGE_KEYS) as (keyof MapSettings)[];

const isBoolean = (value: unknown) => typeof value === 'boolean';
const isValid: Record<keyof MapSettings, (value: unknown) => boolean> = {
    trainsBetweenBeaconsVisible: isBoolean,
    trainsBetweenBeaconsColor: value => TRAIN_COLOR_NAMES.includes(value as TrainColor),
    milepostsVisible: isBoolean,
    defectDetectorsVisible: isBoolean,
    selectedRailroads: value => Array.isArray(value) && value.every(code => typeof code === 'string'),
    mapTheme: value => value === 'dark' || value === 'light',
    hourFormat: value => value === '24' || value === '12',
};

/** Keeps the settings that were chosen and have a value this version of the app knows. */
export function chosenSettings(settings: { [name in keyof MapSettings]?: unknown }): Partial<MapSettings> {
    return Object.fromEntries(
        settingNames.filter(name => isValid[name](settings[name])).map(name => [name, settings[name]])
    );
}

/**
 * The settings chosen in this browser. When someone else signed in here last, theirs are dropped, so they neither
 * show for this user nor get saved to this user's account.
 */
export function readLocalSettings(userId: number | undefined): Partial<MapSettings> {
    const owner = localStorage.getItem(OWNER_KEY);
    if (userId !== undefined) {
        if (owner !== null && owner !== String(userId)) {
            settingNames.forEach(name => localStorage.removeItem(STORAGE_KEYS[name]));
        }
        try { localStorage.setItem(OWNER_KEY, String(userId)); } catch { /* ignore quota */ }
    }

    return chosenSettings(Object.fromEntries(settingNames.map(name => {
        const raw = localStorage.getItem(STORAGE_KEYS[name]);
        if (raw === null || typeof DEFAULT_MAP_SETTINGS[name] === 'string') return [name, raw];
        try { return [name, JSON.parse(raw)]; } catch { return [name, null]; }
    })));
}

export function writeLocalSettings(settings: Partial<MapSettings>): void {
    for (const [name, value] of Object.entries(settings)) {
        try {
            localStorage.setItem(STORAGE_KEYS[name as keyof MapSettings], typeof value === 'string' ? value : JSON.stringify(value));
        } catch { /* ignore quota */ }
    }
}
