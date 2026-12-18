import { act } from 'react';
import { createRoot, Root } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import AccessEndingBanner from './AccessEndingBanner';
import { AccessEnding } from '../utils/accessEnding';

describe('AccessEndingBanner', () => {
  let container: HTMLDivElement;
  let root: Root;
  const ending: AccessEnding = { endsOn: '2099-01-10T00:00:00Z', reason: 'DonationExpired' };

  function show(value: AccessEnding | null) {
    act(() => root.render(<AccessEndingBanner ending={value} />));
  }

  beforeEach(() => {
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
    localStorage.clear();
    container = document.createElement('div');
    document.body.appendChild(container);
    root = createRoot(container);
  });

  afterEach(() => {
    act(() => root.unmount());
    container.remove();
  });

  it('shows nothing when access is not ending', () => {
    show(null);
    expect(container.textContent).toBe('');
  });

  it('warns, and stays hidden for the day once closed', () => {
    show(ending);
    expect(container.textContent).toContain('01/10/2099');

    act(() => container.querySelector('button')!.click());
    expect(container.textContent).toBe('');

    act(() => root.unmount());
    root = createRoot(container);
    show(ending);
    expect(container.textContent).toBe('');
  });

  it('shows again when the end date changes', () => {
    show(ending);
    act(() => container.querySelector('button')!.click());

    show({ ...ending, endsOn: '2099-02-10T00:00:00Z' });
    expect(container.textContent).toContain('02/10/2099');
  });
});
