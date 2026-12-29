import type { MapPin } from '../types/MapPin';

/**
 * Whether a pin leaves the map after half the usual time: its latest signal came from an EOT, or from a DPU when
 * DPUs are its only devices. Viewers get no addresses, so for them the server's source types are used.
 */
export function usesHalfLife(pin: Pick<MapPin, 'addresses' | 'addressSourceTypes' | 'activeSourceType'>): boolean {
  const addresses = Array.isArray(pin.addresses) ? pin.addresses : [];
  const hasAddresses = addresses.length > 0;
  const activeSource = hasAddresses
    ? (addresses.find(address => address.isActive) ?? addresses[0]).source
    : pin.activeSourceType;
  const sources = hasAddresses ? addresses.map(address => address.source) : pin.addressSourceTypes ?? [];

  const active = activeSource?.toUpperCase();
  return active === 'EOT'
    || (active === 'DPU' && sources.length > 0 && sources.every(source => source?.toUpperCase() === 'DPU'));
}
