// Authentication API calls using real backend endpoints.

import { getAuthToken } from './client';
import { fetchWithAuth } from '../utils/fetchWithAuth';
import { AccessLapseReason, lapseReasonOf } from '../utils/accessLapsed';
import { AccessEnding, accessEndingOf } from '../utils/accessEnding';

const API_BASE = import.meta.env.VITE_API_URL;
const API_KEY = import.meta.env.VITE_API_KEY;

export interface SendCodeRequest { email: string; }
/** accessLapsed: the address belongs to a user whose access has lapsed, for accessLapseReason; no code was sent. */
export interface SendCodeResponse { success: boolean; errors?: string[]; accessLapsed?: boolean; accessLapseReason?: AccessLapseReason; }

export async function sendLoginCode(req: SendCodeRequest): Promise<SendCodeResponse> {
  try {
    if (!API_KEY) {
      return { success: false, errors: ['Client API key is not configured (VITE_API_KEY).'] };
    }

    const response = await fetch(`${API_BASE}/api/v1/auth/send-code`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Api-Key': String(API_KEY) },
      body: JSON.stringify(req)
    });
    const data = await response.json().catch(() => null);
    if (!response.ok) {
      const errors = data?.errors || ['Failed to send code'];
      return { success: false, errors };
    }
    const accessLapsed = data?.accessLapsed === true;
    return { success: !!data?.success, accessLapsed, accessLapseReason: accessLapsed ? lapseReasonOf(data) : undefined };
  } catch (e: any) {
    return { success: false, errors: [e.message || 'Unknown error'] };
  }
}

export interface VerifyCodeRequest { email: string; code: string; remember: boolean; }
export interface VerifyCodeResponse { 
  success: boolean; 
  token?: string; 
  expiresUtc?: string; 
  roles?: string[]; 
  userId?: number; 
  errors?: string[]; 
  /** The user's access lapsed after the code was sent, for accessLapseReason. */
  accessLapsed?: boolean;
  accessLapseReason?: AccessLapseReason;
}

export async function verifyLoginCode(req: VerifyCodeRequest): Promise<VerifyCodeResponse> {
  try {
    if (!API_KEY) {
      return { success: false, errors: ['Client API key is not configured (VITE_API_KEY).'] };
    }

    const response = await fetch(`${API_BASE}/api/v1/auth/verify-code`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Api-Key': String(API_KEY) },
      body: JSON.stringify(req)
    });
    const data = await response.json().catch(() => null);
    if (!response.ok) {
      const errors = data?.errors || ['Failed to verify code'];
      const accessLapsed = data?.accessLapsed === true;
      return { success: false, errors, accessLapsed, accessLapseReason: accessLapsed ? lapseReasonOf(data) : undefined };
    }
    return {
      success: !!data?.success,
      token: data?.token,
      expiresUtc: data?.expiresUtc,
      roles: data?.roles,
      userId: data?.userId,
      errors: data?.errors
    };
  } catch (e: any) {
    return { success: false, errors: [e.message || 'Unknown error'] };
  }
}

/**
 * Asks the server whether the stored sign-in token is still good. A token that is invalid, expired or
 * belongs to a deactivated user gets a 401, which fetchWithAuth turns into a sign-out. Returns when and why the
 * user's access ends, if that is within a month, so the map can warn them; otherwise null.
 */
export async function checkSession(): Promise<AccessEnding | null> {
  const token = getAuthToken();
  if (!token || !API_KEY) {
    return null;
  }

  try {
    const response = await fetchWithAuth(`${API_BASE}/api/v1/auth/session`, {
      headers: { 'X-Api-Key': String(API_KEY), 'X-Auth-Token': token },
    });
    if (!response.ok) {
      return null;
    }
    return accessEndingOf(await response.json().catch(() => null));
  } catch {
    // Offline or server unreachable: keep the session and let the next call decide.
    return null;
  }
}
