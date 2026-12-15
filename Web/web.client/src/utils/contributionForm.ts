import { Contribution, ContributionAccessGrant, ContributionKind, SaveContribution } from '../types/Contribution';
import { oneYearAfter, toDateInput } from './contributionStatus';

/** The Add/Edit Contribution form. Dates are "yyyy-mm-dd" and numbers are text, as the inputs hold them. */
export interface ContributionForm {
  kind: ContributionKind;
  receivedOn: string;
  endedOn: string;
  amount: string;
  paymentMethod: string;
  description: string;
  beaconID: string;
  accessGrant: ContributionAccessGrant;
  accessUntil: string;
  notes: string;
}

/** The access a new contribution of each kind starts with. Money and hardware buy a year; finding or hosting a beacon earns more. */
export function defaultGrantFor(kind: ContributionKind): ContributionAccessGrant {
  switch (kind) {
    case 'Money':
    case 'Hardware':
      return 'UntilDate';
    case 'HostFinder':
      return 'NoExpiration';
    case 'BeaconHost':
      return 'WhileHosting';
    default:
      return 'None';
  }
}

/** The access choices offered for a kind. "While hosting" is for beacon hosts only. */
export function grantChoicesFor(kind: ContributionKind): ContributionAccessGrant[] {
  return kind === 'BeaconHost'
    ? ['None', 'WhileHosting', 'UntilDate', 'NoExpiration']
    : ['None', 'UntilDate', 'NoExpiration'];
}

export const GRANT_LABELS: Record<ContributionAccessGrant, string> = {
  None: 'Record Only - Does Not Affect Access',
  UntilDate: 'Until',
  NoExpiration: 'Lifetime',
  WhileHosting: 'While Hosting',
};

export function newContributionForm(today: string, kind: ContributionKind = 'Money'): ContributionForm {
  const grant = defaultGrantFor(kind);
  return {
    kind,
    receivedOn: today,
    endedOn: '',
    amount: '',
    paymentMethod: kind === 'Money' ? 'PayPal' : '',
    description: '',
    beaconID: '',
    accessGrant: grant,
    accessUntil: grant === 'UntilDate' ? oneYearAfter(today) : '',
    notes: '',
  };
}

export function formFromContribution(contribution: Contribution): ContributionForm {
  return {
    kind: contribution.kind,
    receivedOn: toDateInput(contribution.receivedOn),
    endedOn: toDateInput(contribution.endedOn),
    amount: contribution.amount === null ? '' : String(contribution.amount),
    paymentMethod: contribution.paymentMethod ?? '',
    description: contribution.description ?? '',
    beaconID: contribution.beaconID === null ? '' : String(contribution.beaconID),
    accessGrant: contribution.accessGrant,
    accessUntil: toDateInput(contribution.accessUntil),
    notes: contribution.notes ?? '',
  };
}

/**
 * Switches the form to another kind. A new contribution also takes that kind's default access; an existing one
 * keeps its access unless the kind cannot have it ("While hosting" off a beacon host).
 */
export function changeKind(form: ContributionForm, kind: ContributionKind, isNew: boolean): ContributionForm {
  const next: ContributionForm = { ...form, kind };

  if (kind === 'Money' && !next.paymentMethod) {
    next.paymentMethod = 'PayPal';
  }

  if (isNew || !grantChoicesFor(kind).includes(form.accessGrant)) {
    next.accessGrant = defaultGrantFor(kind);
  }

  if (next.accessGrant === 'UntilDate' && !next.accessUntil) {
    next.accessUntil = oneYearAfter(next.receivedOn);
  }

  return next;
}

/** Problems the server would refuse, so the form can say so before sending. The server checks again. */
export function validateContributionForm(form: ContributionForm): string[] {
  const errors: string[] = [];
  const amount = form.amount.trim() === '' ? null : Number(form.amount);

  if (!form.receivedOn) {
    errors.push(form.kind === 'BeaconHost' ? 'Enter the date hosting started.' : 'Enter the date received.');
  }

  if (amount !== null && Number.isNaN(amount)) {
    errors.push('Enter the amount as a number.');
  } else if (form.kind === 'Money' && (amount === null || amount <= 0)) {
    errors.push('Enter an amount greater than zero.');
  } else if (amount !== null && amount < 0) {
    errors.push('The amount cannot be negative.');
  }

  const description = form.description.trim();
  if (form.kind === 'Hardware' && !description) {
    errors.push('Describe the hardware donated.');
  }
  if (form.kind === 'HostFinder' && !form.beaconID) {
    errors.push('Choose the beacon at the host they found.');
  }
  if (form.kind === 'Other' && !description) {
    errors.push('Describe the contribution.');
  }
  if (form.kind === 'BeaconHost' && !form.beaconID) {
    errors.push('Choose the beacon they host.');
  }
  if (form.kind === 'BeaconHost' && form.endedOn && form.receivedOn && form.endedOn < form.receivedOn) {
    errors.push('Hosting cannot stop before it started.');
  }

  if (form.accessGrant === 'UntilDate') {
    if (!form.accessUntil) {
      errors.push('Enter the date access lasts until.');
    } else if (form.receivedOn && form.accessUntil < form.receivedOn) {
      errors.push('Access cannot end before the contribution was received.');
    }
  }

  return errors;
}

/** The request body for the form. Fields that do not apply to the kind are sent empty. */
export function toSaveContribution(form: ContributionForm, userID: number): SaveContribution {
  const usesAmount = form.kind === 'Money' || form.kind === 'Hardware' || form.kind === 'Other';
  const amount = usesAmount && form.amount.trim() !== '' ? Number(form.amount) : null;
  const text = (value: string) => (value.trim() === '' ? null : value.trim());

  return {
    userID,
    kind: form.kind,
    receivedOn: form.receivedOn,
    endedOn: form.kind === 'BeaconHost' ? text(form.endedOn) : null,
    amount,
    paymentMethod: form.kind === 'Money' ? text(form.paymentMethod) : null,
    description: form.kind === 'HostFinder' || form.kind === 'BeaconHost' ? null : text(form.description),
    beaconID: (form.kind === 'HostFinder' || form.kind === 'BeaconHost') && form.beaconID ? Number(form.beaconID) : null,
    accessGrant: form.accessGrant,
    accessUntil: form.accessGrant === 'UntilDate' ? text(form.accessUntil) : null,
    notes: text(form.notes),
  };
}
