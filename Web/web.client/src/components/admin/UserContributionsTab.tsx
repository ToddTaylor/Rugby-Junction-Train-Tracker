import React, { useCallback, useEffect, useState } from 'react';
import { deleteContribution, getContributions } from '../../api/contributions';
import { getBeacons } from '../../api/beacons';
import { AdminBeacon } from '../../types/AdminBeacon';
import { Contribution } from '../../types/Contribution';
import { User } from '../../types/User';
import {
  CONTRIBUTION_KIND_LABELS,
  describeAccess,
  describeAccessDetail,
  describeAmount,
  describeDetails,
  describeGrant,
  describeTotals,
  formatDay,
} from '../../utils/contributionStatus';
import ContributionFormDialog from './ContributionFormDialog';
import './Contributions.css';

interface UserContributionsTabProps {
  user: User;
  /** Hides Add, Edit and Delete, for a Custodian looking at a user whose contributions an Admin has locked. */
  readOnly?: boolean;
  /** A line shown above the list, such as why it cannot be changed. */
  notice?: string;
  /** Called after a contribution is added, changed or deleted, so the user's access summary can be reloaded. */
  onChanged: () => void;
}

/**
 * The Contributions tab of the user dialog: the user's access, their totals, and every contribution, with Add,
 * Edit and Delete unless read-only. Contributions save on their own; the dialog's Update saves only the user's fields.
 */
const UserContributionsTab: React.FC<UserContributionsTabProps> = ({ user, readOnly = false, notice, onChanged }) => {
  const [contributions, setContributions] = useState<Contribution[]>([]);
  const [beacons, setBeacons] = useState<AdminBeacon[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<Contribution | null>(null);
  const [formOpen, setFormOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    const response = await getContributions(user.id);
    if (response.errors.length > 0) {
      setError(response.errors.join(', '));
    } else {
      setError(null);
      setContributions(response.data ?? []);
    }
    setLoading(false);
  }, [user.id]);

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    if (!readOnly) {
      getBeacons().then(response => setBeacons(response.data ?? []));
    }
  }, [readOnly]);

  const name = `${user.firstName} ${user.lastName}`.trim();
  const access = describeAccess(user.contributionSummary);

  const handleSaved = async () => {
    setFormOpen(false);
    setEditing(null);
    await load();
    onChanged();
  };

  const handleDelete = async (contribution: Contribution) => {
    if (!confirm(`Delete this ${CONTRIBUTION_KIND_LABELS[contribution.kind].toLowerCase()} contribution from ${formatDay(contribution.receivedOn)}?`)) {
      return;
    }

    const response = await deleteContribution(contribution.id);
    if (response.errors.length > 0) {
      setError(response.errors.join(', '));
      return;
    }

    await load();
    onChanged();
  };

  return (
    <div className="user-contributions">
      <div className="contributions-summary">
        <div>
          <div className="contributions-summary-access">
            Access: <span className={`access-label access-label--${access.tone}`}>{describeAccessDetail(user.contributionSummary)}</span>
          </div>
          <div className="contributions-summary-totals">{describeTotals(user.contributionSummary)}</div>
        </div>
        {!readOnly && (
          <button type="button" className="btn-primary" onClick={() => { setEditing(null); setFormOpen(true); }}>
            + Add Contribution
          </button>
        )}
      </div>

      {notice && <div className="contributions-lock-notice" role="note">🔒 {notice}</div>}

      {error && <div className="error-message">{error}</div>}

      {loading ? (
        <div className="contributions-empty">Loading contributions…</div>
      ) : contributions.length === 0 ? (
        <div className="contributions-empty">No contributions recorded.</div>
      ) : (
        <table className="contributions-table">
          <thead>
            <tr>
              <th className="nowrap">Date</th>
              <th className="nowrap">Type</th>
              <th className="nowrap">Amount</th>
              <th>Details</th>
              <th className="nowrap">Access</th>
              {!readOnly && <th aria-label="Actions" />}
            </tr>
          </thead>
          <tbody>
            {contributions.map(c => (
              <tr key={c.id}>
                <td className="nowrap">{formatDay(c.receivedOn)}</td>
                <td className="nowrap">{CONTRIBUTION_KIND_LABELS[c.kind]}</td>
                <td className="nowrap">{describeAmount(c)}</td>
                <td>
                  <div>{describeDetails(c) || '-'}</div>
                  {c.notes && <div className="contribution-beacon" title={c.notes}>Note: {c.notes}</div>}
                </td>
                <td className="nowrap">{describeGrant(c)}</td>
                {!readOnly && (
                  <td>
                    <div className="contribution-actions">
                      <button type="button" className="btn-edit" onClick={() => { setEditing(c); setFormOpen(true); }}>Edit</button>
                      <button type="button" className="btn-delete" onClick={() => handleDelete(c)}>Delete</button>
                    </div>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {formOpen && !readOnly && (
        <ContributionFormDialog
          contributorName={name}
          userID={user.id}
          contribution={editing}
          beacons={beacons}
          onSaved={handleSaved}
          onClose={() => { setFormOpen(false); setEditing(null); }}
        />
      )}
    </div>
  );
};

export default UserContributionsTab;
