import { ApiResponse, fetchApi } from './client';
import { MapPinMergePage, MapPinMergeSettings } from '../types/MapPinMerge';

export async function getMapPinMerges(page: number, pageSize: number): Promise<ApiResponse<MapPinMergePage>> {
  return fetchApi<MapPinMergePage>(`/api/v1/MapPinMerges?page=${page}&pageSize=${pageSize}`);
}

export async function getMapPinMergeSettings(): Promise<ApiResponse<MapPinMergeSettings>> {
  return fetchApi<MapPinMergeSettings>('/api/v1/MapPinMerges/settings');
}

export async function updateMapPinMergeSettings(settings: MapPinMergeSettings): Promise<ApiResponse<MapPinMergeSettings>> {
  return fetchApi<MapPinMergeSettings>('/api/v1/MapPinMerges/settings', {
    method: 'PUT',
    body: JSON.stringify(settings),
  });
}
