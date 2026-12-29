import { useState, useEffect } from 'react';
import { openRailwaysDB } from '../api/db';

interface CachedRailways {
  version: string;
  data: GeoJSON.GeoJsonObject;
  timestamp: number;
}

const STORE_NAME = 'geojson';
const RAILWAYS_KEY = 'railways';
const RAILWAYS_VERSION = '2026-10-15-ntad-wi';

/** The cached tracks, or null when there are none for this version or the browser's storage cannot be used. */
async function readCachedRailways(): Promise<GeoJSON.GeoJsonObject | null> {
  try {
    const db = await openRailwaysDB();
    try {
      const cached = (await db.get(STORE_NAME, RAILWAYS_KEY)) as CachedRailways | undefined;
      return cached?.version === RAILWAYS_VERSION && cached.data ? cached.data : null;
    } finally {
      db.close();
    }
  } catch (error) {
    console.warn('Could not read cached railways data:', error);
    return null;
  }
}

async function cacheRailways(data: GeoJSON.GeoJsonObject): Promise<void> {
  try {
    const db = await openRailwaysDB();
    try {
      const payload: CachedRailways = { version: RAILWAYS_VERSION, data, timestamp: Date.now() };
      await db.put(STORE_NAME, payload, RAILWAYS_KEY);
    } finally {
      db.close();
    }
  } catch (error) {
    console.warn('Failed to cache railways data in IndexedDB:', error);
  }
}

/**
 * Loads the railroad tracks: from the browser's cache, otherwise from the server. The cache only speeds up the next
 * page load, so the tracks still load when the browser blocks it.
 */
export function useRailways() {
  const [trackData, setTracksData] = useState<GeoJSON.GeoJsonObject | null>(null);
  const [trackDataLoaded, setTrackDataLoaded] = useState(false);
  const [trackDataLoading, setTrackDataLoading] = useState(true);

  useEffect(() => {
    let aborted = false;
    let worker: Worker | null = null;

    const finish = (data: GeoJSON.GeoJsonObject | null) => {
      if (data) {
        setTracksData(data);
      }
      setTrackDataLoaded(data !== null);
      setTrackDataLoading(false);
      worker?.terminate();
    };

    const fetchRailways = async () => {
      setTrackDataLoading(true);
      const cached = await readCachedRailways();
      if (aborted) return;
      if (cached) {
        finish(cached);
        return;
      }

      worker = new Worker(new URL('../workers/railwaysWorker.ts', import.meta.url), { type: 'module' });
      worker.onmessage = (e: MessageEvent<any>) => {
        if (aborted) return;
        const { success, data, error } = e.data || {};
        if (!success || !data) {
          console.error('Railways worker failed:', error);
          finish(null);
          return;
        }
        finish(data as GeoJSON.GeoJsonObject);
        void cacheRailways(data as GeoJSON.GeoJsonObject);
      };
      worker.onerror = event => {
        if (aborted) return;
        console.error('Railways worker failed:', event.message);
        finish(null);
      };
      worker.postMessage({});
    };

    fetchRailways().catch(error => {
      console.error('Could not load railways data:', error);
      if (!aborted) finish(null);
    });

    return () => {
      aborted = true;
      worker?.terminate();
    };
  }, []);

  return { trackData, trackDataLoaded, trackDataLoading };
}
