import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useMapSettings } from './useMapSettings';
import { fetchUserSettings, saveUserSettings } from '../api/userSettings';

vi.mock('../api/userSettings', () => ({ fetchUserSettings: vi.fn(), saveUserSettings: vi.fn() }));

const fetchMock = vi.mocked(fetchUserSettings);
const saveMock = vi.mocked(saveUserSettings);
const NOTHING_CHOSEN = {
    trainsBetweenBeaconsVisible: null, trainsBetweenBeaconsColor: null, milepostsVisible: null, defectDetectorsVisible: null,
    selectedRailroads: null, mapTheme: null, hourFormat: null,
};
const account = (chosen: object = {}) => ({ data: { ...NOTHING_CHOSEN, ...chosen }, errors: [] });
const ok = { data: null, errors: [] };
const failed = { data: null, errors: ['Request failed'] };

let root: Root;
let hook: ReturnType<typeof useMapSettings>;
function Harness({ userId }: { userId?: number }) {
    hook = useMapSettings(userId);
    return null;
}
const open = (userId = 1) => act(async () => root.render(<Harness userId={userId} />));

describe('useMapSettings', () => {
    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        localStorage.clear();
        vi.spyOn(console, 'error').mockImplementation(() => {});
        fetchMock.mockReset().mockResolvedValue(account());
        saveMock.mockReset().mockResolvedValue(ok);
        root = createRoot(document.createElement('div'));
    });
    afterEach(async () => { await act(async () => root.unmount()); });

    it('uses the defaults, and saves nothing, until something is chosen', async () => {
        await open();
        expect(hook.settings).toMatchObject({ trainsBetweenBeaconsVisible: true, trainsBetweenBeaconsColor: 'white', mapTheme: 'dark', hourFormat: '24' });
        expect(hook.settings.selectedRailroads).toEqual(['CN', 'CPKC', 'WSOR']);
        expect(saveMock).not.toHaveBeenCalled();
    });

    it('takes what the account has over what this browser has', async () => {
        localStorage.setItem('mapTheme', 'light');
        fetchMock.mockResolvedValue(account({ mapTheme: 'dark', trainsBetweenBeaconsColor: 'teal', selectedRailroads: [] }));
        await open();
        expect(hook.settings).toMatchObject({ mapTheme: 'dark', trainsBetweenBeaconsColor: 'teal', selectedRailroads: [] });
        expect(localStorage.getItem('mapTheme')).toBe('dark');
        expect(saveMock).not.toHaveBeenCalled();
    });

    it('moves the settings chosen in this browser to an account that has none', async () => {
        localStorage.setItem('mapTheme', 'light');
        localStorage.setItem('milepostLayerVisible', 'false');
        localStorage.setItem('selectedRailroads', '["UP"]');
        await open();
        expect(hook.settings).toMatchObject({ mapTheme: 'light', milepostsVisible: false, selectedRailroads: ['UP'] });
        expect(saveMock).toHaveBeenCalledTimes(1);
        expect(saveMock).toHaveBeenCalledWith({ mapTheme: 'light', milepostsVisible: false, selectedRailroads: ['UP'] });
    });

    it('does not give one user the settings another user chose in the same browser', async () => {
        localStorage.setItem('mapSettingsUserId', '1');
        localStorage.setItem('mapTheme', 'light');
        await open(2);
        expect(hook.settings.mapTheme).toBe('dark');
        expect(saveMock).not.toHaveBeenCalled();
    });

    it('saves only the setting that was changed', async () => {
        await open();
        await act(async () => hook.updateSettings({ trainsBetweenBeaconsColor: 'violet' }));
        expect(hook.settings.trainsBetweenBeaconsColor).toBe('violet');
        expect(localStorage.getItem('trainsBetweenBeaconsColor')).toBe('violet');
        expect(saveMock.mock.calls).toEqual([[{ trainsBetweenBeaconsColor: 'violet' }]]);
    });

    it('keeps a change made while the account settings are on their way', async () => {
        let answer!: (value: ReturnType<typeof account>) => void;
        fetchMock.mockReturnValue(new Promise(resolve => { answer = resolve; }));
        await open();
        await act(async () => hook.updateSettings({ hourFormat: '12' }));
        await act(async () => answer(account({ hourFormat: '24', mapTheme: 'light' })));
        expect(hook.settings).toMatchObject({ hourFormat: '12', mapTheme: 'light' });
        expect(saveMock).toHaveBeenCalledWith({ hourFormat: '12' });
    });

    it('sends a setting again when it changed while it was being saved', async () => {
        await open();
        let saved!: (value: typeof ok) => void;
        saveMock.mockReturnValueOnce(new Promise(resolve => { saved = resolve; }));
        await act(async () => hook.updateSettings({ mapTheme: 'light' }));
        await act(async () => hook.updateSettings({ mapTheme: 'dark' }));
        await act(async () => saved(ok));
        expect(saveMock.mock.calls).toEqual([[{ mapTheme: 'light' }], [{ mapTheme: 'dark' }]]);
    });

    it('keeps a change the server did not get, and sends it on the next refresh', async () => {
        await open();
        saveMock.mockResolvedValueOnce(failed);
        await act(async () => hook.updateSettings({ mapTheme: 'light' }));
        fetchMock.mockResolvedValue(account({ mapTheme: 'dark' }));
        await act(async () => { await hook.refreshSettings(); });
        expect(hook.settings.mapTheme).toBe('light');
        expect(saveMock).toHaveBeenCalledTimes(2);
        expect(saveMock).toHaveBeenLastCalledWith({ mapTheme: 'light' });
    });

    it('keeps the settings of this browser when the server cannot be reached', async () => {
        localStorage.setItem('mapTheme', 'light');
        fetchMock.mockResolvedValue(failed);
        await open();
        expect(hook.settings.mapTheme).toBe('light');
    });

    it('ignores values this version does not know', async () => {
        localStorage.setItem('selectedRailroads', '{bad');
        fetchMock.mockResolvedValue(account({ trainsBetweenBeaconsColor: 'plaid' }));
        await open();
        expect(hook.settings.trainsBetweenBeaconsColor).toBe('white');
        expect(hook.settings.selectedRailroads).toEqual(['CN', 'CPKC', 'WSOR']);
    });

    it('keeps the same settings object when a refresh brings nothing new', async () => {
        fetchMock.mockResolvedValue(account({ selectedRailroads: ['CN'] }));
        await open();
        const before = hook.settings;
        await act(async () => { await hook.refreshSettings(); });
        expect(hook.settings).toBe(before);
    });
});
