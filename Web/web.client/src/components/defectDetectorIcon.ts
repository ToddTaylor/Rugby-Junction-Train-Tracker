const DETECTOR_ORANGE = '#f28c18';
const DETECTOR_STROKE_DARK = '#ffd8a8';
const DETECTOR_STROKE_LIGHT = '#7c3b00';

/** The orange triangle that marks a defect detector. */
export function buildDetectorIconHtml(width: number, height: number, fontSize: number, mapTheme: 'dark' | 'light') {
    const strokeColor = mapTheme === 'dark' ? DETECTOR_STROKE_DARK : DETECTOR_STROKE_LIGHT;
    const textFill = '#000000';
    const textStroke = mapTheme === 'dark' ? '#fff4e8' : '#fff4e8';
    const textY = Math.round(height * 0.74);

    return `
        <svg width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" xmlns="http://www.w3.org/2000/svg" style="overflow:visible;filter:drop-shadow(0 1px 2px rgba(0,0,0,0.45));">
            <polygon points="${Math.round(width / 2)},2 2,${height - 2} ${width - 2},${height - 2}" fill="${DETECTOR_ORANGE}" stroke="${strokeColor}" stroke-width="1.6" stroke-linejoin="round" />
            <text x="50%" y="${textY}" text-anchor="middle" font-size="${fontSize}" font-weight="800" font-family="Segoe UI, Arial, sans-serif" fill="${textFill}" stroke="${textStroke}" stroke-width="0.45" paint-order="stroke">D</text>
        </svg>
    `;
}
