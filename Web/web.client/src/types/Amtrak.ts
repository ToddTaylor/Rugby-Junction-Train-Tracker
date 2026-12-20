export type AmtrakTrackedTrain = {
  id: number;
  trainNumber: string;
  isActive: boolean;
  createdAt: string;
  lastUpdate: string;
};

export type AmtrakPollingConfiguration = {
  id: number;
  pollIntervalSeconds: number;
  createdAt: string;
  lastUpdate: string;
};

export type CreateAmtrakTrackedTrain = {
  trainNumber: string;
};

export type UpdateAmtrakPollingConfiguration = {
  pollIntervalSeconds: number;
};
/** Must match AmtrakPollingLimits on the server. */
export const AMTRAK_POLL_INTERVAL_LIMITS = {
  minSeconds: 15,
  maxSeconds: 1800,
  defaultSeconds: 30,
} as const;
