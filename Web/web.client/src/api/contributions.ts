import { Contribution, SaveContribution } from '../types/Contribution';
import { ApiResponse, fetchApi } from './client';

/** Every contribution, newest first, or one user's when userId is given. */
export async function getContributions(userId?: number): Promise<ApiResponse<Contribution[]>> {
  const query = userId === undefined ? '' : `?userId=${encodeURIComponent(userId)}`;
  return fetchApi<Contribution[]>(`/api/v1/Contributions${query}`);
}

export async function createContribution(contribution: SaveContribution): Promise<ApiResponse<Contribution>> {
  return fetchApi<Contribution>('/api/v1/Contributions', {
    method: 'POST',
    body: JSON.stringify(contribution),
  });
}

export async function updateContribution(id: number, contribution: SaveContribution): Promise<ApiResponse<Contribution>> {
  return fetchApi<Contribution>(`/api/v1/Contributions/${id}`, {
    method: 'PUT',
    body: JSON.stringify(contribution),
  });
}

export async function deleteContribution(id: number): Promise<ApiResponse<null>> {
  return fetchApi<null>(`/api/v1/Contributions/${id}`, { method: 'DELETE' });
}
