import { AccessLapseReason } from '../utils/accessLapsed';

export interface AuthSession {
  email: string;
  token: string;
  expiresUtc: string; // ISO date
  roles?: string[]; // User roles for authorization
  userId?: number; // User ID
}

export interface AuthState {
  session: AuthSession | null;
  loading: boolean;
  error?: string;
  step: 'email' | 'code' | 'ready';
  emailInput: string;
  remember: boolean;
  /** Why the user's access lapsed, or null when it has not; the sign-in page explains how to get it back. */
  accessLapsed: AccessLapseReason | null;
}
