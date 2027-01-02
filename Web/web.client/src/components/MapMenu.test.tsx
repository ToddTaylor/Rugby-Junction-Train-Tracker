import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import MapMenu from './MapMenu';
import { DEFAULT_MAP_SETTINGS, type MapSettings } from '../utils/mapSettings';

const owners = [{ code: 'CN', name: 'Canadian National', segmentCount: 1 }, { code: 'UP', name: 'Union Pacific', segmentCount: 1 }];

describe('MapMenu', () => {
    let container: HTMLDivElement;
    let root: Root;
    const actions = { onChange: vi.fn(), onClose: vi.fn(), onOpenAdmin: vi.fn(), onOpenLegend: vi.fn(), onOpenUserGuide: vi.fn(), onLogout: vi.fn() };
    const show = (settings: Partial<MapSettings> = {}, { open = true, showAdmin = false } = {}) => act(() => root.render(
        <MapMenu open={open} settings={{ ...DEFAULT_MAP_SETTINGS, ...settings }} railroadOwners={owners} showAdmin={showAdmin} {...actions} />
    ));
    const button = (text: string) => Array.from(container.querySelectorAll('button')).find(b => b.textContent!.startsWith(text))!;
    const click = (element: HTMLElement) => act(() => element.click());
    const heading = () => container.querySelector('h2')!.textContent;

    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        vi.clearAllMocks();
        container = document.body.appendChild(document.createElement('div'));
        root = createRoot(container);
    });
    afterEach(() => {
        act(() => root.unmount());
        container.remove();
    });

    it.each([
        ['Trains between antennas', { trainsBetweenBeaconsVisible: false }],
        ['Mileposts', { milepostsVisible: false }],
        ['Defect detectors', { defectDetectorsVisible: false }],
        ['Dark mode', { mapTheme: 'light' }],
        ['12-hour', { hourFormat: '12' }],
        ['Violet', { trainsBetweenBeaconsColor: 'violet' }],
    ])('changes a setting and stays open: %s', (name, change) => {
        show();
        click(button(name));
        expect(actions.onChange.mock.calls).toEqual([[change]]);
        expect(actions.onClose).not.toHaveBeenCalled();
    });

    it('shows which settings are on', () => {
        show({ milepostsVisible: false });
        expect(button('Trains between antennas').getAttribute('aria-checked')).toBe('true');
        expect(button('Mileposts').getAttribute('aria-checked')).toBe('false');
        expect(button('White').getAttribute('aria-pressed')).toBe('true');
    });

    it('offers colors only while trains between antennas are shown', () => {
        show({ trainsBetweenBeaconsVisible: false });
        expect(container.querySelector('.menu-swatches')).toBeNull();
    });

    it('calls the default color by what it looks like on each map', () => {
        show({ mapTheme: 'light' });
        expect(button('Slate')).toBeDefined();
        expect(button('White')).toBeUndefined();
    });

    it('opens Railroads inside the menu, and goes back', () => {
        show({ selectedRailroads: ['CN'] });
        click(button('Railroads'));
        expect(heading()).toBe('Railroads');
        const boxes = container.querySelectorAll<HTMLInputElement>('input');
        expect(Array.from(boxes).map(box => box.checked)).toEqual([true, false]);
        click(boxes[1]);
        expect(actions.onChange).toHaveBeenLastCalledWith({ selectedRailroads: ['CN', 'UP'] });
        click(boxes[0]);
        expect(actions.onChange).toHaveBeenLastCalledWith({ selectedRailroads: [] });
        click(button('All'));
        expect(actions.onChange).toHaveBeenLastCalledWith({ selectedRailroads: ['CN', 'UP'] });
        click(container.querySelector<HTMLElement>('[aria-label="Back to the menu"]')!);
        expect(heading()).toBe('Menu');
    });

    it('opens on its first page', () => {
        show();
        click(button('Railroads'));
        show({}, { open: false });
        show();
        expect(heading()).toBe('Menu');
    });

    it.each([
        [['WSOR', 'CN', 'CPKC'], 'Now: CN, CPKC and WSOR.'], [['CN'], 'Now: CN.'], [[], 'Now: none.'], [['A', 'B', 'C', 'D', 'E'], 'Now: 5 railroads.'],
    ])('says which railroads are highlighted: %j', (selectedRailroads, text) => {
        show({ selectedRailroads });
        expect(button('Railroads').textContent).toContain(text);
    });

    it('offers Admin settings only to those who may open them', () => {
        show();
        expect(button('Admin settings')).toBeUndefined();
        show({}, { showAdmin: true });
        click(button('Admin settings'));
        expect(actions.onOpenAdmin).toHaveBeenCalled();
    });

    it('opens the legend and the user guide, and logs out', () => {
        show();
        click(button('Legend'));
        click(button('User guide'));
        click(button('Log out'));
        expect(actions.onOpenLegend).toHaveBeenCalledOnce();
        expect(actions.onOpenUserGuide).toHaveBeenCalledOnce();
        expect(actions.onLogout).toHaveBeenCalledOnce();
    });
});
