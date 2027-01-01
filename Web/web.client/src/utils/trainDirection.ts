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

/** Degrees clockwise to turn an arrow that points north. */
export function getRotation(direction?: string | null): number {
    switch ((direction || '').toUpperCase()) {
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
