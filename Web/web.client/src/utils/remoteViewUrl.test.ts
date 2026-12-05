import { describe, expect, it } from 'vitest';
import { REMOTE_VIEW_URL_MAX_LENGTH, validateRemoteViewUrl } from './remoteViewUrl';

describe('validateRemoteViewUrl', () => {
  it('accepts a blank value, which means none', () => {
    expect(validateRemoteViewUrl('')).toBeUndefined();
    expect(validateRemoteViewUrl('   ')).toBeUndefined();
  });

  it('accepts http and https addresses', () => {
    expect(validateRemoteViewUrl('https://vdo.ninja/?view=WIOSHKOSH')).toBeUndefined();
    expect(validateRemoteViewUrl(' http://192.168.1.20:8080/view ')).toBeUndefined();
  });

  it('refuses addresses without a web scheme', () => {
    expect(validateRemoteViewUrl('vdo.ninja/?view=WIOSHKOSH')).toMatch(/https:\/\//);
    expect(validateRemoteViewUrl('javascript:alert(1)')).toMatch(/https:\/\//);
    expect(validateRemoteViewUrl('ftp://example.com/view')).toMatch(/https:\/\//);
  });

  it('refuses an address longer than the server allows', () => {
    const url = 'https://vdo.ninja/?view=' + 'A'.repeat(REMOTE_VIEW_URL_MAX_LENGTH);
    expect(validateRemoteViewUrl(url)).toMatch(String(REMOTE_VIEW_URL_MAX_LENGTH));
  });
});
