import { useEffect, useState } from 'react';
import PassengerTelemetryMarker from './PassengerTelemetryMarker';
import { PassengerMapPin } from '../types/PassengerMapPin';
import { ESTIMATE_TICK_MS } from '../utils/passengerPosition';

type Props = {
  pins: PassengerMapPin[];
  zoom: number;
  mapTheme: 'dark' | 'light';
};

function getMarkerSize(zoom: number): number {
  return Math.max(10, Math.min(40, 28 + (zoom - 11) * 2));
}

const PassengerTelemetryMarkers: React.FC<Props> = ({ pins, zoom, mapTheme }) => {
  const size = getMarkerSize(zoom);
  const visiblePins = pins.filter(pin => !pin.isStale);
  const anyMoving = visiblePins.some(pin => pin.velocity > 0);
  const [now, setNow] = useState(() => Date.now());

  // Moves the pins of moving trains along their estimated path between position reports.
  useEffect(() => {
    if (!anyMoving) {
      return;
    }

    setNow(Date.now());
    const timer = window.setInterval(() => setNow(Date.now()), ESTIMATE_TICK_MS);
    return () => window.clearInterval(timer);
  }, [anyMoving]);

  return (
    <>
      {visiblePins.map((pin) => (
        <PassengerTelemetryMarker
          key={`passenger-${pin.trainId}`}
          pin={pin}
          size={size}
          mapTheme={mapTheme}
          now={now}
        />
      ))}
    </>
  );
};

export default PassengerTelemetryMarkers;
