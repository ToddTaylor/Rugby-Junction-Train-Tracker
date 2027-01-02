import { useCallback, useEffect, useRef, useState } from 'react';
import { fetchUserSettings, saveUserSettings } from '../api/userSettings';
import {
    chosenSettings, DEFAULT_MAP_SETTINGS, readLocalSettings, settingNames, writeLocalSettings, type MapSettings
} from '../utils/mapSettings';

/**
 * The user's map settings. They follow the account: the map opens with the ones saved in this browser, then takes the
 * account's. A setting chosen here before the account had one is saved to the account.
 */
export function useMapSettings(userId: number | undefined) {
    const [settings, setSettings] = useState<MapSettings>(() => ({ ...DEFAULT_MAP_SETTINGS, ...readLocalSettings(userId) }));
    // Changes the server has not confirmed. They win over what the account says, and are sent again on the next refresh.
    const unsaved = useRef<Partial<MapSettings>>({});
    // One request at a time, so an older change never lands after a newer one.
    const queue = useRef<Promise<void>>(Promise.resolve());

    const apply = useCallback((changes: Partial<MapSettings>) => {
        writeLocalSettings(changes);
        // Keeps the old object when nothing changed, so a refresh does not redraw the map.
        setSettings(previous => settingNames.some(name => name in changes && !sameValue(previous[name], changes[name]))
            ? { ...previous, ...changes }
            : previous);
    }, []);

    const save = useCallback(() => {
        queue.current = queue.current.then(async () => {
            const sent = unsaved.current;
            if (Object.keys(sent).length === 0) return;
            const { errors } = await saveUserSettings(sent);
            if (errors.length > 0) {
                console.error('Error saving map settings:', errors.join(', '));
                return;
            }
            // A setting changed again meanwhile still has to be sent.
            unsaved.current = pick(unsaved.current, name => unsaved.current[name] !== sent[name]);
        });
        return queue.current;
    }, []);

    const updateSettings = useCallback((changes: Partial<MapSettings>) => {
        unsaved.current = { ...unsaved.current, ...changes };
        apply(changes);
        save();
    }, [apply, save]);

    /** Takes the settings another device saved. Leaves everything as it is when the server cannot be reached. */
    const refreshSettings = useCallback(() => {
        queue.current = queue.current.then(async () => {
            const { data, errors } = await fetchUserSettings();
            if (!data) {
                console.error('Error fetching map settings:', errors.join(', '));
                return;
            }
            const account = chosenSettings(data);
            unsaved.current = {
                // Chosen in this browser before settings were saved with the account.
                ...pick(readLocalSettings(userId), name => data[name] == null),
                ...unsaved.current,
            };
            apply(pick(account, name => !(name in unsaved.current)));
        });
        return save();
    }, [apply, save, userId]);

    useEffect(() => { refreshSettings(); }, [refreshSettings]);

    return { settings, updateSettings, refreshSettings };
}

function pick(settings: Partial<MapSettings>, keep: (name: keyof MapSettings) => boolean): Partial<MapSettings> {
    return Object.fromEntries(Object.entries(settings).filter(([name]) => keep(name as keyof MapSettings)));
}

const sameValue = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);
