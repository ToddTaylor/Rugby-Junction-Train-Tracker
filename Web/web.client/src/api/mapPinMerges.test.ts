import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fetchApi } from './client';
import { getMapPinMerges, updateMapPinMergeSettings } from './mapPinMerges';

vi.mock('./client', () => ({ fetchApi: vi.fn() }));

describe('map pin merges API', () => {
  beforeEach(() => vi.mocked(fetchApi).mockReset());

  it('asks for one page', async () => {
    await getMapPinMerges(2, 25);
    expect(fetchApi).toHaveBeenCalledWith('/api/v1/MapPinMerges?page=2&pageSize=25');
  });

  it('sends the switch', async () => {
    await updateMapPinMergeSettings({ movementMergeEnabled: false });
    expect(fetchApi).toHaveBeenCalledWith('/api/v1/MapPinMerges/settings', { method: 'PUT', body: '{"movementMergeEnabled":false}' });
  });
});
