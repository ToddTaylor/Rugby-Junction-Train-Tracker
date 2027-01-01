import type { MapPin } from '../types/MapPin';
import type { TrackedPin } from '../services/trackedPins';

/** What a train marker shows about the user's tracked pin for it. */
export interface TrackingDisplay {
    isTracked: boolean;
    trackColor?: string;
    trackedSymbol?: string;
}

/**
 * Looks up how each train should show the user's tracked pins. A train counts as tracked, and takes its color,
 * from a tracked pin with the same ID; its symbol comes from that pin or, failing that, one with the same share code.
 * Each marker then gets plain values, so a change to one tracked pin re-renders only the train it belongs to.
 */
export function buildTrackingLookup(trackedPins: TrackedPin[]): (pin: Pick<MapPin, 'id' | 'shareCode'>) => TrackingDisplay {
    const byId = new Map<string, TrackedPin>();
    const byShareCode = new Map<string, TrackedPin>();
    for (const trackedPin of trackedPins) {
        const id = String(trackedPin.id);
        if (!byId.has(id)) byId.set(id, trackedPin);
        if (trackedPin.shareCode && !byShareCode.has(trackedPin.shareCode)) byShareCode.set(trackedPin.shareCode, trackedPin);
    }

    return pin => {
        const tracked = byId.get(String(pin.id));
        const forSymbol = tracked ?? (pin.shareCode ? byShareCode.get(pin.shareCode) : undefined);
        return {
            isTracked: !!tracked,
            trackColor: tracked?.color,
            trackedSymbol: forSymbol?.symbol,
        };
    };
}

function addressesOverlap(trackedPin: TrackedPin, mapPin: MapPin): boolean {
    return Array.isArray(trackedPin.addresses) && Array.isArray(mapPin.addresses) && trackedPin.addresses.some(a =>
        mapPin.addresses!.some(b => a.id === String(b.addressID) && a.source === b.source)
    );
}

function newestFirst(a: MapPin, b: MapPin): number {
    return new Date(b.lastUpdate).getTime() - new Date(a.lastUpdate).getTime();
}

/**
 * Finds the live map pin a tracked pin follows. The map pin with the tracked pin's ID always wins: the server
 * moves that same map pin from beacon to beacon. Only when it is not loaded does this fall back to a pin with the
 * same share code, then the most recently updated pin sharing an address. An older pin can share an address
 * (a second train with the same address ID), and taking it would put the tracked train back where it was.
 */
export function findMapPinForTrackedPin(trackedPin: TrackedPin, mapPins: MapPin[]): MapPin | undefined {
    const byId = mapPins.find(mp => String(mp.id) === String(trackedPin.id));
    if (byId) return byId;

    if (trackedPin.shareCode) {
        const byShareCode = mapPins.find(mp => !!mp.shareCode && mp.shareCode === trackedPin.shareCode);
        if (byShareCode) return byShareCode;
    }

    return mapPins.filter(mp => addressesOverlap(trackedPin, mp)).sort(newestFirst)[0];
}

/**
 * True when the tracked pin's saved location, share code, or addresses no longer match its live map pin.
 * IDs are compared as strings: the saved location holds strings, and the server sends numbers.
 */
export function trackedPinNeedsRefresh(trackedPin: TrackedPin, mapPin: MapPin): boolean {
    const mapAddresses = Array.isArray(mapPin.addresses)
        ? mapPin.addresses.map(addr => ({ id: String(addr.addressID), source: addr.source }))
        : undefined;

    const locationChanged = String(trackedPin.lastBeaconID ?? '') !== String(mapPin.beaconID ?? '')
        || String(trackedPin.lastSubdivisionID ?? '') !== String(mapPin.subdivisionID ?? '');
    const shareCodeChanged = !!mapPin.shareCode && trackedPin.shareCode !== mapPin.shareCode;
    const addressesChanged = !!mapAddresses && (
        !trackedPin.addresses ||
        trackedPin.addresses.length !== mapAddresses.length ||
        trackedPin.addresses.some((a, idx) => a.id !== mapAddresses[idx].id || a.source !== mapAddresses[idx].source)
    );

    return locationChanged || shareCodeChanged || addressesChanged;
}

/** A tracked train not heard for this long is left off the map until it is heard again. */
export const TRACKED_TRAIN_HIDE_AFTER_MINUTES = 60;

/**
 * The tracked pins to show on the map: those whose train was heard within TRACKED_TRAIN_HIDE_AFTER_MINUTES.
 * The last-heard time is the live map pin's, or, when that pin is not loaded, the time the server sent with the
 * tracked pin. A tracked pin with neither is shown. Tracking itself is kept, so the train reappears when heard again.
 */
export function visibleTrackedPins(trackedPins: TrackedPin[], mapPins: MapPin[], nowMs: number): TrackedPin[] {
    const maxAgeMs = TRACKED_TRAIN_HIDE_AFTER_MINUTES * 60_000;
    return trackedPins.filter(trackedPin => {
        const mapPin = findMapPinForTrackedPin(trackedPin, mapPins);
        const lastHeard = mapPin?.lastUpdate ? new Date(mapPin.lastUpdate).getTime() : trackedPin.lastHeard;
        return lastHeard === undefined || Number.isNaN(lastHeard) || nowMs - lastHeard <= maxAgeMs;
    });
}

/**
 * True when two tracked pin lists hold the same data. The map re-reads tracked pins from storage every few
 * seconds; keeping the old array when nothing changed stops each read from re-rendering the whole map.
 */
export function sameTrackedPins(a: TrackedPin[], b: TrackedPin[]): boolean {
    return a === b || JSON.stringify(a) === JSON.stringify(b);
}
