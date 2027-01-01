import L from 'leaflet';
import { escapeHtml } from '../utils/escapeHtml';
import { getRotation } from '../utils/trainDirection';
import type { TrainGroupKind } from '../utils/trainsBetweenBeacons';

/** The color of everything that shows a train whose location is not known. */
export function unheardTrainColor(mapTheme: 'dark' | 'light'): string {
    return mapTheme === 'dark' ? '#ffb52e' : '#b85c00';
}

export interface UnheardTrainIconOptions {
    kind: TrainGroupKind;
    /** The different directions of the trains, in order. */
    directions: string[];
    count: number;
    overdue: boolean;
    isLocal: boolean;
    /** Color of the user's tracked pin for one of the trains, when tracked. */
    trackColor?: string;
    mapTheme: 'dark' | 'light';
    size: number;
}

/** A dashed ring holding an arrow for each direction, a square for stopped, or a question mark. */
export function createUnheardTrainIcon(options: UnheardTrainIconOptions): L.DivIcon {
    const { size, count, isLocal, trackColor, overdue } = options;
    const badges = [
        count > 1 ? badge(String(count), 'top:-5px;right:-5px;min-width:15px;height:15px;font-size:10px;line-height:15px;', unheardTrainColor(options.mapTheme), options.mapTheme === 'dark' ? '#000' : '#fff') : '',
        isLocal ? badge('L', 'bottom:-2px;right:0;width:10px;height:10px;font-size:9px;line-height:11px;', '#FFD700', '#000') : '',
        trackColor ? badge('T', 'bottom:-2px;left:0;width:10px;height:10px;font-size:9px;line-height:11px;animation:pulse 1.5s ease-in-out infinite;', trackColor, '#000') : '',
    ].join('');

    return L.divIcon({
        html: `<div style="position:relative;width:${size}px;height:${size}px;"><div style="opacity:${overdue ? 0.6 : 1};">${unheardTrainSvg(options)}</div>${badges}</div>`,
        iconSize: [size, size],
        iconAnchor: [size / 2, size / 2],
        popupAnchor: [0, -size / 2],
        className: 'unheard-train-marker',
    });
}

function badge(text: string, style: string, background: string, color: string): string {
    return `<div style="position:absolute;box-sizing:content-box;${style}text-align:center;font-weight:900;border-radius:9px;border:1px solid rgba(0,0,0,0.5);background:${escapeHtml(background)};color:${color};">${escapeHtml(text)}</div>`;
}

function unheardTrainSvg({ kind, directions, mapTheme, size }: UnheardTrainIconOptions): string {
    const color = unheardTrainColor(mapTheme);
    const fill = mapTheme === 'dark' ? '#111' : '#fff';
    return `<svg width="${size}" height="${size}" viewBox="0 0 32 32" style="display:block;">`
        + `<circle cx="16" cy="16" r="14" fill="${fill}" stroke="${color}" stroke-width="2.8" stroke-dasharray="5 3.38"/>`
        + `<g fill="none" stroke="${color}" stroke-width="3.2" stroke-linecap="round" stroke-linejoin="round">${symbol(kind, directions, color)}</g></svg>`;
}

function symbol(kind: TrainGroupKind, directions: string[], color: string): string {
    if (kind === 'stopped') {
        return `<rect x="11" y="11" width="10" height="10" rx="1" fill="${color}" stroke="none"/>`;
    }
    if (kind === 'unknown' || directions.length === 0) {
        return `<text x="16" y="21.5" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="16" font-weight="800" fill="${color}" stroke="none">?</text>`;
    }
    if (directions.length === 1) {
        return `<path d="M10.5 18.5L16 12.5L21.5 18.5" transform="rotate(${getRotation(directions[0])} 16 16)"/>`;
    }
    return directions.slice(0, 2).map((direction, i) =>
        `<path d="M0 5V-5M-3.2 -1.8L0 -5L3.2 -1.8" stroke-width="2.4" transform="translate(${i === 0 ? 11.5 : 20.5} 16) rotate(${getRotation(direction)})"/>`
    ).join('');
}
