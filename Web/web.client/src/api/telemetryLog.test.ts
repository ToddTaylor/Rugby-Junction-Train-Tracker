import { describe, expect, it } from 'vitest';
import { parseIds, telemetryLogParams } from './telemetryLog';

const noFilters = { beaconNames: [], sources: [], addressIds: '', trainIds: '', pinIds: '' };

describe('parseIds', () => {
    it('reads comma-separated IDs and skips what is not an ID', () => {
        expect(parseIds(' 123, 456,,abc')).toEqual([123, 456]);
        expect(parseIds('')).toEqual([]);
    });

    it('matches nothing when the text has no valid ID', () => {
        expect(parseIds('abc')).toEqual([-1]);
        expect(parseIds('99999999999')).toEqual([-1]);
    });
});

describe('telemetryLogParams', () => {
    it('asks for a page without filters', () => {
        expect(telemetryLogParams({ filters: noFilters, page: 2, pageSize: 25 }).toString()).toBe('page=2&pageSize=25');
    });

    it('repeats a filter for each value and passes the sort', () => {
        const params = telemetryLogParams({
            filters: { ...noFilters, beaconNames: ['A, B', 'C'], sources: ['EOT'], addressIds: '1,2', trainIds: '3', pinIds: '4' },
            page: 0,
            pageSize: 10,
            sort: { field: 'addressID', descending: false }
        });

        expect(params.getAll('beaconNames')).toEqual(['A, B', 'C']);
        expect(params.getAll('sources')).toEqual(['EOT']);
        expect(params.getAll('addressIDs')).toEqual(['1', '2']);
        expect(params.getAll('trainIDs')).toEqual(['3']);
        expect(params.getAll('mapPinIDs')).toEqual(['4']);
        expect(params.get('sortBy')).toBe('addressID');
        expect(params.get('descending')).toBe('false');
    });
});
