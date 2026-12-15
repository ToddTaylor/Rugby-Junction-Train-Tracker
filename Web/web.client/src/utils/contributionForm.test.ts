import { describe, expect, it } from 'vitest';
import {
  changeKind,
  grantChoicesFor,
  newContributionForm,
  toSaveContribution,
  validateContributionForm,
} from './contributionForm';

const TODAY = '2026-12-15';

describe('newContributionForm', () => {
  it('gives money and hardware a year of access from the date received', () => {
    expect(newContributionForm(TODAY, 'Money')).toMatchObject({ accessGrant: 'UntilDate', accessUntil: '2027-12-15', paymentMethod: 'PayPal' });
    expect(newContributionForm(TODAY, 'Hardware')).toMatchObject({ accessGrant: 'UntilDate', accessUntil: '2027-12-15' });
  });

  it('gives a host finder lifetime access and a beacon host access while hosting', () => {
    expect(newContributionForm(TODAY, 'HostFinder')).toMatchObject({ accessGrant: 'NoExpiration', accessUntil: '' });
    expect(newContributionForm(TODAY, 'BeaconHost')).toMatchObject({ accessGrant: 'WhileHosting', accessUntil: '' });
  });
});

describe('changeKind', () => {
  it('takes the new kind\'s default access on a new contribution', () => {
    const form = changeKind(newContributionForm(TODAY, 'Money'), 'BeaconHost', true);
    expect(form.accessGrant).toBe('WhileHosting');
  });

  it('keeps the access of an existing contribution unless the kind cannot have it', () => {
    const existing = { ...newContributionForm(TODAY, 'Money'), accessGrant: 'NoExpiration' as const };
    expect(changeKind(existing, 'Hardware', false).accessGrant).toBe('NoExpiration');

    const host = newContributionForm(TODAY, 'BeaconHost');
    expect(changeKind(host, 'Money', false).accessGrant).toBe('UntilDate');
  });

  it('offers while hosting only to beacon hosts', () => {
    expect(grantChoicesFor('BeaconHost')).toContain('WhileHosting');
    expect(grantChoicesFor('Money')).not.toContain('WhileHosting');
  });
});

describe('validateContributionForm', () => {
  it('asks for what each kind needs', () => {
    expect(validateContributionForm(newContributionForm(TODAY, 'Money'))).toContain('Enter an amount greater than zero.');
    expect(validateContributionForm(newContributionForm(TODAY, 'Hardware'))).toContain('Describe the hardware donated.');
    expect(validateContributionForm(newContributionForm(TODAY, 'HostFinder'))).toContain('Enter the host that was found.');
    expect(validateContributionForm(newContributionForm(TODAY, 'BeaconHost'))).toContain('Choose the beacon they host.');
  });

  it('accepts a complete money contribution', () => {
    expect(validateContributionForm({ ...newContributionForm(TODAY, 'Money'), amount: '25' })).toEqual([]);
  });

  it('refuses access that ends before the date received, and hosting that stops before it started', () => {
    expect(validateContributionForm({ ...newContributionForm(TODAY, 'Money'), amount: '25', accessUntil: '2026-01-01' }))
      .toContain('Access cannot end before the contribution was received.');
    expect(validateContributionForm({ ...newContributionForm(TODAY, 'BeaconHost'), beaconID: '3', endedOn: '2026-01-01' }))
      .toContain('Hosting cannot stop before it started.');
  });
});

describe('toSaveContribution', () => {
  it('sends only the fields that apply to the kind', () => {
    const form = {
      ...newContributionForm(TODAY, 'HostFinder'),
      amount: '99',
      paymentMethod: 'PayPal',
      endedOn: '2027-01-01',
      accessUntil: '2027-12-15',
      description: ' Hartford feed mill ',
      beaconID: '4',
    };

    expect(toSaveContribution(form, 7)).toEqual({
      userID: 7,
      kind: 'HostFinder',
      receivedOn: TODAY,
      endedOn: null,
      amount: null,
      paymentMethod: null,
      description: 'Hartford feed mill',
      beaconID: 4,
      accessGrant: 'NoExpiration',
      accessUntil: null,
      notes: null,
    });
  });

  it('sends no beacon for hardware', () => {
    const body = toSaveContribution({ ...newContributionForm(TODAY, 'Hardware'), description: 'PC', beaconID: '4' }, 7);
    expect(body.beaconID).toBeNull();
  });

  it('sends a money amount as a number', () => {
    const body = toSaveContribution({ ...newContributionForm(TODAY, 'Money'), amount: '25.50' }, 7);
    expect(body).toMatchObject({ amount: 25.5, paymentMethod: 'PayPal', accessGrant: 'UntilDate', accessUntil: '2027-12-15' });
  });
});
