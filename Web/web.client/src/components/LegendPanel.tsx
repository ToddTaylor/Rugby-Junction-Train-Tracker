import React, { useEffect, useMemo, useRef } from 'react';
import { X } from 'lucide-react';
import './LegendPanel.css';
import { buildDetectorIconHtml } from './defectDetectorIcon';
import { createTelemetryIcon } from './telemetryMarkerIcon';
import { createUnheardTrainIcon, unheardTrainColor, type UnheardTrainIconOptions } from './trainsBetweenBeaconsIcon';
import { BEACON_OFFLINE_COLOR, BEACON_ONLINE_COLOR } from '../constants/beaconColors';
import { trackStyle } from '../utils/trackStyle';

type MapTheme = 'dark' | 'light';

interface LegendPanelProps {
    open: boolean;
    mapTheme: MapTheme;
    onClose: () => void;
}

/**
 * Explains the icons and colors on the map. It slides in from the right, beside the map on a wide screen and over
 * all of it on a phone. The symbols come from the functions the map draws with, so they stay the same as the map's.
 */
const LegendPanel: React.FC<LegendPanelProps> = ({ open, mapTheme, onClose }) => {
    const closeRef = useRef<HTMLButtonElement>(null);
    const sections = useMemo(() => legendSections(mapTheme), [mapTheme]);

    useEffect(() => {
        if (!open) return;
        const opener = document.activeElement as HTMLElement | null;
        closeRef.current?.focus({ preventScroll: true });
        const closeOnEscape = (event: KeyboardEvent) => {
            if (event.key === 'Escape') onClose();
        };
        document.addEventListener('keydown', closeOnEscape);
        return () => {
            document.removeEventListener('keydown', closeOnEscape);
            opener?.focus({ preventScroll: true });
        };
    }, [open, onClose]);

    return (
        <aside
            role="dialog"
            aria-label="Legend"
            className={`legend-panel legend-panel--${mapTheme}${open ? ' legend-panel--open' : ''}`}
        >
            <div className="legend-header">
                <h2>Legend</h2>
                <button ref={closeRef} type="button" className="legend-close" onClick={onClose}>
                    <X size={20} aria-hidden="true" />Close
                </button>
            </div>
            <div className="legend-body">
                {sections.map(({ title, intro, rows }) => (
                    <section key={title}>
                        <h3>{title}</h3>
                        {intro && <p>{intro}</p>}
                        <ul>
                            {rows.map(([symbol, name, note]) => (
                                <li key={name}>
                                    <div className="legend-symbol" aria-hidden="true">{symbol}</div>
                                    <div><strong>{name}</strong>{note && <span>{note}</span>}</div>
                                </li>
                            ))}
                        </ul>
                    </section>
                ))}
            </div>
            <button type="button" className="legend-back" onClick={onClose}>Back to map</button>
        </aside>
    );
};

export default React.memo(LegendPanel);

type LegendRow = [symbol: React.ReactNode, name: string, note?: string];

const PIN_SIZE = 28;

/** Icon HTML made by the map's own icon functions from the fixed values below. */
const Html: React.FC<{ html: string | HTMLElement | false | undefined; x?: number }> = ({ html, x }) => (
    <div
        style={x === undefined ? { position: 'relative' } : { position: 'absolute', left: x, top: 6 }}
        dangerouslySetInnerHTML={{ __html: String(html) }}
    />
);

function legendSections(mapTheme: MapTheme): { title: string; intro?: string; rows: LegendRow[] }[] {
    const train = (direction: string | null, moving?: boolean, options: { local?: boolean; trackColor?: string; brightness?: number; x?: number } = {}) => (
        <Html x={options.x} html={createTelemetryIcon(direction, moving, options.local, mapTheme, options.brightness ?? 1, options.trackColor, PIN_SIZE).options.html} />
    );
    const unheard = (options: Partial<UnheardTrainIconOptions> = {}, x?: number) => (
        <Html x={x} html={createUnheardTrainIcon({
            kind: 'segment', directions: ['E'], count: 1, overdue: false, isLocal: false, mapTheme, size: PIN_SIZE, ...options
        }).options.html} />
    );
    const amber = unheardTrainColor(mapTheme);
    const litTrack = (opacity = 1) => (
        <svg viewBox="0 0 84 40" stroke={amber} strokeLinecap="round">
            <path d="M8 20H76" strokeWidth="15" opacity={0.22 * opacity} />
            <path d="M8 20H76" strokeWidth="6" opacity={opacity} />
        </svg>
    );
    const antenna = (color: string, hollow = false) => (
        <svg viewBox="0 0 84 40" fill="none" stroke={color}>
            <circle cx="42" cy="20" r="17" strokeWidth={hollow ? 3 : 2} strokeDasharray={hollow ? undefined : '0.1 4'} strokeLinecap="round" />
            <circle cx="42" cy="20" r="5.5" strokeWidth="2" fill={hollow ? 'none' : color} />
        </svg>
    );
    const railLine = (selected: boolean) => {
        const { color, weight, opacity } = trackStyle(mapTheme, selected);
        return <svg viewBox="0 0 84 40"><path d="M6 20H78" stroke={color} strokeWidth={weight} opacity={opacity} /></svg>;
    };

    return [
        {
            title: 'Trains at an antenna',
            rows: [
                [train('N', true), 'Moving', 'The arrow is the train’s direction.'],
                [train('N', false), 'Not moving'],
                [train('N'), 'Movement not known'],
                [train(null, true), 'Direction not known', 'The color still shows whether it is moving.'],
                [
                    <>{train('N', true, { x: 0 })}{train('N', true, { brightness: 0.6, x: 28 })}{train('N', true, { brightness: 0.35, x: 56 })}</>,
                    'Fading', 'Not detected lately. The pin is removed after 5 minutes at most.'
                ],
                [train('N', true, { trackColor: '#4fc3f7' }), 'A train you are tracking'],
                [train('N', true, { local: true }), 'A local train'],
            ],
        },
        {
            title: 'Trains between antennas',
            intro: 'Amber means the train’s exact location is not known.',
            rows: [
                [<>{litTrack()}{unheard()}</>, 'Somewhere on the lit track', 'The pin marks the track, not the train’s position.'],
                [<>{litTrack()}{unheard({ directions: ['N', 'S'], count: 2 })}</>, 'More than one train', 'Tap to list them.'],
                [<>{litTrack(0.4)}{unheard({ overdue: true })}</>, 'Overdue', 'It may have stopped along the way.'],
                [
                    <><svg viewBox="0 0 84 40"><path d="M4 20H80" stroke={amber} strokeWidth="6" strokeDasharray="12 9" /></svg>{unheard()}</>,
                    'Next antenna is offline', 'It may not detect the train.'
                ],
                [
                    <>
                        <svg viewBox="0 0 84 40" fill="none" stroke={amber} strokeWidth="5" strokeLinecap="round" opacity="0.55">
                            <path d="M26 20C44 20 48 8 80 8M26 20C44 20 48 32 80 32" />
                        </svg>
                        {unheard({}, 6)}
                    </>,
                    'Past a junction', 'It could be on either track.'
                ],
                [
                    <>
                        <svg viewBox="0 0 84 40" stroke={amber} strokeWidth="6">
                            <path d="M4 20H40" /><path d="M40 20H54" opacity="0.6" /><path d="M54 20H67" opacity="0.35" /><path d="M67 20H80" opacity="0.15" />
                        </svg>
                        {unheard({}, 10)}
                    </>,
                    'No antenna ahead', 'The track fades out.'
                ],
                [unheard({ kind: 'stopped' }), 'Last detected stopped', 'It stays at that antenna.'],
                [unheard({ kind: 'unknown' }), 'Direction not known', 'Only one antenna has detected it.'],
            ],
        },
        {
            title: 'Antennas',
            rows: [
                [antenna(BEACON_ONLINE_COLOR), 'Online', 'The dotted circle is its range, about 2 miles.'],
                [antenna(BEACON_ONLINE_COLOR, true), 'No recent trains', 'Online, but nothing detected in a while.'],
                [
                    <>
                        {antenna(BEACON_OFFLINE_COLOR)}
                        <svg viewBox="0 0 84 40">
                            <circle cx="48" cy="14" r="5.5" fill="#f5a623" />
                            <text x="48" y="17.5" textAnchor="middle" fontFamily="Georgia, serif" fontSize="10" fontWeight="700" fill="#1a1a2e">i</text>
                        </svg>
                    </>,
                    'Offline or having problems', 'Tap the “i” for the reason.'
                ],
            ],
        },
        {
            title: 'Also on the map',
            rows: [
                [railLine(true), 'Selected railroads', 'Choose them under Railroads in the menu.'],
                [railLine(false), 'Other railroads'],
                [
                    <img src="/icons/passenger-arrow-moving.svg" alt="" width={26} height={26} style={{ borderRadius: '50%', boxShadow: '0 0 0 2px rgba(14, 165, 233, 0.85)' }} />,
                    'Amtrak train', 'Its position is estimated between reports.'
                ],
                [<Html html={buildDetectorIconHtml(28, 26, 13, mapTheme)} />, 'Defect detector'],
                [<span className={`milepost-label milepost-label--${mapTheme}`}>117</span>, 'Milepost', 'Shown when zoomed in.'],
            ],
        },
    ];
}
