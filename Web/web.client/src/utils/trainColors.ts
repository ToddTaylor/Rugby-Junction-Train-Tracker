/**
 * The colors a user can choose for trains between beacons, with a shade for each map theme. None of them is the green
 * or red of a moving or stopped train. The server accepts only these names (UserSettingsDTO).
 */
export const TRAIN_COLORS = {
    white: { name: { dark: 'White', light: 'Slate' }, dark: '#e6ebf2', light: '#37424f' },
    sand: { name: 'Sand', dark: '#d8bd8a', light: '#84683a' },
    amber: { name: 'Amber', dark: '#ffb52e', light: '#b85c00' },
    violet: { name: 'Violet', dark: '#b9a3f5', light: '#6a4bc0' },
    teal: { name: 'Teal', dark: '#5cc8c2', light: '#0b746f' },
    rose: { name: 'Rose', dark: '#eb9fbd', light: '#a83a6c' },
} as const;

export type TrainColor = keyof typeof TRAIN_COLORS;

export const TRAIN_COLOR_NAMES = Object.keys(TRAIN_COLORS) as TrainColor[];

export function trainColorLabel(color: TrainColor, mapTheme: 'dark' | 'light'): string {
    const { name } = TRAIN_COLORS[color];
    return typeof name === 'string' ? name : name[mapTheme];
}
