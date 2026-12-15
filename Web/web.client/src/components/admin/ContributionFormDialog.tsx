import React, { useState } from 'react';
import { createContribution, updateContribution } from '../../api/contributions';
import { AdminBeacon } from '../../types/AdminBeacon';
import { Contribution, ContributionKind } from '../../types/Contribution';
import {
  changeKind,
  ContributionForm,
  formFromContribution,
  GRANT_LABELS,
  grantChoicesFor,
  newContributionForm,
  toSaveContribution,
  validateContributionForm,
} from '../../utils/contributionForm';
import { CONTRIBUTION_KIND_LABELS, CONTRIBUTION_KINDS, oneYearAfter, PAYMENT_METHODS, todayInput } from '../../utils/contributionStatus';
import './Contributions.css';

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
 * hardware for what was given and its value, a host finder for the host found, and a beacon host for the beacon.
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

  const handleReceivedOn = (value: string) => {
    setForm(prev => {
      // A new contribution's one-year access follows the date received until the end date is changed by hand.
      const followsDate = isNew && prev.accessGrant === 'UntilDate' && prev.accessUntil === oneYearAfter(prev.receivedOn);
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
  const beaconOptions = [...beacons].sort((a, b) => a.name.localeCompare(b.name));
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
          <div className="form-row form-row--top">
            <label>Type</label>
            <div className="choice-group" role="radiogroup" aria-label="Type">
              {CONTRIBUTION_KINDS.map(k => (
                <label key={k}>
                  <input type="radio" name="kind" checked={kind === k} onChange={() => handleKind(k)} />
                  {CONTRIBUTION_KIND_LABELS[k]}
                </label>
              ))}
            </div>
          </div>

          <div className="form-row">
            <label htmlFor="contribution-received">{kind === 'BeaconHost' ? 'Hosting since' : kind === 'HostFinder' ? 'Date' : 'Date received'}</label>
            <input id="contribution-received" type="date" value={form.receivedOn} onChange={e => handleReceivedOn(e.target.value)} />
          </div>

          {kind === 'Money' && (
            <>
              <div className="form-row">
                <label htmlFor="contribution-amount">Amount (USD)</label>
                <input id="contribution-amount" type="number" min="0" step="0.01" value={form.amount} onChange={e => set('amount', e.target.value)} />
              </div>
              <div className="form-row">
                <label htmlFor="contribution-payment">Payment method</label>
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
                <label htmlFor="contribution-description">{kind === 'Hardware' ? 'What was donated' : 'Description'}</label>
                <textarea id="contribution-description" rows={2} maxLength={500}
                  placeholder={kind === 'Hardware' ? 'Dell OptiPlex 7050, 16 GB RAM, 2x RTL-SDR v4' : ''}
                  value={form.description} onChange={e => set('description', e.target.value)} />
              </div>
              <div className="form-row">
                <label htmlFor="contribution-value">Estimated value</label>
                <div>
                  <input id="contribution-value" type="number" min="0" step="0.01" value={form.amount} onChange={e => set('amount', e.target.value)} />
                  <div className="field-hint">Optional, in USD.</div>
                </div>
              </div>
            </>
          )}

          {kind === 'HostFinder' && (
            <div className="form-row">
              <label htmlFor="contribution-host">Host found</label>
              <input id="contribution-host" type="text" maxLength={500} placeholder="Hartford feed mill"
                value={form.description} onChange={e => set('description', e.target.value)} />
            </div>
          )}

          {kind === 'BeaconHost' && (
            <div className="form-row">
              <label htmlFor="contribution-location">Host / location</label>
              <input id="contribution-location" type="text" maxLength={500} placeholder="Grain elevator, Slinger"
                value={form.description} onChange={e => set('description', e.target.value)} />
            </div>
          )}

          {(kind === 'Hardware' || kind === 'HostFinder' || kind === 'BeaconHost') && (
            <div className="form-row">
              <label htmlFor="contribution-beacon">{kind === 'Hardware' ? 'Used at beacon' : 'Beacon'}</label>
              <div>
                <select id="contribution-beacon" value={form.beaconID} onChange={e => set('beaconID', e.target.value)}>
                  <option value="">{kind === 'BeaconHost' ? 'Choose a beacon' : 'None'}</option>
                  {beaconOptions.map(b => <option key={b.id} value={String(b.id)}>{b.name}</option>)}
                  {beaconMissing && <option value={form.beaconID}>{contribution?.beaconName ?? `Beacon ${form.beaconID}`}</option>}
                </select>
                {kind === 'HostFinder' && <div className="field-hint">Optional. Leave empty if the beacon is not built yet.</div>}
              </div>
            </div>
          )}

          {kind === 'BeaconHost' && !isNew && (
            <div className="form-row">
              <label htmlFor="contribution-ended">Stopped hosting on</label>
              <div>
                <input id="contribution-ended" type="date" value={form.endedOn} onChange={e => set('endedOn', e.target.value)} />
                <div className="field-hint">Leave empty while they still host.</div>
              </div>
            </div>
          )}

          <div className="form-row form-row--top">
            <label>Access</label>
            <div className="access-choices" role="radiogroup" aria-label="Access">
              {grantChoicesFor(kind).map(grant => (
                grant === 'UntilDate' ? (
                  <div key={grant} className="until-row">
                    <label>
                      <input type="radio" name="access" checked={form.accessGrant === grant}
                        onChange={() => setForm(prev => ({ ...prev, accessGrant: grant, accessUntil: prev.accessUntil || oneYearAfter(prev.receivedOn) }))} />
                      {GRANT_LABELS[grant]}
                    </label>
                    <input type="date" aria-label="Access until" value={form.accessUntil}
                      disabled={form.accessGrant !== 'UntilDate'} onChange={e => set('accessUntil', e.target.value)} />
                  </div>
                ) : (
                  <label key={grant}>
                    <input type="radio" name="access" checked={form.accessGrant === grant} onChange={() => set('accessGrant', grant)} />
                    {GRANT_LABELS[grant]}
                  </label>
                )
              ))}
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
