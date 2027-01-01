import { useCallback, useEffect, useRef, useState } from 'react';
import { fetchTrainsBetweenBeacons } from '../api/mapPinsApi';
import type { BeaconSegment, TrainBetweenBeacons, TrainsBetweenBeaconsUpdate } from '../types/TrainsBetweenBeacons';

/**
 * The trains that have gone quiet between two beacons, and the track between each pair of neighboring beacons.
 * Live updates carry the trains only; the track is fetched again when an update names another version of it.
 */
export function useTrainsBetweenBeacons() {
  const [trains, setTrains] = useState<TrainBetweenBeacons[]>([]);
  const [segments, setSegments] = useState<BeaconSegment[]>([]);
  const segmentsVersion = useRef<string | null>(null);
  const updatesReceived = useRef(0);
  const fetchesStarted = useRef(0);

  /** Fetches the trains and the track. Rejects when the server cannot be reached, leaving both as they were. */
  const refreshTrainsBetweenBeacons = useCallback(async () => {
    const fetchNumber = ++fetchesStarted.current;
    const updatesBefore = updatesReceived.current;
    const snapshot = await fetchTrainsBetweenBeacons();
    if (fetchNumber !== fetchesStarted.current) return; // a later fetch has newer data

    segmentsVersion.current = snapshot.segmentsVersion;
    setSegments(snapshot.segments);
    // An update that arrived meanwhile may be newer than this answer.
    if (updatesReceived.current === updatesBefore) setTrains(snapshot.trains);
  }, []);

  const applyTrainsBetweenBeaconsUpdate = useCallback((update: TrainsBetweenBeaconsUpdate) => {
    updatesReceived.current++;
    setTrains(update.trains);
    if (update.segmentsVersion !== segmentsVersion.current) {
      refreshTrainsBetweenBeacons().catch(error => console.error('Error fetching the track between beacons:', error));
    }
  }, [refreshTrainsBetweenBeacons]);

  /** Takes a train off at once when its map pin is removed; the server's next list leaves it out too. */
  const removeTrainBetweenBeacons = useCallback((mapPinID: number) => {
    setTrains(previous => previous.some(train => train.mapPinID === mapPinID)
      ? previous.filter(train => train.mapPinID !== mapPinID)
      : previous);
  }, []);

  useEffect(() => {
    refreshTrainsBetweenBeacons().catch(error => console.error('Error fetching trains between beacons:', error));
  }, [refreshTrainsBetweenBeacons]);

  return {
    trainsBetweenBeacons: trains,
    beaconSegments: segments,
    refreshTrainsBetweenBeacons,
    applyTrainsBetweenBeaconsUpdate,
    removeTrainBetweenBeacons,
  };
}
