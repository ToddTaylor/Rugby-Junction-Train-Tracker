const DIRECTION_NAMES: Record<string, string> = {
    N: 'Northbound',
    S: 'Southbound',
    E: 'Eastbound',
    W: 'Westbound',
    NE: 'Northeastbound',
    NW: 'Northwestbound',
    SE: 'Southeastbound',
    SW: 'Southwestbound',
    EN: 'Northeastbound',
    ES: 'Southeastbound',
    WN: 'Northwestbound',
    WS: 'Southwestbound',
};

export function formatDirection(direction?: string | null): string {
    return DIRECTION_NAMES[(direction || '').toUpperCase()] || 'Unknown Direction';
}

/**
 * Degrees clockwise to turn an arrow that points north, or null when the direction is not known. The arrow follows the
 * track, so it can point west while the timetable direction in the text is north.
 */
export function getArrowRotation(heading?: number | null, direction?: string | null): number | null {
    if (!direction) return null;
    return heading ?? getCompassRotation(direction);
}

/** For trains recorded before the server sent a heading, whose direction is a compass direction. */
function getCompassRotation(direction: string): number {
    switch (direction.toUpperCase()) {
        case 'N': return 0;
        case 'NE': return 45;
        case 'E': return 90;
        case 'SE': return 135;
        case 'S': return 180;
        case 'SW': return 225;
        case 'W': return 270;
        case 'NW': return 315;
        default: return 0;
    }
}
