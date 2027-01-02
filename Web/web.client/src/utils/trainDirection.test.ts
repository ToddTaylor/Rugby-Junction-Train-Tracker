import { describe, expect, it } from 'vitest';
import { formatDirection, getArrowRotation } from './trainDirection';

describe('getArrowRotation', () => {
    it('follows the track, whatever the timetable direction is', () => {
        expect(getArrowRotation(289, 'N')).toBe(289);
        expect(formatDirection('N')).toBe('Northbound');
    });

    it('points due north for a heading of zero', () => {
        expect(getArrowRotation(0, 'N')).toBe(0);
    });

    it.each([['NW', 315], ['E', 90], ['s', 180]])('uses the compass direction %s of a train without a heading', (direction, rotation) => {
        expect(getArrowRotation(null, direction)).toBe(rotation);
    });

    it('is null when the direction is not known', () => {
        expect(getArrowRotation(null, null)).toBeNull();
        expect(getArrowRotation(undefined, undefined)).toBeNull();
    });
});
