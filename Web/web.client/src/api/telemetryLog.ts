import { Telemetry } from '../types/Telemetry';

export type TelemetryLogFilters = {
    beaconNames: string[];
    sources: string[];
    /** Comma-separated IDs, as typed. */
    addressIds: string;
    trainIds: string;
    pinIds: string;
};

export type TelemetryLogQuery = {
    filters: TelemetryLogFilters;
    page: number;
    pageSize: number;
    /** Newest first when left out. */
    sort?: { field: string; descending: boolean };
};

export type TelemetryLogPage = {
    rows: Telemetry[];
    totalCount: number;
    /** Every beacon that has telemetry, whatever the filters. */
    beaconNames: string[];
};

const MAX_ID = 2147483647;
const NO_MATCH_ID = -1;

/** The IDs in a typed filter. Text without any valid ID matches nothing, rather than showing every row. */
export function parseIds(text: string): number[] {
    const tokens = text.split(',').map(token => token.trim()).filter(Boolean);
    const ids = tokens.filter(token => /^\d+$/.test(token)).map(Number).filter(id => id <= MAX_ID);
    return tokens.length > 0 && ids.length === 0 ? [NO_MATCH_ID] : ids;
}

export function telemetryLogParams({ filters, page, pageSize, sort }: TelemetryLogQuery): URLSearchParams {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    filters.beaconNames.forEach(name => params.append('beaconNames', name));
    filters.sources.forEach(source => params.append('sources', source));
    parseIds(filters.addressIds).forEach(id => params.append('addressIDs', String(id)));
    parseIds(filters.trainIds).forEach(id => params.append('trainIDs', String(id)));
    parseIds(filters.pinIds).forEach(id => params.append('mapPinIDs', String(id)));
    if (sort) {
        params.set('sortBy', sort.field);
        params.set('descending', String(sort.descending));
    }
    return params;
}

export async function getTelemetryLogPage(query: TelemetryLogQuery, signal?: AbortSignal): Promise<TelemetryLogPage> {
    const response = await fetch(`${import.meta.env.VITE_API_URL}/api/v1/Telemetries?${telemetryLogParams(query)}`, {
        headers: {
            'X-Api-Key': import.meta.env.VITE_API_KEY,
            'Content-Type': 'application/json'
        },
        signal
    });
    if (!response.ok) throw new Error('Failed to fetch telemetries');

    const { data, totalCount, beaconNames } = await response.json();
    return { rows: data, totalCount, beaconNames };
}
