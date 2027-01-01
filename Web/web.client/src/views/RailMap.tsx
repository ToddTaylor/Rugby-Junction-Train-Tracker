import React, { lazy, Suspense, useEffect, useState, useRef, useMemo, useCallback } from 'react';
import HamburgerMenu from '../components/HamburgerMenu';
import LegendButton from '../components/LegendButton';
import LegendPanel from '../components/LegendPanel';
import RailroadFilterPanel from '../components/RailroadFilterPanel';
import { List, TrainTrack } from 'lucide-react';
import {
    AttributionControl,
    MapContainer,
    TileLayer,
    useMapEvents
} from 'react-leaflet';
import { LatLngTuple, Map as LeafletMap } from 'leaflet';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import { useSignalR } from '../hooks/useSignalR';
import { useTrackedPinPolling } from '../hooks/useTrackedPinPolling';
import { Beacon, BeaconSubdivision } from '../types/Beacon';
import { MapPin } from '../types/MapPin';
import BeaconMarkers from '../components/BeaconMarkers';
import { latestBeaconUpdate } from '../utils/beaconSubdivisions';
import { trackStyle } from '../utils/trackStyle';
import { usesHalfLife } from '../utils/pinAge';
import TelemetryMarkers from '../components/TelemetryMarkers';
import TrainsBetweenBeaconsLayer, { LIT_TRACK_PANE } from '../components/TrainsBetweenBeaconsLayer';
import PassengerTelemetryMarkers from '../components/PassengerTelemetryMarkers';
import MilepostLayer from '../components/MilepostLayer';
import DefectDetectorLayer from '../components/DefectDetectorLayer';
import UserLocationPin from '../components/UserLocationPin';
import FindMeControl from '../components/FindMeControl';
import { getTrackedMapPins, updateTrackedPinLocation, refreshTrackedPinsFromApi, applyTrackedPinAddedOrUpdatedFromServer, applyTrackedPinRemovedFromServer, addTrackedMapPinByShareCode } from '../services/trackedPins';
import { metersToLongitudeDegrees, pixelsToMeters } from '../utils/geo';
import { updateMapPins, updateBeacon, removeBeacon, removeMapPin } from '../utils/updateHelpers';
import { useRailways } from '../hooks/useRailways';
import { useBeacons } from '../hooks/useBeacons';
import { useMileposts } from '../hooks/useMileposts';
import { useDefectDetectors } from '../hooks/useDefectDetectors';
import { useTelemetryPins } from '../hooks/useTelemetryPins';
import { useTrainsBetweenBeacons } from '../hooks/useTrainsBetweenBeacons';
import { useStaleRefresh } from '../hooks/useStaleRefresh';
import { useAuth } from '../hooks/useAuth';
import { invalidateBeaconHistoryCache } from '../services/mapPinsHistory';
import { parseSessionRoles } from '../utils/roles';
import { PassengerMapPin } from '../types/PassengerMapPin';
import { DEFAULT_SELECTED_OWNERS, isTrackSelected, summarizeOwners } from '../utils/railroadOwners';
import { withoutNormalPin } from '../utils/trainsBetweenBeacons';
import { getPassengerMapPins } from '../api/passengerMapPins';
import { checkSession } from '../api/auth';
import LiveStatusBanner from '../components/LiveStatusBanner';
import AccessEndingBanner from '../components/AccessEndingBanner';
import { AccessEnding } from '../utils/accessEnding';
import { findMapPinForTrackedPin, sameTrackedPins, trackedPinNeedsRefresh, visibleTrackedPins } from '../utils/trackingDisplay';

const ICON_CACHE_BUSTER = import.meta.env.VITE_APP_VERSION
    ? `?v=${import.meta.env.VITE_APP_VERSION}`
    : '';

const TILE_URL = "https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png";
const TILE_ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors';

// Dark mode uses Esri's Dark Gray Canvas, which has minimal land-use shading so tracks and beacons stand out.
// Labels come from a separate reference layer drawn on top of the base.
const DARK_TILE_URL = "https://services.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Base/MapServer/tile/{z}/{y}/{x}";
const DARK_LABELS_TILE_URL = "https://services.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Reference/MapServer/tile/{z}/{y}/{x}";
// Kept short so it fits on one line on phones; the data providers are still credited as Esri requires.
const DARK_TILE_ATTRIBUTION = '&copy; <a href="https://www.esri.com/">Esri</a>, HERE, Garmin, &copy; <a href="https://www.openstreetmap.org/copyright">OSM</a>';
const DARK_TILE_MAX_NATIVE_ZOOM = 16;
const DARK_TILE_ZOOMED_IN_MIN_ZOOM = 11;

const fallbackCenter: LatLngTuple = [44.524570, -89.567290]; // Default if location fails
const MILEPOST_LABEL_MIN_ZOOM = 12;

// The history modal brings in the data grid, which the map does not otherwise need, so it downloads on first use.
const BeaconHistoryModal = lazy(() => import('../components/BeaconHistoryModal').then(m => ({ default: m.BeaconHistoryModal })));

/**
 * Keeps the map's zoom and center in state and saved for the next visit. Declared outside RailMap so it keeps
 * its identity; a component declared inside would be a new type on every render, remounted each time.
 */
function MapViewListener({ onZoomChange, onCenterChange }: {
    onZoomChange: (zoom: number) => void;
    onCenterChange: (center: LatLngTuple) => void;
}) {
    const saveView = (map: LeafletMap) => {
        const center: LatLngTuple = [map.getCenter().lat, map.getCenter().lng];
        onCenterChange(center);
        localStorage.setItem('mapState', JSON.stringify({ center, zoom: map.getZoom() }));
        return center;
    };

    useMapEvents({
        zoomend: (e) => {
            onZoomChange(e.target.getZoom());
            saveView(e.target);
        },
        moveend: (e) => {
            saveView(e.target);
        }
    });
    return null;
}

const RailMap: React.FC = () => {
        // On mount, sign out a user whose token is no longer good, for example after being deactivated, and warn a
        // user whose access ends within a month.
        const [accessEnding, setAccessEnding] = useState<AccessEnding | null>(null);
        useEffect(() => {
            checkSession().then(setAccessEnding);
        }, []);
    // Use cached location and zoom if available, else fallbackCenter and default zoom
    const savedMapState = JSON.parse(localStorage.getItem('mapState') || 'null');
    const [mapZoom, setMapZoom] = useState<number>(savedMapState?.zoom || 7);
    const [mapCenter, setMapCenter] = useState<LatLngTuple>(savedMapState?.center || fallbackCenter);
    const [mapTheme, setMapTheme] = useState(() => localStorage.getItem('mapTheme') || 'dark');
    const [mapReady, setMapReady] = useState(false);
    const [hourFormat, setHourFormat] = useState(() => localStorage.getItem('hourFormat') || '24');
    const [milepostLayerVisible, setMilepostLayerVisible] = useState(() => {
        const saved = localStorage.getItem('milepostLayerVisible');
        return saved !== 'false';
    });
    const [defectDetectorLayerVisible, setDefectDetectorLayerVisible] = useState(() => {
        const saved = localStorage.getItem('defectDetectorLayerVisible');
        return saved !== 'false';
    });
    // Railroad owner codes whose tracks are highlighted; the other tracks are dimmed.
    const [selectedRailroads, setSelectedRailroads] = useState<Set<string>>(() => {
        try {
            const saved = JSON.parse(localStorage.getItem('selectedRailroads') || 'null');
            if (Array.isArray(saved)) return new Set(saved);
        } catch { /* fall back to the default */ }
        return new Set(DEFAULT_SELECTED_OWNERS);
    });
    const [railroadPanelOpen, setRailroadPanelOpen] = useState(false);
    const [legendOpen, setLegendOpen] = useState(false);
    const closeLegend = useCallback(() => setLegendOpen(false), []);

    // Modal state for beacon history
    const [historyModalOpen, setHistoryModalOpen] = useState(false);
    const [historyModalUsed, setHistoryModalUsed] = useState(false);
    const [selectedBeaconID, setSelectedBeaconID] = useState<string>('');
    const [selectedBeaconName, setSelectedBeaconName] = useState<string>('');
    const [selectedSubdivisionID, setSelectedSubdivisionID] = useState<string | undefined>(undefined);
    const [selectedRailroad, setSelectedRailroad] = useState<string | undefined>(undefined);
    const [selectedSubdivision, setSelectedSubdivision] = useState<string | undefined>(undefined);
    // Every subdivision through the clicked beacon, when the location carries more than one
    // (a junction such as Junction City). Undefined for ordinary single-subdivision beacons.
    const [selectedSubdivisions, setSelectedSubdivisions] = useState<BeaconSubdivision[] | undefined>(undefined);

    // Auth for admin button
    const { session, logout } = useAuth();
    const { canViewSupportAddresses, isAdmin, isCustodian } = parseSessionRoles(session?.roles);

    // Use custom hooks for data
    const { trackData, trackDataLoading } = useRailways();
    const railroadOwners = useMemo(() => summarizeOwners(trackData), [trackData]);
    const { beacons, beaconsLoaded, setBeacons, refreshBeacons } = useBeacons();
    const { mapPins, setMapPins, refreshMapPins } = useTelemetryPins();
    const {
        trainsBetweenBeacons, beaconSegments, refreshTrainsBetweenBeacons, applyTrainsBetweenBeaconsUpdate, removeTrainBetweenBeacons
    } = useTrainsBetweenBeacons();
    const [passengerMapPins, setPassengerMapPins] = useState<PassengerMapPin[]>([]);
    const { milepostPoints } = useMileposts();
    const { defectDetectors } = useDefectDetectors();

    // Track the current tracked pins in state to trigger re-renders when they change. Tracked pins are re-read
    // every few seconds; the old array is kept when nothing changed, so those reads do not re-render the map.
    const [trackedPinsState, setTrackedPinsStateRaw] = useState(() => getTrackedMapPins());
    const setTrackedPinsState = useCallback((next: ReturnType<typeof getTrackedMapPins>) => {
        setTrackedPinsStateRaw(prev => sameTrackedPins(prev, next) ? prev : next);
    }, []);

    // Provide a global callback for TelemetryMarker to update tracked pins from API
    // (This is a workaround for prop drilling; in a real app, use context or a state manager)
    (window as any).setTrackedPinsStateFromApi = setTrackedPinsState;

    // On mount, pull latest tracked pins from API (syncs cache + state)
    useEffect(() => {
        refreshTrackedPinsFromApi().then(setTrackedPinsState).catch(() => {
            // fallback silently to cached state
        });
    }, [setTrackedPinsState]);

    const refreshPassengerPins = useCallback(async () => {
        const response = await getPassengerMapPins();
        if (response.errors.length > 0) {
            console.error('Error fetching passenger map pins:', response.errors.join(', '));
            return;
        }

        setPassengerMapPins((response.data || []).filter(pin => !pin.isStale));
    }, []);

    useEffect(() => {
        refreshPassengerPins();
    }, [refreshPassengerPins]);

    // Re-fetches everything the map shows live. Used after the tab was hidden long enough to be stale, and
    // when the SignalR connection comes back, because messages sent while it was down are not replayed.
    // Rejects when the train pins or beacons cannot be fetched.
    const refreshLiveData = async () => {
        await Promise.all([refreshMapPins(), refreshBeacons()]);
        mergeLatestBeaconUpdates();
        refreshPassengerPins();
        refreshTrainsBetweenBeacons().catch(error => console.error('Error fetching trains between beacons:', error));
        refreshTrackedPinsFromApi().then(setTrackedPinsState).catch(() => {
            // fallback silently to cached state
        });
    };

    useEffect(() => {
        window.mapPins = mapPins;
    }, [mapPins]);

    useEffect(() => {
        if (!session?.token) {
            return;
        }

        const url = new URL(window.location.href);
        const shareCode = url.searchParams.get('share');
        if (!shareCode) {
            return;
        }

        addTrackedMapPinByShareCode(shareCode)
            .then(setTrackedPinsState)
            .catch((error) => {
                console.error('Failed to redeem shared train:', error);
                alert(error instanceof Error ? error.message : 'Failed to open shared train.');
            })
            .finally(() => {
                url.searchParams.delete('share');
                window.history.replaceState({}, '', `${url.pathname}${url.search}${url.hash}`);
            });
    }, [session?.token, setTrackedPinsState]);

    // Periodically refresh tracked pins state (to handle expiration and updates)
    useEffect(() => {
        const interval = setInterval(() => {
            setTrackedPinsState(getTrackedMapPins());
        }, 5000); // Refresh cache view every 5 seconds
        
        // Listen for storage events (changes in other tabs/windows) - update from cache
        const handleStorageChange = () => {
            setTrackedPinsState(getTrackedMapPins()); // immediate update from cache
        };
        window.addEventListener('storage', handleStorageChange);

        // Refresh from API when tab becomes visible
        const handleVisibilityChange = () => {
            if (!document.hidden) {
                setTrackedPinsState(getTrackedMapPins()); // immediate update from cache
                refreshTrackedPinsFromApi().then(setTrackedPinsState).catch(() => {});
            }
        };
        document.addEventListener('visibilitychange', handleVisibilityChange);
        
        return () => {
            clearInterval(interval);
            window.removeEventListener('storage', handleStorageChange);
            document.removeEventListener('visibilitychange', handleVisibilityChange);
        };
    }, [setTrackedPinsState]);

    // Sync tracked pin locations with current mapPins on load and when mapPins change
    useEffect(() => {
        const trackedPins = getTrackedMapPins();
        if (trackedPins.length === 0 || mapPins.length === 0) return;
        
        let updatePromises: Promise<any>[] = [];
        trackedPins.forEach(tracked => {
            const mapPin = findMapPinForTrackedPin(tracked, mapPins);
            if (mapPin && mapPin.beaconID && mapPin.subdivisionID) {
                if (trackedPinNeedsRefresh(tracked, mapPin)) {
                    updatePromises.push(updateTrackedPinLocation(tracked.id, mapPin.beaconID, mapPin.subdivisionID, mapPin.beaconName));
                }
            }
        });
        if (updatePromises.length > 0) {
            Promise.all(updatePromises).then((results) => {
                // Use the latest result from the backend
                setTrackedPinsState(results[results.length - 1] || getTrackedMapPins());
            });
        }
    }, [mapPins, setTrackedPinsState]);

    // SignalR updates
    const { status: liveStatus } = useSignalR({
        Reconnected: () => {
            refreshLiveData().catch(error => console.warn('Refresh after reconnecting failed:', error));
        },
        MapPinUpdate: (mapPin: MapPin) => {
            // Invalidate history cache for this beacon to ensure fresh data on next fetch
            invalidateBeaconHistoryCache(mapPin.beaconID);

            // Tracked pin locations are synced by the effect that runs when mapPins changes.
            setMapPins((prevPins: MapPin[]) => updateMapPins(prevPins, mapPin));
            
            // Update beacon last update map
            if (mapPin.beaconID && mapPin.lastUpdate) {
                setBeaconLastUpdateMap(prev => {
                    const keyComposite = makeBeaconKey(mapPin.beaconID, mapPin.subdivisionID);
                    const existingComposite = prev[keyComposite];
                    if (!existingComposite || new Date(mapPin.lastUpdate) >= new Date(existingComposite.lastUpdate)) {
                        return {
                            ...prev,
                            [keyComposite]: { lastUpdate: mapPin.lastUpdate, direction: mapPin.direction ?? null }
                        };
                    }
                    return prev;
                });
            }
        },
        MapPinRemoved: (mapPinId: number) => {
            setMapPins((prevPins: MapPin[]) => removeMapPin(prevPins, mapPinId));
            removeTrainBetweenBeacons(mapPinId);
        },
        TrainsBetweenBeaconsUpdate: applyTrainsBetweenBeaconsUpdate,
        BeaconUpdate: (beaconBatch: any[]) => {
            setBeacons((prevBeacons: Beacon[]) => {
                let updated = prevBeacons;
                beaconBatch.forEach(b => {
                    // Map DTO field names to frontend Beacon type
                    // Server sends: beaconID, beaconName, railroadID, railroadName, subdivisionID, subdivisionName
                    // Frontend uses: beaconID, beaconName, railroadID, railroad, subdivisionID, subdivision
                    const mappedBeacon: Beacon = {
                        beaconID: b.beaconID,
                        beaconName: b.beaconName,
                        railroadID: b.railroadID,
                        subdivisionID: b.subdivisionID,
                        railroad: b.railroadName,
                        subdivision: b.subdivisionName,
                        latitude: b.latitude,
                        longitude: b.longitude,
                        milepost: b.milepost,
                        online: b.online,
                        telemetryStale: b.telemetryStale,
                        serverStatus: b.serverStatus,
                        serverStatusReasons: b.serverStatusReasons ?? []
                    };
                    // Filter out beacons with invalid IDs (0 or null/undefined)
                    if (mappedBeacon.beaconID && Number(mappedBeacon.beaconID) !== 0 && mappedBeacon.railroadID && Number(mappedBeacon.railroadID) !== 0) {
                        updated = updateBeacon(updated, mappedBeacon);
                    }
                });
                return updated;
            });
        },
        BeaconRemoved: ({ beaconID, subdivisionID }) => {
            setBeacons((prevBeacons: Beacon[]) => removeBeacon(prevBeacons, beaconID, subdivisionID));
        },
        TrackedPinAdded: (payload: any) => {
            const updated = applyTrackedPinAddedOrUpdatedFromServer(payload);
            setTrackedPinsState(updated);
        },
        TrackedPinUpdated: (payload: any) => {
            const updated = applyTrackedPinAddedOrUpdatedFromServer(payload);
            setTrackedPinsState(updated);
        },
        TrackedPinRemoved: (mapPinId: number) => {
            const updated = applyTrackedPinRemovedFromServer(mapPinId);
            setTrackedPinsState(updated);
        },
        PassengerPinUpdate: (pin: PassengerMapPin) => {
            if (pin.isStale) {
                setPassengerMapPins(prev => prev.filter(existing => existing.trainId !== pin.trainId));
                return;
            }

            setPassengerMapPins(prev => {
                const idx = prev.findIndex(p => p.trainId === pin.trainId);
                if (idx < 0) {
                    return [...prev, pin];
                }

                const next = [...prev];
                next[idx] = pin;
                return next;
            });
        },
        PassengerPinRemoved: ({ trainId, trainNum }: { trainId?: string; trainNum?: string }) => {
            setPassengerMapPins(prev => prev.filter(p => {
                if (trainId) {
                    return p.trainId !== trainId;
                }

                if (trainNum) {
                    return p.trainNum !== trainNum;
                }

                return true;
            }));
        }
    });
    useTrackedPinPolling(liveStatus, setTrackedPinsState);

    // Refresh on wake or when the tab becomes visible again after being hidden long enough to be stale
    useStaleRefresh(refreshLiveData, {
        hiddenThresholdMsMobile: 30_000, // 30s for mobile
        hiddenThresholdMsDesktop: 120_000, // 2m desktop
        hardReloadFallbackMs: 10 * 60_000, // 10 minutes
        enableHardReload: true
    });

    // Calculate marker icon size based on zoom (matches getMarkerSize in TelemetryMarkers.tsx)
    const MARKER_SIZE_PX = Math.max(10, Math.min(40, 28 + (mapZoom - 11) * 2));

    // Memoize sorting, grouping, and offset calculations to avoid recomputation on unrelated renders
    const { groupedPins } = useMemo(() => {
        // Sort pins by lastUpdate, then by direction within each beacon group
        const sorted: MapPin[] = [...mapPins]
            .sort((a, b) => new Date(b.lastUpdate).getTime() - new Date(a.lastUpdate).getTime())
            .map(pin => ({ ...pin }));
        const grouped: { [key: string]: MapPin[] } = {};
        sorted.forEach(pin => {
            const key = `${pin.latitude},${pin.longitude}`;
            (grouped[key] ||= []).push(pin);
        });
        // Now sort each group by direction (nulls last, then alphabetically)
        Object.keys(grouped).forEach(key => {
            grouped[key] = grouped[key].sort((a, b) => {
                if (a.direction === b.direction) return 0;
                if (a.direction === null || a.direction === undefined) return 1;
                if (b.direction === null || b.direction === undefined) return -1;
                return a.direction.localeCompare(b.direction);
            });
        });
        // After sorting by direction, apply spacing for overlapping pins
        const offsets: MapPin[] = [];
        Object.values(grouped).forEach(group => {
            const n = group.length;
            if (n === 1) {
                offsets.push({ ...group[0], longitude: group[0].longitude });
            } else {
                group.forEach((pin, idx) => {
                    const offsetIndex = idx - (n - 1) / 2;
                    // Add a small gap between markers (2 pixels) for better visibility
                    const offsetMeters = pixelsToMeters(MARKER_SIZE_PX + 2, pin.latitude, mapZoom);
                    const offsetDeg = metersToLongitudeDegrees(offsetMeters * offsetIndex, pin.latitude);
                    offsets.push({ ...pin, longitude: pin.longitude + offsetDeg });
                });
            }
        });
        // groupedPins is used for downstream filtering, offsets for marker placement
        return { groupedPins: grouped, offsetMarkers: offsets };
    }, [mapPins, mapZoom]);

    // Prune old pins on a timer so they disappear even if no new data arrives. The age check uses this time
    // rather than the time of each render, so renders between ticks reuse the filtered pins.
    const [pruneNow, setPruneNow] = useState(() => Date.now());
    useEffect(() => {
        const interval = setInterval(() => setPruneNow(Date.now()), 30 * 1000);
        return () => clearInterval(interval);
    }, []);

    // Tracked trains shown under the beacon labels: those heard within the last hour. The previous array is kept
    // while the result is the same, so map pin updates and timer ticks do not re-render every label.
    const labelTrackedPinsRef = useRef<ReturnType<typeof getTrackedMapPins>>([]);
    const labelTrackedPins = useMemo(() => {
        const next = visibleTrackedPins(trackedPinsState, mapPins, pruneNow);
        if (!sameTrackedPins(labelTrackedPinsRef.current, next)) {
            labelTrackedPinsRef.current = next;
        }
        return labelTrackedPinsRef.current;
    }, [trackedPinsState, mapPins, pruneNow]);

    // Build a filtered list of pins that are not older than X minutes (.env variable).
    // For filtering (milliseconds)
    const MAX_PIN_AGE_MINUTES = Number(import.meta.env.VITE_MAX_PIN_AGE_MINUTES);
    const MAX_PIN_AGE_MS = MAX_PIN_AGE_MINUTES * 60 * 1000;
    const filteredPins: MapPin[] = useMemo(() => {
        const list: MapPin[] = [];
        Object.values(groupedPins).forEach(group => {
            group.forEach(pin => {
                const lastUpdate = new Date(pin.lastUpdate).getTime();
                const maxAge = usesHalfLife(pin) ? MAX_PIN_AGE_MS / 2 : MAX_PIN_AGE_MS;
                if (pruneNow - lastUpdate <= maxAge) list.push(pin);
            });
        });
        return list;
    }, [groupedPins, pruneNow, MAX_PIN_AGE_MS]);

    // Group filtered pins by their lat/lng to handle overlapping markers
    const { offsetFilteredMarkers } = useMemo(() => {
        const grouped: { [key: string]: MapPin[] } = {};
        filteredPins.forEach(pin => {
            const key = `${pin.latitude},${pin.longitude}`;
            (grouped[key] ||= []).push(pin);
        });
        const offsets: MapPin[] = [];
        Object.values(grouped).forEach(group => {
            const n = group.length;
            if (n === 1) {
                offsets.push({ ...group[0], longitude: group[0].longitude });
            } else {
                group.forEach((pin, idx) => {
                    const offsetIndex = idx - (n - 1) / 2;
                    // Add a small gap between markers (2 pixels) for better visibility
                    const offsetMeters = pixelsToMeters(MARKER_SIZE_PX + 2, pin.latitude, mapZoom);
                    const offsetDeg = metersToLongitudeDegrees(offsetMeters * offsetIndex, pin.latitude);
                    offsets.push({ ...pin, longitude: pin.longitude + offsetDeg });
                });
            }
        });
        return { offsetFilteredMarkers: offsets };
    }, [filteredPins, mapZoom]);

    // Track last known update time and direction for each beacon, even after pin timeout.
    // Seed from localStorage so a full reload retains prior knowledge.
    // Clear old localStorage format (using railroad/subdivision names) to force refresh with new subdivisionID format
    const [beaconLastUpdateMap, setBeaconLastUpdateMap] = useState<{ [key: string]: { lastUpdate: string; direction: string | null } }>(() => {
        try {
            // Always clear old format on load to force refresh with new subdivisionID-based keys
            localStorage.removeItem('beaconLastUpdateMap');
        } catch { /* ignore */ }
        return {};
    });

    // Persist map to localStorage whenever it changes (lightweight JSON)
    useEffect(() => {
        try { localStorage.setItem('beaconLastUpdateMap', JSON.stringify(beaconLastUpdateMap)); } catch { /* ignore quota */ }
    }, [beaconLastUpdateMap]);

    // Helper to merge latest beacon timestamps from API
    const makeBeaconKey = (beaconID: string | number, subdivisionID?: string | number) => {
        return `${beaconID}${subdivisionID ? `|${subdivisionID}` : ''}`;
    };

    async function mergeLatestBeaconUpdates() {
        try {
            const apiUrl = import.meta.env.VITE_API_URL + '/api/v1/MapPins/latest';
            const token = await import('../services/auth').then(mod => mod.getAuthToken());
            const response = await fetch(apiUrl, {
                headers: {
                    ...(token ? { Authorization: `Bearer ${token}` } : {}),
                    'X-Api-Key': import.meta.env.VITE_API_KEY,
                    'Content-Type': 'application/json'
                }
            });
            if (!response.ok) throw new Error(`Failed to fetch latest map pins: ${response.status}`);
            const json = await response.json();
            const items = (json?.data || []) as Array<any>;
            if (!Array.isArray(items)) {
                console.warn('Latest map pins response is not an array:', items);
                return;
            }
            
            setBeaconLastUpdateMap(prev => {
                const updated = { ...prev };
                items.forEach((item: any) => {
                    // Handle both PascalCase (from .NET) and camelCase
                    const beaconID = item.beaconID || item.BeaconID;
                    const subdivisionID = item.subdivisionID || item.SubdivisionID;
                    const lastUpdate = item.lastUpdate || item.LastUpdate;
                    const direction = item.direction || item.Direction;
                    
                    // Skip items with invalid IDs (missing, null, or 0)
                    if (!beaconID || beaconID === 0 || !subdivisionID || subdivisionID === 0 || !lastUpdate) {
                        console.warn('Skipping item with invalid beaconID, subdivisionID, or lastUpdate:', item);
                        return;
                    }
                    
                    const keyComposite = makeBeaconKey(beaconID, subdivisionID);
                    const existingComposite = updated[keyComposite];
                    if (!existingComposite || new Date(lastUpdate) >= new Date(existingComposite.lastUpdate)) {
                        updated[keyComposite] = { lastUpdate, direction: direction ?? null };
                    }
                });
                return updated;
            });
        } catch (e) {
            console.error('Error merging latest beacon updates:', e);
        }
    }

    // Initial seed
    useEffect(() => { mergeLatestBeaconUpdates(); }, []);

    // Refresh latest timestamps when page becomes visible (soft refresh scenario)
    useEffect(() => {
        function onVisibility() {
            if (document.visibilityState === 'visible') {
                mergeLatestBeaconUpdates();
            }
        }
        document.addEventListener('visibilitychange', onVisibility);
        return () => document.removeEventListener('visibilitychange', onVisibility);
    }, []);

    // Update last train time and direction for each beacon when telemetry pins change
    useEffect(() => {
        if (!mapPins.length) return;
        
        setBeaconLastUpdateMap(prev => {
            const updated = { ...prev };
            mapPins.forEach(pin => {
                if (pin.beaconID && pin.lastUpdate) {
                    const keyComposite = makeBeaconKey(pin.beaconID, pin.subdivisionID);
                    const prevEntryComposite = updated[keyComposite];
                    if (!prevEntryComposite || new Date(pin.lastUpdate) >= new Date(prevEntryComposite.lastUpdate)) {
                        updated[keyComposite] = {
                            lastUpdate: pin.lastUpdate,
                            direction: pin.direction ?? null
                        };
                    }
                }
            });
            return updated;
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [mapPins]);

    // Build a map of pins by id for TelemetryMarkers (only non-expired pins)
    const telemetryPins = useMemo(() => {
        const byId: { [id: string]: MapPin } = {};
        offsetFilteredMarkers.forEach(pin => {
            byId[pin.id] = pin;
        });
        return byId;
    }, [offsetFilteredMarkers]);

    // Trains drawn between beacons: those whose normal pin has left the map.
    const trainsWithoutPin = useMemo(
        () => withoutNormalPin(trainsBetweenBeacons, mapPins, filteredPins),
        [trainsBetweenBeacons, mapPins, filteredPins]
    );

    const handleBeaconClick = useCallback((beaconID: string, beaconName: string, subdivisionID?: string, railroad?: string, subdivision?: string, subdivisions?: BeaconSubdivision[]) => {
        setSelectedBeaconID(beaconID);
        setSelectedBeaconName(beaconName);
        setSelectedSubdivisionID(subdivisionID);
        setSelectedRailroad(railroad);
        setSelectedSubdivision(subdivision);
        setSelectedSubdivisions(subdivisions);
        setHistoryModalOpen(true);
        setHistoryModalUsed(true);
    }, []);

    const handleMapPinDeleted = useCallback((deletedPinId: number) => {
        setMapPins((prevPins: MapPin[]) => prevPins.filter(p => Number(p.id) !== deletedPinId));
        removeTrainBetweenBeacons(deletedPinId);
    }, [setMapPins, removeTrainBetweenBeacons]);

    const handleMapPinLocalStatusChanged = useCallback((updatedPinId: number, isLocal: boolean) => {
        setMapPins((prevPins: MapPin[]) =>
            prevPins.map(pin =>
                Number(pin.id) === updatedPinId
                    ? { ...pin, isLocal }
                    : pin
            )
        );
    }, [setMapPins]);

    // Use ref to get the map instance
    const mapRef = useRef<LeafletMap | null>(null);
    const railLayerRef = useRef<L.GeoJSON | null>(null);
    // Read by the track style callback, which outlives renders because the layer is created once.
    const mapThemeRef = useRef(mapTheme);
    mapThemeRef.current = mapTheme;
    const selectedRailroadsRef = useRef(selectedRailroads);
    selectedRailroadsRef.current = selectedRailroads;

    const styleTrack = useCallback((feature?: GeoJSON.Feature) =>
        trackStyle(mapThemeRef.current, isTrackSelected(feature?.properties, selectedRailroadsRef.current)), []);

    // Applies the current theme and selection to every track, then raises the selected ones so dimmed lines never cover them.
    const restyleTracks = useCallback(() => {
        const layer = railLayerRef.current;
        if (!layer) return;
        layer.setStyle(styleTrack as L.StyleFunction);
        layer.eachLayer(track => {
            const feature = (track as L.Polyline).feature;
            if (isTrackSelected(feature?.properties, selectedRailroadsRef.current)) {
                (track as L.Polyline).bringToFront();
            }
        });
    }, [styleTrack]);

    // Imperative, single-instance GeoJSON layer creation & incremental population to avoid recursive re-render stack overflow
    useEffect(() => {
        if (!mapRef.current) return;
        if (trackDataLoading) return; // wait until loading completes
        if (!trackData) return; // nothing to render yet

        const map = mapRef.current;
        if (!railLayerRef.current) {
            // Thousands of track segments draw far faster on one canvas than as individual SVG paths.
            // The tracks have no click handlers, so they skip hit testing as well.
            railLayerRef.current = L.geoJSON(undefined, {
                style: styleTrack,
                renderer: L.canvas({ padding: 0.5 }),
                interactive: false
            } as L.GeoJSONOptions).addTo(map);
        }
        const layer = railLayerRef.current!;
        layer.clearLayers();

        const features: any[] | undefined = (trackData as any)?.features;
        let pendingChunk: ReturnType<typeof setTimeout> | undefined;
        if (Array.isArray(features)) {
            const featuresArr = features as any[];
            let i = 0;
            const chunkSize = 500; // tune chunk size if needed
            function addNext() {
                const slice = { ...trackData, features: featuresArr.slice(i, i + chunkSize) };
                layer.addData(slice as any);
                i += chunkSize;
                if (i < featuresArr.length) {
                    pendingChunk = setTimeout(addNext, 0); // yield to event loop to keep UI responsive
                } else {
                    restyleTracks();
                }
            }
            addNext();
        } else {
            layer.addData(trackData as any);
        }
        // New track data re-runs this effect; stop adding chunks from the previous run.
        return () => clearTimeout(pendingChunk);
    }, [trackData, trackDataLoading, styleTrack, restyleTracks]);

    // Restyle existing track lines when the map theme or railroad selection changes
    useEffect(() => {
        restyleTracks();
    }, [mapTheme, selectedRailroads, restyleTracks]);

    // Cleanup on unmount
    useEffect(() => {
        return () => {
            if (railLayerRef.current && mapRef.current) {
                mapRef.current.removeLayer(railLayerRef.current);
                railLayerRef.current = null;
            }
        };
    }, []);

    useEffect(() => {
        if (!mapRef.current) return;
        const map = mapRef.current;

        // Remove existing panes if they exist
        const litTrackPane = map.getPane(LIT_TRACK_PANE);
        if (litTrackPane && litTrackPane.parentNode) litTrackPane.parentNode.removeChild(litTrackPane);

        const beaconPane = map.getPane('beaconPane');
        if (beaconPane && beaconPane.parentNode) beaconPane.parentNode.removeChild(beaconPane);

        const beaconLabelPane = map.getPane('beaconLabelPane');
        if (beaconLabelPane && beaconLabelPane.parentNode) beaconLabelPane.parentNode.removeChild(beaconLabelPane);

        const telemetryPane = map.getPane('telemetryPane');
        if (telemetryPane && telemetryPane.parentNode) telemetryPane.parentNode.removeChild(telemetryPane);

        const userLocationPane = map.getPane('userLocationPane');
        if (userLocationPane && userLocationPane.parentNode) userLocationPane.parentNode.removeChild(userLocationPane);

        // Level with the rail lines and the beacons: created between the two, it is drawn over one and under the other.
        map.createPane(LIT_TRACK_PANE).style.zIndex = '400';

        map.createPane('beaconPane');
        const beaconPaneCreated = map.getPane('beaconPane');
        if (beaconPaneCreated) beaconPaneCreated.style.zIndex = '400';

        map.createPane('beaconLabelPane');
        const beaconLabelPaneCreated = map.getPane('beaconLabelPane');
        if (beaconLabelPaneCreated) beaconLabelPaneCreated.style.zIndex = '450';

        map.createPane('telemetryPane');
        const telemetryPaneCreated = map.getPane('telemetryPane');
        if (telemetryPaneCreated) telemetryPaneCreated.style.zIndex = '500';

        map.createPane('userLocationPane');
        const userLocationPaneCreated = map.getPane('userLocationPane');
        if (userLocationPaneCreated) userLocationPaneCreated.style.zIndex = '550';
    }, [mapRef.current]);

    // Load and clean up tracked pins on map load
    useEffect(() => {
        getTrackedMapPins();
    }, []);

    useEffect(() => {
        let wakeLock: any = null;

        async function requestWakeLockAndLocation() {
            try {
                if ('wakeLock' in navigator) {
                    // @ts-ignore
                    wakeLock = await navigator.wakeLock.request('screen');
                    wakeLock.addEventListener('release', () => {
                        console.log('Screen Wake Lock released');
                    });
                    console.log('Screen Wake Lock acquired');
                }
            } catch (err) {
                console.error('Error acquiring wake lock:', err);
            }
        }

        requestWakeLockAndLocation();

        // Re-acquire wake lock if the page becomes visible again
        const handleVisibilityChange = () => {
            if (wakeLock !== null && document.visibilityState === 'visible') {
                requestWakeLockAndLocation();
            }
        };
        document.addEventListener('visibilitychange', handleVisibilityChange);

        return () => {
            document.removeEventListener('visibilitychange', handleVisibilityChange);
            if (wakeLock !== null) {
                wakeLock.release();
            }
        };
    }, []);

    // SOFT REFRESH ON FOCUS: Only refresh data, do NOT reload the page
    useEffect(() => {
        const handleVisibilityChange = () => {
            if (document.visibilityState === 'visible') {
                // fetchRailways(setTracksData, setTrackDataLoaded)
                //     .then(() => fetchBeacons(setBeacons, setBeaconsLoaded))
                //     .then(() => fetchInitialTelemetryPins(setMapPins));
            }
        };
        document.addEventListener('visibilitychange', handleVisibilityChange);
        return () => {
            document.removeEventListener('visibilitychange', handleVisibilityChange);
        };
    }, []);

    // Set or remove the 'dark' class on <body> for global dark mode styling
    useEffect(() => {
        if (mapTheme === 'dark') {
            document.body.classList.add('dark');
        } else {
            document.body.classList.remove('dark');
        }
    }, [mapTheme]);

    // MapContainer's className prop is only applied at mount (react-leaflet
    // freezes it in state), so toggle the tile-darkening class directly on the
    // Leaflet container element whenever the theme changes. mapRef.current isn't
    // populated until Leaflet's map instance is ready (one render after mount),
    // so also re-run once mapReady flips true (set via MapContainer's whenReady
    // prop below) rather than only on [mapTheme] — otherwise the very first
    // mount is missed and the tile filter never applies until the user
    // manually toggles the theme.
    useEffect(() => {
        const container = mapRef.current?.getContainer();
        if (!container) return;
        container.classList.toggle('map-theme-dark', mapTheme === 'dark');
    }, [mapTheme, mapReady]);

    // Zoomed in, the dark base tiles are darkened further so roads and urban areas don't
    // compete with the tracks; zoomed out, land is kept lighter so it stays distinct from water.
    useEffect(() => {
        const container = mapRef.current?.getContainer();
        if (!container) return;
        container.classList.toggle('map-zoomed-in', mapZoom >= DARK_TILE_ZOOMED_IN_MIN_ZOOM);
    }, [mapZoom, mapReady]);

    const handleToggleTheme = () => {
        setMapTheme(prev => {
            const next = prev === 'dark' ? 'light' : 'dark';
            localStorage.setItem('mapTheme', next);
            return next;
        });
    };

    const handleToggleHourFormat = () => {
        setHourFormat(prev => {
            const next = prev === '24' ? '12' : '24';
            localStorage.setItem('hourFormat', next);
            return next;
        });
    };

    const handleToggleMilepostLayer = () => {
        setMilepostLayerVisible(prev => {
            const next = !prev;
            localStorage.setItem('milepostLayerVisible', String(next));
            return next;
        });
    };

    const handleToggleDefectDetectorLayer = () => {
        setDefectDetectorLayerVisible(prev => {
            const next = !prev;
            localStorage.setItem('defectDetectorLayerVisible', String(next));
            return next;
        });
    };

    const updateSelectedRailroads = (next: Set<string>) => {
        setSelectedRailroads(next);
        try { localStorage.setItem('selectedRailroads', JSON.stringify([...next])); } catch { /* ignore quota */ }
    };

    const handleToggleRailroad = (code: string) => {
        const next = new Set(selectedRailroads);
        if (next.has(code)) next.delete(code);
        else next.add(code);
        updateSelectedRailroads(next);
    };

    const cacheBuster = ICON_CACHE_BUSTER;
    const milepostIconSrc = milepostLayerVisible
        ? (mapTheme === 'dark' ? `/icons/milepost-on-dark.svg${cacheBuster}` : `/icons/milepost-on-light.svg${cacheBuster}`)
        : (mapTheme === 'dark' ? `/icons/milepost-off-dark.svg${cacheBuster}` : `/icons/milepost-off-light.svg${cacheBuster}`);
    const defectDetectorIconSrc = defectDetectorLayerVisible
        ? (mapTheme === 'dark' ? `/icons/defect-detector-on-dark.svg${cacheBuster}` : `/icons/defect-detector-on-light.svg${cacheBuster}`)
        : (mapTheme === 'dark' ? `/icons/defect-detector-off-dark.svg${cacheBuster}` : `/icons/defect-detector-off-light.svg${cacheBuster}`);

    const handleLogout = async () => {
        const confirmed = window.confirm("Are you sure you want to log out?");
        if (!confirmed) return;
        try {
            // Get token from session (useAuth)
            const token = session?.token;
            if (token) {
                await fetch(import.meta.env.VITE_API_URL + '/api/v1/auth/logout', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'X-Api-Key': import.meta.env.VITE_API_KEY
                    },
                    body: JSON.stringify(token)
                });
            }
        } finally {
            logout(); // clears rjtt_auth cookie and sessionStorage
            window.location.href = '/login';
        }
    };

    const handleOpenUserGuide = () => {
        window.open('/docs/', '_blank', 'noopener,noreferrer');
    };

    // Hamburger menu state
    const [menuOpen, setMenuOpen] = useState(false);
    // Hamburger icon
    const hamburgerIcon = (
        <img
            src={`/icons/hamburger.svg${cacheBuster}`}
            alt="Menu"
            style={{ width: 32, height: 32 }}
        />
    );
    // Menu items
    const menuItems = [
        {
            icon: <img src={`/icons/settings.svg${cacheBuster}`} alt="Admin settings" style={{ width: 26, height: 26 }} />,
            label: 'Admin Settings',
            onClick: () => { window.location.href = '/admin'; },
            visible: !!canViewSupportAddresses,
        },
        {
            icon: <img src={mapTheme === 'dark' ? `/icons/moon.svg${cacheBuster}` : `/icons/sun.svg${cacheBuster}`} alt={mapTheme === 'dark' ? 'Dark mode' : 'Light mode'} style={{ width: 28, height: 28 }} />,
            label: mapTheme === 'dark' ? 'Dark Mode' : 'Light Mode',
            onClick: handleToggleTheme,
            visible: true,
        },
        {
            icon: (
                <svg width="28" height="28" viewBox="0 0 28 28" fill="none" xmlns="http://www.w3.org/2000/svg">
                    <circle cx="14" cy="14" r="13" stroke="#fff" strokeWidth="2" fill={mapTheme === 'dark' ? '#222' : 'transparent'} />
                    <text x="50%" y="50%" textAnchor="middle" dominantBaseline="central" fontSize="13" fontWeight="bold" fill="#fff">{hourFormat}</text>
                </svg>
            ),
            label: hourFormat === '12' ? '12-hour Format' : '24-hour Format',
            onClick: handleToggleHourFormat,
            visible: true,
        },
        {
            icon: <img src={milepostIconSrc} alt={milepostLayerVisible ? 'Mileposts on' : 'Mileposts off'} style={{ width: 28, height: 28 }} />,
            label: milepostLayerVisible ? 'Mileposts On' : 'Mileposts Off',
            onClick: handleToggleMilepostLayer,
            visible: true,
        },
        {
            icon: <img src={defectDetectorIconSrc} alt={defectDetectorLayerVisible ? 'Defect detectors on' : 'Defect detectors off'} style={{ width: 28, height: 28 }} />,
            label: defectDetectorLayerVisible ? 'Defect Detectors On' : 'Defect Detectors Off',
            onClick: handleToggleDefectDetectorLayer,
            visible: true,
        },
        {
            icon: <TrainTrack color="#fff" size={28} strokeWidth={1.75} aria-hidden="true" />,
            label: 'Railroads',
            onClick: () => setRailroadPanelOpen(true),
            visible: true,
        },
        {
            icon: <List color="#fff" size={28} strokeWidth={1.75} aria-hidden="true" />,
            label: 'Legend',
            onClick: () => setLegendOpen(true),
            visible: true,
        },
        {
            icon: <img src={`/icons/book.svg${cacheBuster}`} alt="User guide" style={{ width: 26, height: 26 }} />,
            label: 'User Guide',
            onClick: handleOpenUserGuide,
            visible: true,
        },
        {
            icon: <img src={`/icons/logout.svg${cacheBuster}`} alt="Log out" style={{ width: 26, height: 26 }} />,
            label: 'Log Out',
            onClick: handleLogout,
            visible: true,
        },
    ];
    return (
        <>
            <AccessEndingBanner ending={accessEnding} />
            <div style={{ position: 'absolute', top: 14, right: 10, zIndex: 1020 }}>
                <button
                    style={{ background: 'none', border: 'none', cursor: 'pointer', padding: 0 }}
                    onClick={() => {
                        setRailroadPanelOpen(false);
                        setMenuOpen(v => !v);
                    }}
                    aria-label="Open menu"
                >
                    {hamburgerIcon}
                </button>
                <HamburgerMenu
                    items={menuItems}
                    open={menuOpen}
                    onClose={() => setMenuOpen(false)}
                />
                <RailroadFilterPanel
                    open={railroadPanelOpen}
                    owners={railroadOwners}
                    selectedOwners={selectedRailroads}
                    onToggleOwner={handleToggleRailroad}
                    onSelectAll={() => updateSelectedRailroads(new Set(railroadOwners.map(owner => owner.code)))}
                    onSelectNone={() => updateSelectedRailroads(new Set())}
                    onSelectDefault={() => updateSelectedRailroads(new Set(DEFAULT_SELECTED_OWNERS))}
                    onClose={() => setRailroadPanelOpen(false)}
                />
            </div>
            <MapContainer
                center={mapCenter}
                zoom={mapZoom}
                style={{ height: historyModalOpen ? '60vh' : '100%', width: '100%', transition: 'height 0.3s' }}
                scrollWheelZoom={true}
                ref={mapRef}
                whenReady={() => setMapReady(true)}
                attributionControl={false}
            >
                {/* Tile attribution is required by the OSM and Esri terms; the "Leaflet" prefix is dropped to keep it compact. */}
                <AttributionControl position="bottomright" prefix={false} />
                <MapViewListener onZoomChange={setMapZoom} onCenterChange={setMapCenter} />
                {mapTheme === 'dark' ? (
                    <>
                        <TileLayer
                            key="dark-base"
                            className="dark-base-tiles"
                            url={DARK_TILE_URL}
                            attribution={DARK_TILE_ATTRIBUTION}
                            maxNativeZoom={DARK_TILE_MAX_NATIVE_ZOOM}
                        />
                        <TileLayer
                            key="dark-labels"
                            url={DARK_LABELS_TILE_URL}
                            maxNativeZoom={DARK_TILE_MAX_NATIVE_ZOOM}
                        />
                    </>
                ) : (
                    <TileLayer
                        key="light"
                        url={TILE_URL}
                        attribution={TILE_ATTRIBUTION}
                    />
                )}

                {milepostLayerVisible && <MilepostLayer
                    mapRef={mapRef}
                    points={milepostPoints}
                    mapZoom={mapZoom}
                    mapCenter={mapCenter}
                    mapTheme={mapTheme as 'dark' | 'light'}
                    minZoom={MILEPOST_LABEL_MIN_ZOOM}
                />}

                {defectDetectorLayerVisible && <DefectDetectorLayer
                    mapRef={mapRef}
                    detectors={defectDetectors}
                    mapZoom={mapZoom}
                    mapCenter={mapCenter}
                    mapTheme={mapTheme as 'dark' | 'light'}
                />}

                {/* Railroad tracks added imperatively via Leaflet GeoJSON layer */}

                {trackDataLoading && (
                    <div style={{
                        position: 'absolute',
                        top: '50%',
                        left: '50%',
                        transform: 'translate(-50%, -50%)',
                        background: 'rgba(0,0,0,0.6)',
                        color: '#fff',
                        padding: '8px 14px',
                        borderRadius: 6,
                        zIndex: 900,
                        fontSize: 14,
                        letterSpacing: '0.5px'
                    }}>
                        Loading railways…
                    </div>
                )}

                <LiveStatusBanner status={liveStatus} />

                {/* Beacon markers */}
                {beaconsLoaded && <BeaconMarkers 
                    pins={beacons} 
                    zoom={mapZoom} 
                    mapTheme={mapTheme as 'dark' | 'light'} 
                    beaconLastUpdateMap={beaconLastUpdateMap}
                    onBeaconClick={handleBeaconClick}
                    trackedPins={labelTrackedPins}
                    mapPins={mapPins}
                    hourFormat={hourFormat}
                />}

                {/* Trains that have gone quiet between two beacons */}
                {beaconsLoaded && <TrainsBetweenBeaconsLayer
                    trains={trainsWithoutPin}
                    segments={beaconSegments}
                    beacons={beacons}
                    normalPins={telemetryPins}
                    trackedPins={trackedPinsState}
                    zoom={mapZoom}
                    size={MARKER_SIZE_PX}
                    mapTheme={mapTheme as 'dark' | 'light'}
                    hourFormat={hourFormat}
                    now={pruneNow}
                    onTrackedPinsChanged={setTrackedPinsState}
                />}

                {/* Telemetry markers */}
                {beaconsLoaded && <TelemetryMarkers
                    pins={telemetryPins}
                    zoom={mapZoom}
                    maxPinAgeMinutes={MAX_PIN_AGE_MINUTES}
                    trackedPins={trackedPinsState}
                    mapTheme={mapTheme as 'dark' | 'light'}
                    hourFormat={hourFormat}
                    canViewSupportAddresses={canViewSupportAddresses}
                    isAdmin={isAdmin}
                    canManageLocalTrains={isAdmin || isCustodian}
                    onMapPinDeleted={handleMapPinDeleted}
                />}

                {beaconsLoaded && (
                    <PassengerTelemetryMarkers
                        pins={passengerMapPins}
                        zoom={mapZoom}
                        mapTheme={mapTheme as 'dark' | 'light'}
                    />
                )}

                <UserLocationPin mapTheme={mapTheme as 'dark' | 'light'} />
                
                <FindMeControl mapRef={mapRef} />

                <LegendButton open={legendOpen} mapTheme={mapTheme as 'dark' | 'light'} onClick={() => setLegendOpen(v => !v)} />

            </MapContainer>

            <LegendPanel open={legendOpen} mapTheme={mapTheme as 'dark' | 'light'} onClose={closeLegend} />

            {/* Beacon History Modal. It is downloaded the first time a beacon is clicked, and stays mounted after that. */}
            {historyModalUsed && <Suspense fallback={null}><BeaconHistoryModal
                open={historyModalOpen}
                onClose={() => setHistoryModalOpen(false)}
                beaconID={selectedBeaconID}
                beaconName={selectedBeaconName}
                subdivisionID={selectedSubdivisionID}
                railroad={selectedRailroad}
                subdivision={selectedSubdivision}
                subdivisions={selectedSubdivisions}
                theme={mapTheme as 'dark' | 'light'}
                lastUpdate={latestBeaconUpdate(beaconLastUpdateMap, { beaconID: selectedBeaconID, subdivisionID: selectedSubdivisionID, subdivisions: selectedSubdivisions })?.lastUpdate}
                mapPins={mapPins}
                trackedPins={trackedPinsState}
                hourFormat={hourFormat}
                canViewSupportAddresses={canViewSupportAddresses}
                isAdmin={isAdmin}
                isCustodian={isCustodian}
                currentUserId={session?.userId ?? null}
                onMapPinLocalStatusChanged={handleMapPinLocalStatusChanged}
            /></Suspense>}
        </>
    );
};

export default RailMap;
