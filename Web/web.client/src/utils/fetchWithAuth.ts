// Centralized fetch utility for API calls with automatic 401 logout handling

import { isAccessLapsedBody, rememberAccessLapsed } from './accessLapsed';

const STORAGE_KEY = 'rjtt_auth_session';

export async function fetchWithAuth(input: RequestInfo, init?: RequestInit): Promise<Response> {
  const response = await fetch(input, init);
  if (response.status === 401) {
    // A user whose access lapsed is told why on the sign-in page.
    const body = await response.clone().json().catch(() => null);
    if (isAccessLapsedBody(body)) {
      rememberAccessLapsed();
    }
    localStorage.removeItem(STORAGE_KEY);
    window.location.href = '/login?blocked=1';
  }
  return response;
}
