import React, { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { DataGrid, GridRenderCellParams } from '@mui/x-data-grid';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import IconButton from '@mui/material/IconButton';
import ClearIcon from '@mui/icons-material/Clear';
import { adminDataGridSlots, adminDataGridSx } from '../components/DataGridStyles';
import AdminPageHeader from '../components/admin/AdminPageHeader';
import ContributionFormDialog from '../components/admin/ContributionFormDialog';
import { adminClearButtonSx } from '../components/admin/adminSx';
import { getContributions } from '../api/contributions';
import { getBeacons } from '../api/beacons';
import { getUsers } from '../api/users';
import { useAuth } from '../hooks/useAuth';
import { AdminBeacon } from '../types/AdminBeacon';
import { Contribution, ContributionKind } from '../types/Contribution';
import { User } from '../types/User';
import { parseSessionRoles } from '../utils/roles';
import {
  CONTRIBUTION_KIND_LABELS,
  CONTRIBUTION_KINDS,
  describeAmount,
  describeDetails,
  describeGrant,
  formatDay,
  formatMoney,
  matchesAccessFilter,
} from '../utils/contributionStatus';
import './AdminSkin.css';
import './AdminUsers.css';
import '../components/admin/Contributions.css';

const yearOf = (day: string) => Number(day.slice(0, 4));

/**
 * Every contribution, including those of deleted users, with totals for the chosen year. Admins and Custodians;
 * only Admins may change contributions.
 */
const AdminContributions: React.FC = () => {
  const { session } = useAuth();
  const { isAdmin, isCustodian } = parseSessionRoles(session?.roles);
  const navigate = useNavigate();

  const [contributions, setContributions] = useState<Contribution[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [beacons, setBeacons] = useState<AdminBeacon[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [kindFilter, setKindFilter] = useState<'all' | ContributionKind>('all');
  const [year, setYear] = useState<string>(String(new Date().getFullYear()));
  const [editing, setEditing] = useState<Contribution | null>(null);

  const load = async () => {
    setLoading(true);
    const [contributionResponse, userResponse] = await Promise.all([getContributions(), getUsers()]);
    const errors = [...contributionResponse.errors, ...userResponse.errors];
    setError(errors.length > 0 ? errors.join(', ') : null);
    setContributions(contributionResponse.data ?? []);
    setUsers(userResponse.data ?? []);
    setLoading(false);
  };

  useEffect(() => {
    if (!isAdmin && !isCustodian) {
      return;
    }
    load();
    if (isAdmin) {
      getBeacons().then(response => setBeacons(response.data ?? []));
    }
  }, []);

  const years = useMemo(() => {
    const found = new Set(contributions.map(c => yearOf(c.receivedOn)));
    found.add(new Date().getFullYear());
    return [...found].sort((a, b) => b - a);
  }, [contributions]);

  const inYear = useMemo(
    () => (year === 'all' ? contributions : contributions.filter(c => yearOf(c.receivedOn) === Number(year))),
    [contributions, year],
  );

  const totals = useMemo(() => {
    const money = inYear.filter(c => c.kind === 'Money').reduce((sum, c) => sum + (c.amount ?? 0), 0);
    const hardware = inYear.filter(c => c.kind === 'Hardware');
    const hardwareValue = hardware.reduce((sum, c) => sum + (c.amount ?? 0), 0);
    const hostsFound = inYear.filter(c => c.kind === 'HostFinder').length;
    const hosting = users.filter(u => u.contributionSummary?.status === 'Hosting').length;
    const attention = users.filter(u => matchesAccessFilter(u.contributionSummary, 'attention')).length;
    return { money, hardwareCount: hardware.length, hardwareValue, hostsFound, hosting, attention };
  }, [inYear, users]);

  const rows = useMemo(() => {
    const query = searchQuery.trim().toLowerCase();
    return inYear.filter(c => {
      if (kindFilter !== 'all' && c.kind !== kindFilter) return false;
      if (!query) return true;
      return [c.contributorName, c.description, c.paymentMethod, c.beaconName, c.notes]
        .some(v => v?.toLowerCase().includes(query));
    });
  }, [inYear, kindFilter, searchQuery]);

  const yearLabel = year === 'all' ? 'All years' : year;

  const userOf = (contribution: Contribution) =>
    contribution.userID === null ? undefined : users.find(u => u.id === contribution.userID);

  /** A row opens its user's dialog. A deleted user's row opens the contribution form, which only Admins may use. */
  const canOpen = (contribution: Contribution) => isAdmin || userOf(contribution) !== undefined;

  const openRow = (contribution: Contribution) => {
    const user = userOf(contribution);
    if (user) {
      navigate(`/admin/users?edit=${user.id}`);
    } else if (isAdmin) {
      setEditing(contribution);
    }
  };

  if (!isAdmin && !isCustodian) {
    return <div style={{ color: '#e0e0e0', background: '#1a1a1a', padding: '2em' }}>You do not have permission to view this page.</div>;
  }

  if (loading) {
    return <div className="admin-users-loading">Loading contributions...</div>;
  }

  return (
    <div className="admin-users admin-page">
      <AdminPageHeader
        title="Contributions"
        description={isAdmin
          ? 'Every contribution received, newest first. Add contributions from Edit User on the Users page.'
          : 'Every contribution received, newest first. Click a row to see that user and change their contributions, unless an Admin has locked them.'}
      />

      {error && <div className="error-message">{error}</div>}

      <div className="contribution-cards">
        <div className="contribution-card">
          <div className="contribution-card-label">{yearLabel} Money</div>
          <div className="contribution-card-value">{formatMoney(totals.money)}</div>
        </div>
        <div className="contribution-card">
          <div className="contribution-card-label">{yearLabel} Hardware</div>
          <div className="contribution-card-value">{totals.hardwareCount} {totals.hardwareCount === 1 ? 'item' : 'items'}</div>
          {totals.hardwareValue > 0 && <div className="contribution-card-note">est. {formatMoney(totals.hardwareValue)}</div>}
        </div>
        <div className="contribution-card">
          <div className="contribution-card-label">{yearLabel} Beacon Hosts Found</div>
          <div className="contribution-card-value">{totals.hostsFound}</div>
        </div>
        <div className="contribution-card">
          <div className="contribution-card-label">Beacon Hosts</div>
          <div className="contribution-card-value">{totals.hosting}</div>
          <div className="contribution-card-note">hosting now</div>
        </div>
        <div className="contribution-card">
          <div className="contribution-card-label">Needs Attention</div>
          <div className="contribution-card-value">{totals.attention}</div>
          <div className="contribution-card-note"><Link to="/admin/users?access=attention">Show users</Link></div>
        </div>
      </div>

      <div className="contributions-controls">
        <TextField
          label="Filter by Contributor or Details"
          variant="outlined"
          size="small"
          value={searchQuery}
          onChange={(e) => setSearchQuery(e.target.value)}
          className="admin-input"
          slotProps={{ inputLabel: { shrink: true } }}
          style={{ width: 300 }}
        />
        <TextField
          select
          label="Type"
          size="small"
          value={kindFilter}
          onChange={(e) => setKindFilter(e.target.value as 'all' | ContributionKind)}
          className="admin-input"
          slotProps={{ inputLabel: { shrink: true }, select: { native: true } }}
          style={{ minWidth: 150 }}
        >
          <option value="all">All</option>
          {CONTRIBUTION_KINDS.map(k => <option key={k} value={k}>{CONTRIBUTION_KIND_LABELS[k]}</option>)}
        </TextField>
        <TextField
          select
          label="Year"
          size="small"
          value={year}
          onChange={(e) => setYear(e.target.value)}
          className="admin-input"
          slotProps={{ inputLabel: { shrink: true }, select: { native: true } }}
          style={{ minWidth: 120 }}
        >
          <option value="all">All</option>
          {years.map(y => <option key={y} value={String(y)}>{y}</option>)}
        </TextField>
        <Tooltip title="Clear filters">
          <IconButton
            sx={adminClearButtonSx}
            aria-label="clear filters"
            onClick={() => {
              setSearchQuery('');
              setKindFilter('all');
              setYear(String(new Date().getFullYear()));
            }}
          >
            <ClearIcon />
          </IconButton>
        </Tooltip>
      </div>

      <div className="admin-table-container">
        <DataGrid
          autoHeight
          rows={rows}
          onRowClick={(params) => openRow(params.row as Contribution)}
          getRowClassName={(params) => (canOpen(params.row as Contribution) ? 'contribution-row--clickable' : '')}
          columns={[
            {
              field: 'receivedOn',
              headerName: 'Date',
              width: 120,
              renderCell: (params: GridRenderCellParams<Contribution, string>) => formatDay(params.value),
            },
            {
              field: 'contributorName',
              headerName: 'Contributor',
              width: 210,
              renderCell: (params: GridRenderCellParams<Contribution, string>) => (
                <span>
                  {params.value}
                  {params.row.userID === null && <span className="deleted-user-tag"> (deleted)</span>}
                </span>
              ),
            },
            {
              field: 'kind',
              headerName: 'Type',
              width: 130,
              renderCell: (params: GridRenderCellParams<Contribution, ContributionKind>) =>
                params.value ? CONTRIBUTION_KIND_LABELS[params.value] : '',
            },
            {
              field: 'amount',
              headerName: 'Amount',
              width: 120,
              renderCell: (params: GridRenderCellParams<Contribution>) => describeAmount(params.row),
            },
            {
              field: 'description',
              headerName: 'Details',
              flex: 1,
              minWidth: 220,
              sortable: false,
              renderCell: (params: GridRenderCellParams<Contribution>) => describeDetails(params.row) || '-',
            },
            {
              field: 'accessGrant',
              headerName: 'Access',
              width: 140,
              sortable: false,
              renderCell: (params: GridRenderCellParams<Contribution>) => describeGrant(params.row),
            },
            {
              field: 'recordedByName',
              headerName: 'Recorded by',
              width: 150,
            },
          ]}
          pageSizeOptions={[10, 25, 50]}
          initialState={{
            pagination: { paginationModel: { pageSize: 25, page: 0 } },
            sorting: { sortModel: [{ field: 'receivedOn', sort: 'desc' }] },
          }}
          sortingOrder={['desc', 'asc', null]}
          disableColumnMenu
          slots={adminDataGridSlots}
          sx={{ ...adminDataGridSx, '& .contribution-row--clickable': { cursor: 'pointer' } }}
        />
      </div>

      {editing && isAdmin && (
        <ContributionFormDialog
          contributorName={editing.contributorName}
          userID={editing.userID ?? 0}
          contribution={editing}
          beacons={beacons}
          onSaved={() => { setEditing(null); load(); }}
          onClose={() => setEditing(null)}
        />
      )}
    </div>
  );
};

export default AdminContributions;
