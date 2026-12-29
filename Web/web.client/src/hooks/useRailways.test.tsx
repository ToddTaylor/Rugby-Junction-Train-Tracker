import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { openRailwaysDB } from '../api/db';
import { useRailways } from './useRailways';

vi.mock('../api/db', () => ({ openRailwaysDB: vi.fn() }));

const TRACKS = { type: 'FeatureCollection', features: [] };

class FakeWorker {
  static last: FakeWorker | null = null;
  onmessage: ((event: { data: unknown }) => void) | null = null;
  onerror: ((event: { message: string }) => void) | null = null;
  postMessage = vi.fn();
  terminate = vi.fn();
  constructor() { FakeWorker.last = this; }
}

describe('useRailways', () => {
  let root: Root;
  let state: ReturnType<typeof useRailways>;

  function Probe() {
    state = useRailways();
    return null;
  }

  beforeEach(() => {
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
    FakeWorker.last = null;
    vi.stubGlobal('Worker', FakeWorker);
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    vi.spyOn(console, 'error').mockImplementation(() => {});
    root = createRoot(document.createElement('div'));
  });

  afterEach(() => {
    act(() => root.unmount());
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('loads the tracks from the server when the browser blocks its storage', async () => {
    vi.mocked(openRailwaysDB).mockRejectedValue(new Error('denied'));
    await act(async () => root.render(<Probe />));
    expect(state.trackDataLoading).toBe(true);

    await act(async () => FakeWorker.last!.onmessage!({ data: { success: true, data: TRACKS } }));
    expect(state).toEqual({ trackData: TRACKS, trackDataLoaded: true, trackDataLoading: false });
  });

  it('stops loading when the worker cannot run', async () => {
    vi.mocked(openRailwaysDB).mockRejectedValue(new Error('denied'));
    await act(async () => root.render(<Probe />));
    await act(async () => FakeWorker.last!.onerror!({ message: 'failed' }));
    expect(state.trackDataLoading).toBe(false);
  });

  it('uses the cached tracks without a worker', async () => {
    const cached = { version: '2026-10-15-ntad-wi', data: TRACKS, timestamp: 0 };
    vi.mocked(openRailwaysDB).mockResolvedValue({ get: async () => cached, close: vi.fn() } as never);
    await act(async () => root.render(<Probe />));
    expect(state.trackData).toEqual(TRACKS);
    expect(FakeWorker.last).toBeNull();
  });
});
