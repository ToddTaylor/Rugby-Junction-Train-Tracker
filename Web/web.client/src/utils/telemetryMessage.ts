import { Telemetry } from '../types/Telemetry';

type Logged = Pick<Telemetry, 'discarded' | 'discardReason' | 'note'>;

export function telemetryStatus(telemetry: Logged): 'Accepted' | 'Discarded' {
  return telemetry.discarded ? 'Discarded' : 'Accepted';
}

/**
 * Why a reading was discarded, or the note on an accepted one. Empty when there is neither.
 * Readings from before notes had their own field keep the note in discardReason.
 */
export function telemetryMessage(telemetry: Logged): string {
  return [telemetry.discardReason, telemetry.note].map((text) => text?.trim()).filter(Boolean).join('. ');
}
