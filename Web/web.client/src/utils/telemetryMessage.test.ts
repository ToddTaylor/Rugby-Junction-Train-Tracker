import { describe, expect, it } from 'vitest';
import { telemetryMessage, telemetryStatus } from './telemetryMessage';

describe('telemetry status and message', () => {
  it('shows why a reading was discarded', () => {
    const reading = { discarded: true, discardReason: 'DPU Ping-Pong' };
    expect(telemetryStatus(reading)).toBe('Discarded');
    expect(telemetryMessage(reading)).toBe('DPU Ping-Pong');
  });

  it('shows the note of an accepted reading, which is not a discard', () => {
    const reading = { discarded: false, note: 'Combined pin 5 (DPU train 112) into this pin' };
    expect(telemetryStatus(reading)).toBe('Accepted');
    expect(telemetryMessage(reading)).toBe('Combined pin 5 (DPU train 112) into this pin');
  });

  it('shows an older note stored as a discard reason, and nothing when there is no message', () => {
    expect(telemetryMessage({ discarded: false, discardReason: 'No (Second Train with same Address ID)' })).toBe('No (Second Train with same Address ID)');
    expect(telemetryMessage({ discarded: false, note: null })).toBe('');
  });
});
