import { openDB, IDBPDatabase } from 'idb';

const DB_NAME = 'railways-db';
const DB_VERSION = 2;

// Stores used across domain APIs
const STORES = ['geojson', 'beacons'];

/** How long to wait for the browser to open the database before going on without it. */
export const OPEN_TIMEOUT_MS = 3000;

/**
 * Opens the cache database. Rejects when the browser refuses it, when another tab holds an older version open, or
 * when there is no answer within OPEN_TIMEOUT_MS, so callers can go on without the cache instead of waiting forever.
 */
export function openRailwaysDB(): Promise<IDBPDatabase<any>> {
  return new Promise((resolve, reject) => {
    let gaveUp = false;
    const giveUp = (reason: unknown) => {
      gaveUp = true;
      clearTimeout(timer);
      reject(reason);
    };
    const timer = setTimeout(() => giveUp(new Error('IndexedDB did not open in time.')), OPEN_TIMEOUT_MS);

    openDB(DB_NAME, DB_VERSION, {
      upgrade(db) {
        STORES.forEach(store => {
          if (!db.objectStoreNames.contains(store)) {
            db.createObjectStore(store);
          }
        });
      },
      blocked() {
        giveUp(new Error('Another tab is blocking IndexedDB.'));
      }
    }).then(db => {
      if (gaveUp) {
        db.close();
        return;
      }
      clearTimeout(timer);
      resolve(db);
    }, giveUp);
  });
}
