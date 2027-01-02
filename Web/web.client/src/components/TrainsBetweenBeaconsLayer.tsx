import React, { useMemo, useState } from 'react';
import { Marker, Polyline, Popup } from 'react-leaflet';
import { format } from 'date-fns';
import { parseISO } from 'date-fns/parseISO';
import TrackSymbolModal from './TrackSymbolModal';
import { createUnheardTrainIcon } from './trainsBetweenBeaconsIcon';
import { addTrackedMapPin, refreshTrackedPinsFromApi, removeTrackedMapPin, updateTrackedPinSymbol, type TrackedPin } from '../services/trackedPins';
import type { Beacon } from '../types/Beacon';
import type { MapPin } from '../types/MapPin';
import type { BeaconSegment, TrackPoint, TrainBetweenBeacons } from '../types/TrainsBetweenBeacons';
import { getBeaconDotSizePx } from '../utils/markerSizing';
import { buildTrackingLookup, type TrackingDisplay } from '../utils/trackingDisplay';
import { TRAIN_COLORS, type TrainColor } from '../utils/trainColors';
import { formatDirection } from '../utils/trainDirection';
import {
    chevronsAlong, describeCertainty, describeNext, describePlace, formatAge, groupTrains, pinRotations, placePins, splitPath, trimPath,
    type TrainGroup
} from '../utils/trainsBetweenBeacons';

/** RailMap creates this pane above the rail lines and below the beacons. */
export const LIT_TRACK_PANE = 'litTrackPane';

const FADE_PIECES = 6;

interface TrainsBetweenBeaconsLayerProps {
    /** The trains whose normal pin is off the map. */
    trains: TrainBetweenBeacons[];
    segments: BeaconSegment[];
    beacons: Beacon[];
    /** The pins on the map, which these pins keep clear of. */
    normalPins: { [id: string]: MapPin };
    trackedPins: TrackedPin[];
    zoom: number;
    /** Width of a pin, the same as a normal one. */
    size: number;
    mapTheme: 'dark' | 'light';
    trainColor: TrainColor;
    hourFormat: string;
    /** The clock the ages in popups are worked out for, in milliseconds. */
    now: number;
    onTrackedPinsChanged: (pins: TrackedPin[]) => void;
}

/**
 * Shows trains that have gone quiet between two beacons: the track they may be on is lit, with one dashed pin on it
 * however many there are. Popups take their dark style from the one BeaconMarker adds to the page.
 */
const TrainsBetweenBeaconsLayer: React.FC<TrainsBetweenBeaconsLayerProps> = ({
    trains, segments, beacons, normalPins, trackedPins, zoom, size, mapTheme, trainColor, hourFormat, now, onTrackedPinsChanged
}) => {
    const [editedTrain, setEditedTrain] = useState<TrainBetweenBeacons | null>(null);
    const groups = useMemo(() => groupTrains(trains, segments, beacons), [trains, segments, beacons]);
    const positions = useMemo(
        () => placePins(groups, Object.values(normalPins), zoom, size),
        [groups, normalPins, zoom, size]
    );
    const trackingFor = useMemo(() => buildTrackingLookup(trackedPins), [trackedPins]);
    const tracking = (train: TrainBetweenBeacons) =>
        trackingFor({ id: String(train.mapPinID), shareCode: train.shareCode ?? undefined });

    const save = async (symbol: string) => {
        if (!editedTrain) return;
        const id = String(editedTrain.mapPinID);
        if (tracking(editedTrain).isTracked) {
            await updateTrackedPinSymbol(id, symbol);
        } else {
            await addTrackedMapPin(id, String(editedTrain.beaconID), String(editedTrain.subdivisionID), editedTrain.beaconName, symbol || undefined);
        }
        onTrackedPinsChanged(await refreshTrackedPinsFromApi());
    };
    const untrack = async () => {
        if (!editedTrain) return;
        await removeTrackedMapPin(String(editedTrain.mapPinID));
        onTrackedPinsChanged(await refreshTrackedPinsFromApi());
    };

    return (
        <>
            {groups.map(group => {
                const position = positions.get(group.key)!;
                const popup = (
                    <Popup minWidth={210} maxHeight={320}>
                        <GroupDetails group={group} tracking={tracking} hourFormat={hourFormat} now={now} onTrackClick={setEditedTrain} />
                    </Popup>
                );
                return (
                    <React.Fragment key={group.key}>
                        <LitTrack group={group} pin={position} zoom={zoom} size={size} mapTheme={mapTheme} trainColor={trainColor} popup={popup} />
                        <GroupPin group={group} position={position} zoom={zoom} size={size} mapTheme={mapTheme} trainColor={trainColor} popup={popup}
                            trackColor={group.trains.map(tracking).find(t => t.isTracked)?.trackColor} />
                    </React.Fragment>
                );
            })}
            {/* Outside the popup, which would close it along with the train. */}
            <TrackSymbolModal
                open={!!editedTrain}
                currentSymbol={editedTrain ? tracking(editedTrain).trackedSymbol ?? '' : ''}
                onSave={save}
                onUntrack={untrack}
                onClose={() => setEditedTrain(null)}
                theme={mapTheme}
                showUntrackButton={!!editedTrain && tracking(editedTrain).isTracked}
            />
        </>
    );
};

interface LitTrackProps {
    group: TrainGroup;
    pin: TrackPoint;
    zoom: number;
    size: number;
    mapTheme: 'dark' | 'light';
    trainColor: TrainColor;
    popup: React.ReactNode;
}

const LitTrack: React.FC<LitTrackProps> = ({ group, pin, zoom, size, mapTheme, trainColor, popup }) => {
    const { kind, paths, oneWay, dimmed } = group;
    const geometry = useMemo(() => {
        const trim = getBeaconDotSizePx(zoom) / 2 + 5;
        const lines = paths.map(path => trimPath(path, zoom, trim, kind === 'pastLast' ? 0 : trim));
        return {
            lines,
            // Lit less and less, because the track has no beacon to end at.
            fading: kind === 'pastLast' ? splitPath(lines[0], zoom, FADE_PIECES) : null,
            chevrons: kind === 'segment' && oneWay && !dimmed ? chevronsAlong(lines[0], zoom, pin, size) : [],
        };
    }, [kind, paths, oneWay, dimmed, zoom, pin, size]);

    if (geometry.lines.length === 0) return null;

    const color = TRAIN_COLORS[trainColor][mapTheme];
    // Both ways past a junction are lit dimly: the train is on only one of them.
    const opacity = dimmed ? 0.4 : kind === 'junction' ? 0.55 : 1;
    const nextOffline = group.offlineBeacons.length > 0;
    return (
        <>
            {/* The glow is wide enough to tap, so the popup opens from the track when the pin is off the screen. */}
            <Polyline
                positions={geometry.lines}
                pane={LIT_TRACK_PANE}
                pathOptions={{ color, weight: 15, opacity: nextOffline || geometry.fading ? 0 : 0.22 * opacity, lineCap: 'round' }}
            >
                {popup}
            </Polyline>
            {geometry.fading
                ? geometry.fading.map((piece, i) => (
                    <Polyline key={`fade-${i}`} positions={piece} pane={LIT_TRACK_PANE} interactive={false}
                        pathOptions={{ color, weight: 6, opacity: opacity * (1 - i / FADE_PIECES), lineCap: 'butt' }} />
                ))
                : (
                    <Polyline positions={geometry.lines} pane={LIT_TRACK_PANE} interactive={false}
                        // Leaflet keeps the old dashes when dashArray is left out, so it is always set.
                        pathOptions={{ color, weight: 6, opacity, lineCap: nextOffline ? 'butt' : 'round', dashArray: nextOffline ? '12 9' : '' }} />
                )}
            {geometry.chevrons.length > 0 && (
                <>
                    <Polyline positions={geometry.chevrons} pane={LIT_TRACK_PANE} interactive={false}
                        pathOptions={{ color: mapTheme === 'dark' ? '#111' : '#fff', weight: 7, opacity: 1 }} />
                    <Polyline positions={geometry.chevrons} pane={LIT_TRACK_PANE} interactive={false}
                        pathOptions={{ color, weight: 3, opacity: 1 }} />
                </>
            )}
        </>
    );
};

interface GroupPinProps {
    group: TrainGroup;
    position: TrackPoint;
    zoom: number;
    size: number;
    mapTheme: 'dark' | 'light';
    trainColor: TrainColor;
    trackColor?: string;
    popup: React.ReactNode;
}

const GroupPin: React.FC<GroupPinProps> = ({ group, position, zoom, size, mapTheme, trainColor, trackColor, popup }) => {
    const { kind, dimmed, trains } = group;
    const count = trains.length;
    const isLocal = trains.every(train => train.isLocal);
    const rotations = pinRotations(group, position, zoom).join(',');
    // Built only when something it shows changes: a new icon makes Leaflet replace the marker's DOM element.
    const icon = useMemo(
        () => createUnheardTrainIcon({
            kind, dimmed, count, isLocal, trackColor, trainColor, mapTheme, size,
            rotations: rotations ? rotations.split(',').map(Number) : [],
        }),
        [kind, dimmed, count, isLocal, trackColor, trainColor, mapTheme, size, rotations]
    );
    return (
        <Marker position={position} icon={icon} pane="telemetryPane" zIndexOffset={-10000} title={describePlace(group)}>
            {popup}
        </Marker>
    );
};

interface GroupDetailsProps {
    group: TrainGroup;
    tracking: (train: TrainBetweenBeacons) => TrackingDisplay;
    hourFormat: string;
    now: number;
    onTrackClick: (train: TrainBetweenBeacons) => void;
}

const GroupDetails: React.FC<GroupDetailsProps> = ({ group, tracking, hourFormat, now, onTrackClick }) => (
    <div>
        <strong>{describePlace(group)}</strong><br />
        {describeCertainty(group)}
        {group.offlineBeacons.length > 0 && (
            <><br />{group.offlineBeacons.join(' and ')} may not hear {group.trains.length === 1 ? 'it' : 'them'} arrive: the antenna is offline.</>
        )}
        {group.trains.map(train => {
            const { isTracked, trackColor, trackedSymbol } = tracking(train);
            const next = describeNext(train);
            const left = train.reportedStopped || group.kind === 'unknown' ? 'Last heard' : `Left ${train.beaconName}`;
            return (
                <div key={train.mapPinID} style={{ borderTop: '1px solid rgba(128, 128, 128, 0.4)', marginTop: 8, paddingTop: 8 }}>
                    <button
                        type="button"
                        title={isTracked ? 'Tracking' : 'Track this train'}
                        onClick={() => onTrackClick(train)}
                        style={{ display: 'inline-flex', alignItems: 'center', gap: 6, padding: '2px 0', background: 'none', border: 'none', font: 'inherit', cursor: 'pointer', color: isTracked ? trackColor : 'inherit', fontWeight: isTracked ? 700 : 400, textDecoration: isTracked ? 'underline' : 'none' }}
                    >
                        <span style={{ width: 14, height: 14, flexShrink: 0, borderRadius: '50%', border: '1px solid rgba(0, 0, 0, 0.4)', backgroundColor: isTracked ? trackColor : '#ccc', color: isTracked ? '#000' : '#666', fontSize: 9, fontWeight: 900, lineHeight: '14px', textAlign: 'center' }}>T</span>
                        {trackedSymbol?.trim() || (train.shareCode ? `Train ${train.shareCode}` : 'Train')}
                    </button>
                    <br />
                    {train.railroad}{train.direction ? `, ${formatDirection(train.direction).toLowerCase()}` : ''}<br />
                    {left} {format(parseISO(train.lastUpdate), hourFormat === '12' ? 'h:mm aa' : 'HH:mm')}, {formatAge(train.lastUpdate, now)}
                    {next && <><br />{next}</>}
                    {train.reportedStopped && <><br />Not moving when last heard. May still be at {train.beaconName}.</>}
                    {train.status === 'Overdue' && <><br />Overdue, so it may have stopped.</>}
                </div>
            );
        })}
    </div>
);

export default React.memo(TrainsBetweenBeaconsLayer);
