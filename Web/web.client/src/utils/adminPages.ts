export const APP_TITLE = 'Train Tracker';

export interface AdminPage {
  path: string;
  label: string;
  icon: string;
  adminOnly: boolean;
}

/**
 * Every admin page, in sidebar order. The label is the sidebar text, the page heading and the browser tab title.
 */
export const ADMIN_PAGES: readonly AdminPage[] = [
  { path: '/admin/amtrak', label: 'Amtrak', icon: '🚄', adminOnly: true },
  { path: '/admin/beacons', label: 'Beacons', icon: '📡', adminOnly: true },
  { path: '/admin/beacon-railroads', label: 'Beacon Railroads', icon: '🗺️', adminOnly: true },
  { path: '/admin/contributions', label: 'Contributions', icon: '💝', adminOnly: false },
  { path: '/admin/map-pin-merges', label: 'Map Pin Merges', icon: '🔗', adminOnly: false },
  { path: '/admin/railroads', label: 'Railroads', icon: '🚂', adminOnly: true },
  { path: '/admin/servers', label: 'Server Health', icon: '🩺', adminOnly: false },
  { path: '/admin/users', label: 'Users', icon: '👥', adminOnly: false },
  { path: '/admin/subdivisions', label: 'Subdivisions', icon: '🛤️', adminOnly: false },
  { path: '/admin/telemetry', label: 'Telemetry Log', icon: '📋', adminOnly: false },
];

/**
 * The browser tab title for an admin path, such as "Server Health - Train Tracker". The title does not depend on
 * the user's role, and an unknown path gets the app name alone.
 */
export function getAdminPageTitle(pathname: string): string {
  const normalized = pathname.length > 1 ? pathname.replace(/\/+$/, '').toLowerCase() : pathname;
  const page = ADMIN_PAGES.find((p) => p.path === normalized);
  return page ? `${page.label} - ${APP_TITLE}` : APP_TITLE;
}
