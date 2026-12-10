import { AdminBeaconRailroad, CreateBeaconRailroad, UpdateBeaconRailroad } from '../types/AdminBeaconRailroad';
import { getCookie } from '../utils/cookies';
import { AuthSession } from '../types/Auth';

const API_URL = import.meta.env.VITE_API_URL;
const API_KEY = import.meta.env.VITE_API_KEY;
const SESSION_KEY = 'rjtt_auth_session';
const COOKIE_NAME = 'rjtt_auth';

function getAuthToken(): string | null {
  const localData = localStorage.getItem(SESSION_KEY);
  if (localData) {
    try {
      const session = JSON.parse(localData) as AuthSession;
      return session.token;
    } catch { }
  }

  const cookieData = getCookie(COOKIE_NAME);
  if (cookieData) {
    try {
      const session = JSON.parse(cookieData) as AuthSession;
      return session.token;
    } catch { }
  }

  const sessionData = sessionStorage.getItem(SESSION_KEY);
  if (sessionData) {
    try {
      const session = JSON.parse(sessionData) as AuthSession;
      return session.token;
    } catch { }
  }

  return null;
}

interface ApiResponse<T> {
  data: T | null;
  errors: string[];
}

async function fetchApi<T>(endpoint: string, options?: RequestInit): Promise<ApiResponse<T>> {
  try {
    const token = getAuthToken();
    const headers: Record<string, string> = {
      'X-Api-Key': API_KEY,
      'Content-Type': 'application/json',
      ...options?.headers as Record<string, string>,
    };
    
    if (token) {
      headers['X-Auth-Token'] = token;
    }
    
    const response = await fetch(`${API_URL}${endpoint}`, {
      ...options,
      headers,
    });

    // Handle 204 No Content responses
    if (response.status === 204) {
      return { data: null as T, errors: [] };
    }

    const json = await response.json();

    if (!response.ok) {
      return { data: null, errors: json.errors || ['Request failed'] };
    }

    return { data: json.data, errors: [] };
  } catch (error) {
    return { data: null, errors: [error instanceof Error ? error.message : 'Unknown error'] };
  }
}

/** Every beacon railroad, disabled ones included. The map's own request leaves disabled ones out. */
export async function getBeaconRailroads(): Promise<ApiResponse<AdminBeaconRailroad[]>> {
  return fetchApi<AdminBeaconRailroad[]>('/api/v1/BeaconRailroads?includeDisabled=true');
}

export async function getBeaconRailroadById(beaconId: number, subdivisionId: number): Promise<ApiResponse<AdminBeaconRailroad>> {
  return fetchApi<AdminBeaconRailroad>(`/api/v1/BeaconRailroads/${beaconId}/${subdivisionId}`);
}

export async function createBeaconRailroad(beaconRailroad: CreateBeaconRailroad): Promise<ApiResponse<AdminBeaconRailroad>> {
  return fetchApi<AdminBeaconRailroad>('/api/v1/BeaconRailroads', {
    method: 'POST',
    body: JSON.stringify(beaconRailroad),
  });
}

export async function updateBeaconRailroad(beaconId: number, subdivisionId: number, beaconRailroad: UpdateBeaconRailroad): Promise<ApiResponse<null>> {
  return fetchApi<null>(`/api/v1/BeaconRailroads/${beaconId}/${subdivisionId}`, {
    method: 'PUT',
    body: JSON.stringify(beaconRailroad),
  });
}

/** Enables or disables a beacon railroad. Its settings are kept either way. */
export async function setBeaconRailroadEnabled(beaconId: number, subdivisionId: number, enabled: boolean): Promise<ApiResponse<AdminBeaconRailroad>> {
  return fetchApi<AdminBeaconRailroad>(`/api/v1/BeaconRailroads/${beaconId}/${subdivisionId}/enabled`, {
    method: 'PUT',
    body: JSON.stringify({ enabled }),
  });
}

export async function deleteBeaconRailroad(beaconId: number, subdivisionId: number): Promise<ApiResponse<null>> {
  return fetchApi<null>(`/api/v1/BeaconRailroads/${beaconId}/${subdivisionId}`, {
    method: 'DELETE',
  });
}
