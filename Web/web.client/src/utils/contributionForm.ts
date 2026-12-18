import {
  Contribution,
  ContributionAccessGrant,
  ContributionExemptionReason,
  ContributionKind,
  SaveContribution,
} from '../types/Contribution';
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
  /** Exemptions only; '' until a reason is chosen. */
  exemptionReason: ContributionExemptionReason | '';
  accessGrant: ContributionAccessGrant;
  accessUntil: string;
  notes: string;
}

/**
 * The access a new contribution of each kind starts with. Money and hardware buy a year; finding or hosting a beacon
 * earns more. An exemption for a minor lasts a year, until its review; other exemptions have no end date.
 */
export function defaultGrantFor(kind: ContributionKind, reason: ContributionExemptionReason | '' = ''): ContributionAccessGrant {
  switch (kind) {
    case 'Money':
    case 'Hardware':
      return 'UntilDate';
    case 'Exemption':
      return reason === '' || reason === 'Minor' ? 'UntilDate' : 'NoExpiration';
    case 'HostFinder':
      return 'NoExpiration';
    case 'BeaconHost':
      return 'WhileHosting';
    default:
      return 'None';
  }
}

/**
 * The access choices offered for a kind. "While hosting" is for beacon hosts only. An exemption must give access,
 * and one for a minor must end by its yearly review.
 */
export function grantChoicesFor(kind: ContributionKind, reason: ContributionExemptionReason | '' = ''): ContributionAccessGrant[] {
  if (kind === 'Exemption') {
    return reason === 'Minor' ? ['UntilDate'] : ['UntilDate', 'NoExpiration'];
  }

  return kind === 'BeaconHost'
    ? ['None', 'WhileHosting', 'UntilDate', 'NoExpiration']
    : ['None', 'UntilDate', 'NoExpiration'];
}

/** The last day an under-18 exemption granted on a day may last: one year later. Empty for other contributions. */
export function reviewLimitFor(form: Pick<ContributionForm, 'kind' | 'exemptionReason' | 'receivedOn'>): string {
  return form.kind === 'Exemption' && form.exemptionReason === 'Minor' ? oneYearAfter(form.receivedOn) : '';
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
    exemptionReason: '',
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
    exemptionReason: contribution.exemptionReason ?? '',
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

  if (isNew || !grantChoicesFor(kind, next.exemptionReason).includes(form.accessGrant)) {
    next.accessGrant = defaultGrantFor(kind, next.exemptionReason);
  }

  return withAccessUntil(next);
}

/**
 * Sets why the user is exempt. A new exemption takes that reason's default access; an existing one keeps its access
 * unless the reason cannot have it (Lifetime for a minor). A minor's end date is pulled back to the review limit.
 */
export function changeExemptionReason(form: ContributionForm, reason: ContributionExemptionReason, isNew: boolean): ContributionForm {
  const next: ContributionForm = { ...form, exemptionReason: reason };

  if (isNew || !grantChoicesFor(next.kind, reason).includes(form.accessGrant)) {
    next.accessGrant = defaultGrantFor(next.kind, reason);
  }

  return withAccessUntil(next);
}

/** Fills an empty Until date with one year after the date received, and keeps a minor's within the review limit. */
function withAccessUntil(form: ContributionForm): ContributionForm {
  if (form.accessGrant !== 'UntilDate') {
    return form;
  }

  const limit = reviewLimitFor(form);
  if (!form.accessUntil || (limit && form.accessUntil > limit)) {
    return { ...form, accessUntil: oneYearAfter(form.receivedOn) };
  }

  return form;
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
  if (form.kind === 'Exemption') {
    if (!form.exemptionReason) {
      errors.push('Choose why the user is exempt.');
    }
    if (form.accessGrant !== 'UntilDate' && form.accessGrant !== 'NoExpiration') {
      errors.push('An exemption must give access: choose Until or Lifetime.');
    } else if (form.exemptionReason === 'Minor' && form.accessGrant !== 'UntilDate') {
      errors.push('An under-18 exemption must be reviewed: choose an Until date.');
    }
  }

  if (form.accessGrant === 'UntilDate') {
    if (!form.accessUntil) {
      errors.push('Enter the date access lasts until.');
    } else if (form.receivedOn && form.accessUntil < form.receivedOn) {
      errors.push('Access cannot end before the contribution was received.');
    } else if (form.receivedOn && reviewLimitFor(form) && form.accessUntil > reviewLimitFor(form)) {
      errors.push('An under-18 exemption must be reviewed within a year of the date granted.');
    }
  }

  return errors;
}

/** The request body for the form. Fields that do not apply to the kind are sent empty. */
export function toSaveContribution(form: ContributionForm, userID: number): SaveContribution {
  const usesAmount = form.kind === 'Money' || form.kind === 'Hardware' || form.kind === 'Other';
  const usesDescription = form.kind === 'Money' || form.kind === 'Hardware' || form.kind === 'Other';
  const amount = usesAmount && form.amount.trim() !== '' ? Number(form.amount) : null;
  const text = (value: string) => (value.trim() === '' ? null : value.trim());

  return {
    userID,
    kind: form.kind,
    receivedOn: form.receivedOn,
    endedOn: form.kind === 'BeaconHost' ? text(form.endedOn) : null,
    amount,
    paymentMethod: form.kind === 'Money' ? text(form.paymentMethod) : null,
    description: usesDescription ? text(form.description) : null,
    beaconID: (form.kind === 'HostFinder' || form.kind === 'BeaconHost') && form.beaconID ? Number(form.beaconID) : null,
    exemptionReason: form.kind === 'Exemption' && form.exemptionReason ? form.exemptionReason : null,
    accessGrant: form.accessGrant,
    accessUntil: form.accessGrant === 'UntilDate' ? text(form.accessUntil) : null,
    notes: text(form.notes),
  };
}
