import React, { useEffect, useMemo, useRef, useState } from 'react';
import { BookOpen, ChevronRight, Clock, ExternalLink, List, LogOut, Moon, Settings, Signpost, TrainTrack, TriangleAlert } from 'lucide-react';
import './MapMenu.css';
import SidePanel from './SidePanel';
import { createUnheardTrainIcon } from './trainsBetweenBeaconsIcon';
import type { MapSettings } from '../utils/mapSettings';
import { DEFAULT_SELECTED_OWNERS, type RailroadOwnerSummary } from '../utils/railroadOwners';
import { TRAIN_COLOR_NAMES, TRAIN_COLORS, trainColorLabel } from '../utils/trainColors';

type MenuIcon = React.ComponentType<{ size?: number; 'aria-hidden'?: 'true' }>;

/** The dashed ring of a train between antennas, drawn like the other menu icons. */
const DashedPin: MenuIcon = ({ size = 24, ...props }) => (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" {...props}>
        <circle cx="12" cy="12" r="10" strokeDasharray="3.3 2.98" />
        <path d="M8 13.5L12 9.5L16 13.5" />
    </svg>
);

interface MapMenuProps {
    open: boolean;
    settings: MapSettings;
    railroadOwners: RailroadOwnerSummary[];
    showAdmin: boolean;
    onChange: (changes: Partial<MapSettings>) => void;
    onClose: () => void;
    onOpenAdmin: () => void;
    onOpenLegend: () => void;
    onOpenUserGuide: () => void;
    onLogout: () => void;
}

/** The map's menu: the map settings, each with a line on what it does, and links to the rest of the app. */
const MapMenu: React.FC<MapMenuProps> = ({ open, settings, railroadOwners, showAdmin, onChange, onClose, onOpenAdmin, onOpenLegend, onOpenUserGuide, onLogout }) => {
    const [page, setPage] = useState<'menu' | 'railroads'>('menu');
    const railroadsRef = useRef<HTMLButtonElement>(null);
    const { mapTheme, selectedRailroads } = settings;

    useEffect(() => {
        if (open) setPage('menu');
    }, [open]);

    if (page === 'railroads') {
        return (
            <SidePanel open={open} title="Railroads" mapTheme={mapTheme} onClose={onClose} onBack={() => {
                setPage('menu');
                setTimeout(() => railroadsRef.current?.focus());
            }}>
                <Railroads owners={railroadOwners} selected={selectedRailroads} onChange={codes => onChange({ selectedRailroads: codes })} />
            </SidePanel>
        );
    }

    return (
        <SidePanel open={open} title="Menu" mapTheme={mapTheme} onClose={onClose}>
            <section className="menu-section">
                <h3>Map</h3>
                <Toggle icon={DashedPin} name="Trains between antennas" on={settings.trainsBetweenBeaconsVisible}
                    note="Lights up the track a train is on after it leaves one antenna, until the next one detects it."
                    onChange={on => onChange({ trainsBetweenBeaconsVisible: on })} />
                {settings.trainsBetweenBeaconsVisible && <ColorPicker settings={settings} onChange={onChange} />}
                <Toggle icon={Signpost} name="Mileposts" on={settings.milepostsVisible}
                    note="Milepost numbers along the tracks. Zoom in to see them."
                    onChange={on => onChange({ milepostsVisible: on })} />
                <Toggle icon={TriangleAlert} name="Defect detectors" on={settings.defectDetectorsVisible}
                    note="Trackside detectors. Select one for its location and radio frequency."
                    onChange={on => onChange({ defectDetectorsVisible: on })} />
                <button ref={railroadsRef} type="button" className="menu-row" onClick={() => setPage('railroads')}>
                    <TrainTrack aria-hidden="true" />
                    <RowText name="Railroads" note={`Choose whose tracks are highlighted. Now: ${describeRailroads(selectedRailroads)}.`} />
                    <ChevronRight size={20} aria-hidden="true" />
                </button>
            </section>
            <section className="menu-section">
                <h3>Display</h3>
                <Toggle icon={Moon} name="Dark mode" on={mapTheme === 'dark'} note="Dark map and backgrounds. Turn off for a light map."
                    onChange={on => onChange({ mapTheme: on ? 'dark' : 'light' })} />
                <div className="menu-row">
                    <Clock aria-hidden="true" />
                    <RowText name="Time format" />
                    <div className="menu-choice" role="group" aria-label="Time format">
                        {(['12', '24'] as const).map(hours => (
                            <button key={hours} type="button" aria-pressed={settings.hourFormat === hours} onClick={() => onChange({ hourFormat: hours })}>
                                {hours}-hour
                            </button>
                        ))}
                    </div>
                </div>
            </section>
            <section className="menu-section">
                <h3>Help and account</h3>
                <LinkRow icon={List} name="Legend" note="What the icons and colors on the map mean." end={ChevronRight} onClick={onOpenLegend} />
                <LinkRow icon={BookOpen} name="User guide" note="Opens in a new tab." end={ExternalLink} onClick={onOpenUserGuide} />
                {showAdmin && <LinkRow icon={Settings} name="Admin settings" end={ChevronRight} onClick={onOpenAdmin} />}
                <LinkRow icon={LogOut} name="Log out" onClick={onLogout} />
            </section>
        </SidePanel>
    );
};

export default MapMenu;

const RowText: React.FC<{ name: string; note?: string }> = ({ name, note }) => (
    <span className="menu-text"><strong>{name}</strong>{note && <span>{note}</span>}</span>
);

const Toggle: React.FC<{ icon: MenuIcon; name: string; note: string; on: boolean; onChange: (on: boolean) => void }> = ({ icon: Icon, name, note, on, onChange }) => (
    <button type="button" role="switch" aria-checked={on} className="menu-row" onClick={() => onChange(!on)}>
        <Icon aria-hidden="true" />
        <RowText name={name} note={note} />
        <span className="menu-switch" aria-hidden="true" />
    </button>
);

const LinkRow: React.FC<{ icon: MenuIcon; name: string; note?: string; end?: MenuIcon; onClick: () => void }> = ({ icon: Icon, name, note, end: End, onClick }) => (
    <button type="button" className="menu-row" onClick={onClick}>
        <Icon aria-hidden="true" />
        <RowText name={name} note={note} />
        {End && <End size={20} aria-hidden="true" />}
    </button>
);

const ColorPicker: React.FC<Pick<MapMenuProps, 'settings' | 'onChange'>> = ({ settings, onChange }) => {
    const { mapTheme, trainsBetweenBeaconsColor: chosen } = settings;
    // The map is covered by the menu on a phone, so a sample shows how the color looks.
    const samplePin = useMemo(() => String(createUnheardTrainIcon({
        kind: 'segment', directions: ['E'], count: 1, dimmed: false, isLocal: false, trainColor: chosen, mapTheme, size: 28
    }).options.html), [chosen, mapTheme]);
    return (
        <div className="menu-colors">
            <div className="menu-colors-top">
                <strong>Color</strong>
                <div className="menu-sample" aria-hidden="true">
                    <svg viewBox="0 0 150 34" stroke={TRAIN_COLORS[chosen][mapTheme]} strokeLinecap="round">
                        <path d="M9 17H141" strokeWidth="15" opacity="0.22" />
                        <path d="M9 17H141" strokeWidth="6" />
                    </svg>
                    <div dangerouslySetInnerHTML={{ __html: samplePin }} />
                </div>
            </div>
            <div className="menu-swatches" role="group" aria-label="Color of trains between antennas">
                {TRAIN_COLOR_NAMES.map(color => (
                    <button key={color} type="button" aria-pressed={color === chosen} onClick={() => onChange({ trainsBetweenBeaconsColor: color })}>
                        <span style={{ background: TRAIN_COLORS[color][mapTheme] }} aria-hidden="true" />
                        {trainColorLabel(color, mapTheme)}
                    </button>
                ))}
            </div>
        </div>
    );
};

const Railroads: React.FC<{ owners: RailroadOwnerSummary[]; selected: string[]; onChange: (codes: string[]) => void }> = ({ owners, selected, onChange }) => (
    <>
        <div className="menu-railroads-top">
            Selected railroads are highlighted. Other tracks stay on the map, dimmed.
            <div>
                <button type="button" onClick={() => onChange(owners.map(owner => owner.code))} disabled={owners.length === 0}>All</button>
                <button type="button" onClick={() => onChange([])}>None</button>
                <button type="button" onClick={() => onChange([...DEFAULT_SELECTED_OWNERS])}>Default</button>
            </div>
        </div>
        {owners.length === 0 && <p className="menu-loading">Track data is still loading.</p>}
        {owners.map(({ code, name }) => (
            <label key={code} className="menu-railroad">
                <input type="checkbox" checked={selected.includes(code)}
                    onChange={event => onChange(event.target.checked ? [...selected, code] : selected.filter(c => c !== code))} />
                <span>{name}{name !== code && <span> ({code})</span>}</span>
            </label>
        ))}
    </>
);

/** "CN, CPKC and WSOR", or how many when there are too many to name. */
function describeRailroads(codes: string[]): string {
    if (codes.length === 0) return 'none';
    if (codes.length > 4) return `${codes.length} railroads`;
    const sorted = [...codes].sort();
    return sorted.length === 1 ? sorted[0] : `${sorted.slice(0, -1).join(', ')} and ${sorted[sorted.length - 1]}`;
}
