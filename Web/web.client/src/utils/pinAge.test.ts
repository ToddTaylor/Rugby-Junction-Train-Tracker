import { describe, expect, it } from 'vitest';
import type { Address } from '../types/Address';
import { usesHalfLife } from './pinAge';

const address = (source: string, isActive: boolean) => ({ addressID: 1, source, isActive }) as unknown as Address;

describe('usesHalfLife', () => {
  it.each([
    ['EOT heard last', ['HOT', 'EOT'], 'EOT', true],
    ['HOT heard last', ['HOT', 'EOT'], 'HOT', false],
    ['DPUs only', ['DPU'], 'DPU', true],
    ['DPU heard last, with a HOT', ['HOT', 'DPU'], 'DPU', false],
  ])('%s: the same for support users and Viewers', (_, sources, active, expected) => {
    expect(usesHalfLife({ addresses: sources.map(source => address(source, source === active)) })).toBe(expected);
    expect(usesHalfLife({ addresses: undefined, addressSourceTypes: sources, activeSourceType: active })).toBe(expected);
  });

  it('is false when nothing is known about the devices', () => {
    expect(usesHalfLife({})).toBe(false);
  });
});
