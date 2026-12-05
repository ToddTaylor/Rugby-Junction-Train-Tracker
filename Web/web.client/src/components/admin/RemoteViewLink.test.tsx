import { describe, expect, it } from 'vitest';
import { renderToStaticMarkup } from 'react-dom/server';
import RemoteViewLink from './RemoteViewLink';

describe('RemoteViewLink', () => {
  it('draws nothing when the beacon has no remote view URL', () => {
    expect(renderToStaticMarkup(<RemoteViewLink url={null} beaconName="Oshkosh" />)).toBe('');
    expect(renderToStaticMarkup(<RemoteViewLink url="" beaconName="Oshkosh" />)).toBe('');
  });

  it('opens the URL in a new tab without giving the page access to this one', () => {
    const html = renderToStaticMarkup(<RemoteViewLink url="https://vdo.ninja/?view=WIOSHKOSH" beaconName="Oshkosh" />);

    expect(html).toContain('href="https://vdo.ninja/?view=WIOSHKOSH"');
    expect(html).toContain('target="_blank"');
    expect(html).toContain('rel="noopener noreferrer"');
    expect(html).toContain('aria-label="View Oshkosh desktop (opens in a new tab)"');
  });
});
