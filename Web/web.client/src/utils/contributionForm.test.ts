import { describe, expect, it } from 'vitest';
import {
  changeExemptionReason,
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
    expect(validateContributionForm(newContributionForm(TODAY, 'HostFinder'))).toContain('Choose the beacon at the host they found.');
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
      description: null,
      beaconID: 4,
      exemptionReason: null,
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

describe('exemptions', () => {
  const exemption = (reason: 'Minor' | 'UnableToContribute' | 'Discretionary') =>
    changeExemptionReason(changeKind(newContributionForm(TODAY), 'Exemption', true), reason, true);

  it('gives a minor a year until review and other reasons no end date', () => {
    expect(exemption('Minor')).toMatchObject({ accessGrant: 'UntilDate', accessUntil: '2027-12-15' });
    expect(exemption('UnableToContribute').accessGrant).toBe('NoExpiration');
    expect(exemption('Discretionary').accessGrant).toBe('NoExpiration');
  });

  it('never offers record only, and offers a minor only an end date', () => {
    expect(grantChoicesFor('Exemption', 'Discretionary')).toEqual(['UntilDate', 'NoExpiration']);
    expect(grantChoicesFor('Exemption', 'Minor')).toEqual(['UntilDate']);
  });

  it('pulls an existing exemption back to the review limit when it becomes a minor\'s', () => {
    const existing = { ...exemption('Discretionary'), accessGrant: 'UntilDate' as const, accessUntil: '2029-01-01' };
    expect(changeExemptionReason(existing, 'Minor', false)).toMatchObject({ accessGrant: 'UntilDate', accessUntil: '2027-12-15' });
  });

  it('asks for a reason and refuses a minor\'s exemption longer than a year', () => {
    expect(validateContributionForm(changeKind(newContributionForm(TODAY), 'Exemption', true))).toContain('Choose why the user is exempt.');
    expect(validateContributionForm({ ...exemption('Minor'), accessUntil: '2027-12-16' }))
      .toContain('An under-18 exemption must be reviewed within a year of the date granted.');
    expect(validateContributionForm(exemption('Minor'))).toEqual([]);
  });

  it('sends the reason but no amount, description or beacon', () => {
    const body = toSaveContribution({ ...exemption('Minor'), amount: '5', description: 'born 2011', beaconID: '3' }, 7);
    expect(body).toMatchObject({ kind: 'Exemption', exemptionReason: 'Minor', amount: null, description: null, beaconID: null });
    expect(toSaveContribution({ ...newContributionForm(TODAY, 'Money'), amount: '5', exemptionReason: 'Minor' }, 7).exemptionReason).toBeNull();
  });
});
