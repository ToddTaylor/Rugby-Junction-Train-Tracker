import { describe, expect, it } from 'vitest';
import { ADMIN_PAGES, APP_TITLE, getAdminPageTitle } from './adminPages';

describe('getAdminPageTitle', () => {
  it('names every admin page after its sidebar label', () => {
    expect(ADMIN_PAGES.map((p) => getAdminPageTitle(p.path))).toEqual([
      'Amtrak - Train Tracker',
      'Beacons - Train Tracker',
      'Beacon Railroads - Train Tracker',
      'Contributions - Train Tracker',
      'Map Pin Merges - Train Tracker',
      'Railroads - Train Tracker',
      'Server Health - Train Tracker',
      'Users - Train Tracker',
      'Subdivisions - Train Tracker',
      'Telemetry Log - Train Tracker',
    ]);
  });

  it('ignores a trailing slash and letter case', () => {
    expect(getAdminPageTitle('/admin/servers/')).toBe('Server Health - Train Tracker');
    expect(getAdminPageTitle('/Admin/Beacon-Railroads')).toBe('Beacon Railroads - Train Tracker');
  });

  it('uses the app name for an unknown path', () => {
    expect(getAdminPageTitle('/admin')).toBe(APP_TITLE);
    expect(getAdminPageTitle('/admin/nothing-here')).toBe(APP_TITLE);
  });
});
