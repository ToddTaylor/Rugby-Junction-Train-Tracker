import type { PathOptions } from 'leaflet';

// Track lines use a muted slate blue-gray so the saturated beacon blue (#005aa9) stands out against them.
// Tracks of the selected railroads are drawn stronger; the rest stay visible but recede.
export function trackStyle(theme: string, selected: boolean): PathOptions {
    if (theme === 'dark') {
        return selected
            ? { color: '#a9bdd3', weight: 3, opacity: 0.9 }
            : { color: '#5c6d80', weight: 2, opacity: 0.6 };
    }
    return selected
        ? { color: '#6f87a1', weight: 3, opacity: 0.95 }
        : { color: '#b0bfcf', weight: 2, opacity: 0.7 };
}
