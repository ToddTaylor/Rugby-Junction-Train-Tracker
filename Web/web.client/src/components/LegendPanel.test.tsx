import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import LegendPanel from './LegendPanel';

describe('LegendPanel', () => {
    let container: HTMLDivElement;
    let root: Root;
    const onClose = vi.fn();
    const show = (open: boolean) => act(() => root.render(<LegendPanel open={open} mapTheme="dark" trainColor="white" showTrainsBetween onClose={onClose} />));
    const panel = () => container.querySelector('.side-panel')!;
    const button = (text: string) => Array.from(container.querySelectorAll('button')).find(b => b.textContent === text)!;

    beforeEach(() => {
        (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
        container = document.createElement('div');
        document.body.appendChild(container);
        root = createRoot(container);
    });
    afterEach(() => {
        act(() => root.unmount());
        container.remove();
    });

    it('slides in when opened and out when closed', () => {
        show(false);
        expect(panel().classList).not.toContain('side-panel--open');
        show(true);
        expect(panel().classList).toContain('side-panel--open');
        show(false);
        expect(panel().classList).not.toContain('side-panel--open');
    });

    it('can be closed from the top, from the bottom and with Escape', () => {
        show(true);
        act(() => button('Close').click());
        act(() => button('Back to map').click());
        act(() => { document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' })); });
        expect(onClose).toHaveBeenCalledTimes(3);
    });

    it('ignores Escape while closed', () => {
        show(false);
        act(() => { document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' })); });
        expect(onClose).not.toHaveBeenCalled();
    });

    it('moves the focus to Close, and back to where it was', () => {
        const opener = document.body.appendChild(document.createElement('button'));
        show(false);
        opener.focus();
        show(true);
        expect(document.activeElement?.textContent).toBe('Close');
        show(false);
        expect(document.activeElement).toBe(opener);
        opener.remove();
    });

    it('leaves out trains between antennas when they are turned off', () => {
        show(true);
        expect(container.textContent).toContain('Trains between antennas');
        act(() => root.render(<LegendPanel open mapTheme="dark" trainColor="white" showTrainsBetween={false} onClose={onClose} />));
        expect(container.textContent).not.toContain('Trains between antennas');
    });

    it('has a symbol for every entry', () => {
        show(true);
        const rows = container.querySelectorAll('li');
        expect(rows.length).toBeGreaterThan(20);
        rows.forEach(row => expect(row.querySelector('.legend-symbol')!.querySelector('svg, img, .milepost-label'), row.textContent!).not.toBeNull());
    });
});
