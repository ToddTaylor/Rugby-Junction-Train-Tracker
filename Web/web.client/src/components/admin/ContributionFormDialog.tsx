import React, { useState } from 'react';
import { createContribution, updateContribution } from '../../api/contributions';
import { AdminBeacon } from '../../types/AdminBeacon';
import { Contribution, ContributionExemptionReason, ContributionKind } from '../../types/Contribution';
import {
  changeExemptionReason,
  changeKind,
  ContributionForm,
  formFromContribution,
  GRANT_LABELS,
  grantChoicesFor,
  newContributionForm,
  reviewLimitFor,
  toSaveContribution,
  validateContributionForm,
} from '../../utils/contributionForm';
import {
  beaconLabel,
  CONTRIBUTION_KIND_LABELS,
  CONTRIBUTION_KINDS,
  EXEMPTION_REASON_HINTS,
  EXEMPTION_REASON_LABELS,
  EXEMPTION_REASONS,
  oneYearAfter,
  PAYMENT_METHODS,
  todayInput,
} from '../../utils/contributionStatus';
import './Contributions.css';

/** The Type choices, in alphabetical order of what they are called. */
const KINDS_BY_LABEL = [...CONTRIBUTION_KINDS].sort((a, b) => CONTRIBUTION_KIND_LABELS[a].localeCompare(CONTRIBUTION_KIND_LABELS[b]));

interface ContributionFormDialogProps {
  /** The contributor, for the title. */
  contributorName: string;
  /** The user the contribution belongs to. Not used when editing. */
  userID: number;
  /** The contribution to edit, or null to add one. */
  contribution: Contribution | null;
  beacons: AdminBeacon[];
  onSaved: (contribution: Contribution) => void;
  onClose: () => void;
}

/**
 * Adds or edits one contribution. The fields follow the type: money asks for an amount and payment method,
 * hardware for what was given and its value, and a beacon host finder or beacon host for the beacon, which also
 * says where the host is. An exemption asks why the user is exempt; one for a minor must end within a year, by its review.
 */
const ContributionFormDialog: React.FC<ContributionFormDialogProps> = ({
  contributorName,
  userID,
  contribution,
  beacons,
  onSaved,
  onClose,
}) => {
  const isNew = contribution === null;
  const [form, setForm] = useState<ContributionForm>(() =>
    contribution ? formFromContribution(contribution) : newContributionForm(todayInput()));
  const [errors, setErrors] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);

  const set = <K extends keyof ContributionForm>(key: K, value: ContributionForm[K]) =>
    setForm(prev => ({ ...prev, [key]: value }));

  const handleKind = (kind: ContributionKind) => setForm(prev => changeKind(prev, kind, isNew));

  const handleReason = (reason: ContributionExemptionReason) => setForm(prev => changeExemptionReason(prev, reason, isNew));

  const handleReceivedOn = (value: string) => {
    setForm(prev => {
      // A new contribution's one-year access follows the date received until the end date is changed by hand. So
      // does a minor's exemption when it is edited at its review: moving the date granted moves the review with it.
      const isMinor = reviewLimitFor(prev) !== '';
      const followsDate = (isNew || isMinor) && prev.accessGrant === 'UntilDate' && prev.accessUntil === oneYearAfter(prev.receivedOn);
      return { ...prev, receivedOn: value, accessUntil: followsDate ? oneYearAfter(value) : prev.accessUntil };
    });
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const problems = validateContributionForm(form);
    setErrors(problems);
    if (problems.length > 0) {
      return;
    }

    setSaving(true);
    const body = toSaveContribution(form, userID);
    const response = contribution
      ? await updateContribution(contribution.id, body)
      : await createContribution(body);
    setSaving(false);

    if (response.errors.length > 0 || !response.data) {
      setErrors(response.errors.length > 0 ? response.errors : ['The contribution could not be saved.']);
      return;
    }

    onSaved(response.data);
  };

  const kind = form.kind;
  const reviewLimit = reviewLimitFor(form);
  const beaconOptions = [...beacons].sort((a, b) => beaconLabel(a).localeCompare(beaconLabel(b)));
  // A beacon that was deleted is no longer in the list; keep its ID selectable so editing does not drop it silently.
  const beaconMissing = form.beaconID !== '' && !beacons.some(b => String(b.id) === form.beaconID);

  return (
    <div className="modal-overlay modal-overlay--stacked" onClick={onClose}>
      <div className="modal-content" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true" aria-labelledby="contribution-form-title">
        <div className="modal-header">
          <h2 id="contribution-form-title">{isNew ? 'Add Contribution' : 'Edit Contribution'}: {contributorName}</h2>
          <button type="button" className="modal-close" onClick={onClose} aria-label="Close">×</button>
        </div>

        {errors.length > 0 && <div className="error-message">{errors.join(' ')}</div>}

        <form className="contribution-form" onSubmit={handleSubmit}>
          <div className="form-row">
            <label htmlFor="contribution-kind">Type</label>
            <select id="contribution-kind" value={kind} onChange={e => handleKind(e.target.value as ContributionKind)}>
              {KINDS_BY_LABEL.map(k => <option key={k} value={k}>{CONTRIBUTION_KIND_LABELS[k]}</option>)}
            </select>
          </div>

          {kind === 'Exemption' && (
            <div className="form-row form-row--top">
              <label>Reason</label>
              <div>
                <div className="choice-group" role="radiogroup" aria-label="Reason">
                  {EXEMPTION_REASONS.map(r => (
                    <label key={r}>
                      <input type="radio" name="exemption-reason" checked={form.exemptionReason === r} onChange={() => handleReason(r)} />
                      {EXEMPTION_REASON_LABELS[r]}
                    </label>
                  ))}
                </div>
                {form.exemptionReason && <div className="field-hint">{EXEMPTION_REASON_HINTS[form.exemptionReason]}</div>}
              </div>
            </div>
          )}

          <div className="form-row">
            <label htmlFor="contribution-received">
              {kind === 'BeaconHost' ? 'Hosting Since' : kind === 'HostFinder' ? 'Date' : kind === 'Exemption' ? 'Date Granted' : 'Date Received'}
            </label>
            <input id="contribution-received" type="date" value={form.receivedOn} onChange={e => handleReceivedOn(e.target.value)} />
          </div>

          {kind === 'Money' && (
            <>
              <div className="form-row">
                <label htmlFor="contribution-amount">Amount (USD)</label>
                <input id="contribution-amount" type="number" min="0" step="0.01" value={form.amount} onChange={e => set('amount', e.target.value)} />
              </div>
              <div className="form-row">
                <label htmlFor="contribution-payment">Payment Method</label>
                <select id="contribution-payment" value={form.paymentMethod} onChange={e => set('paymentMethod', e.target.value)}>
                  {PAYMENT_METHODS.map(m => <option key={m} value={m}>{m}</option>)}
                  {form.paymentMethod && !PAYMENT_METHODS.includes(form.paymentMethod) && (
                    <option value={form.paymentMethod}>{form.paymentMethod}</option>
                  )}
                </select>
              </div>
              <div className="form-row">
                <label htmlFor="contribution-reference">Reference</label>
                <input id="contribution-reference" type="text" maxLength={500} placeholder="Optional, such as a check number"
                  value={form.description} onChange={e => set('description', e.target.value)} />
              </div>
            </>
          )}

          {(kind === 'Hardware' || kind === 'Other') && (
            <>
              <div className="form-row form-row--top">
                <label htmlFor="contribution-description">{kind === 'Hardware' ? 'What Was Donated' : 'Description'}</label>
                <textarea id="contribution-description" rows={2} maxLength={500}
                  placeholder={kind === 'Hardware' ? 'Dell OptiPlex 7050, 16 GB RAM, 2x RTL-SDR v4' : ''}
                  value={form.description} onChange={e => set('description', e.target.value)} />
              </div>
              <div className="form-row">
                <label htmlFor="contribution-value">Estimated Value</label>
                <div>
                  <input id="contribution-value" type="number" min="0" step="0.01" value={form.amount} onChange={e => set('amount', e.target.value)} />
                  <div className="field-hint">Optional, in USD.</div>
                </div>
              </div>
            </>
          )}

          {(kind === 'HostFinder' || kind === 'BeaconHost') && (
            <div className="form-row">
              <label htmlFor="contribution-beacon">Beacon</label>
              <div>
                <select id="contribution-beacon" value={form.beaconID} onChange={e => set('beaconID', e.target.value)}>
                  <option value="">Choose a Beacon</option>
                  {beaconOptions.map(b => <option key={b.id} value={String(b.id)}>{beaconLabel(b)}</option>)}
                  {beaconMissing && <option value={form.beaconID}>{contribution?.beaconName ?? `Beacon ${form.beaconID}`}</option>}
                </select>
              </div>
            </div>
          )}

          {kind === 'BeaconHost' && !isNew && (
            <div className="form-row">
              <label htmlFor="contribution-ended">Stopped Hosting On</label>
              <div>
                <input id="contribution-ended" type="date" value={form.endedOn} onChange={e => set('endedOn', e.target.value)} />
                <div className="field-hint">Leave empty while they still host.</div>
              </div>
            </div>
          )}

          <div className="form-row form-row--top">
            <label>Access</label>
            <div className="access-choices" role="radiogroup" aria-label="Access">
              {grantChoicesFor(kind, form.exemptionReason).map(grant => (
                grant === 'UntilDate' ? (
                  <div key={grant} className="until-row">
                    <label>
                      <input type="radio" name="access" checked={form.accessGrant === grant}
                        onChange={() => setForm(prev => ({ ...prev, accessGrant: grant, accessUntil: prev.accessUntil || oneYearAfter(prev.receivedOn) }))} />
                      {GRANT_LABELS[grant]}
                    </label>
                    <input type="date" aria-label="Access until" value={form.accessUntil} max={reviewLimit || undefined}
                      disabled={form.accessGrant !== 'UntilDate'} onChange={e => set('accessUntil', e.target.value)} />
                  </div>
                ) : (
                  <label key={grant}>
                    <input type="radio" name="access" checked={form.accessGrant === grant} onChange={() => set('accessGrant', grant)} />
                    {GRANT_LABELS[grant]}
                  </label>
                )
              ))}
              {reviewLimit && (
                <div className="field-hint">
                  Review by this date, at most a year after the date granted. To renew, edit this exemption and set Date Granted to the day of the review.
                </div>
              )}
            </div>
          </div>

          <div className="form-row form-row--top">
            <label htmlFor="contribution-notes">Notes</label>
            <textarea id="contribution-notes" rows={2} maxLength={1000} value={form.notes} onChange={e => set('notes', e.target.value)} />
          </div>

          <div className="modal-actions">
            <button type="button" className="btn-secondary" onClick={onClose}>Cancel</button>
            <button type="submit" className="btn-primary" disabled={saving}>{saving ? 'Saving…' : 'Save'}</button>
          </div>
        </form>
      </div>
    </div>
  );
};

export default ContributionFormDialog;
