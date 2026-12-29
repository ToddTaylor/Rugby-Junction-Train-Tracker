import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { openDB } from 'idb';
import { OPEN_TIMEOUT_MS, openRailwaysDB } from './db';

vi.mock('idb', () => ({ openDB: vi.fn() }));

describe('openRailwaysDB', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('gives up when the browser never answers, and closes a database that opens later', async () => {
    let open: (db: unknown) => void = () => {};
    vi.mocked(openDB).mockReturnValue(new Promise(resolve => { open = resolve; }) as never);
    const result = expect(openRailwaysDB()).rejects.toThrow('in time');
    await vi.advanceTimersByTimeAsync(OPEN_TIMEOUT_MS);
    await result;

    const close = vi.fn();
    open({ close });
    await vi.advanceTimersByTimeAsync(0);
    expect(close).toHaveBeenCalled();
  });

  it('gives up at once when another tab blocks the database', async () => {
    vi.mocked(openDB).mockImplementation(((_name: string, _version: number, options: { blocked: () => void }) => {
      options.blocked();
      return new Promise(() => {});
    }) as never);
    await expect(openRailwaysDB()).rejects.toThrow('Another tab');
  });

  it('passes on the browser refusing the database', async () => {
    vi.mocked(openDB).mockRejectedValue(new Error('denied'));
    await expect(openRailwaysDB()).rejects.toThrow('denied');
  });

  it('returns the opened database', async () => {
    const db = { close: vi.fn() };
    vi.mocked(openDB).mockResolvedValue(db as never);
    expect(await openRailwaysDB()).toBe(db);
    await vi.advanceTimersByTimeAsync(OPEN_TIMEOUT_MS);
    expect(db.close).not.toHaveBeenCalled();
  });
});
