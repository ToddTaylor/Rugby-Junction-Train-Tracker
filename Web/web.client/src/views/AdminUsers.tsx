import { adminDataGridSlots, adminDataGridSx } from '../components/DataGridStyles';
import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useAuth } from '../hooks/useAuth';
import { parseSessionRoles } from '../utils/roles';
import { DataGrid, GridRenderCellParams } from '@mui/x-data-grid';
import { User, CreateUser, UpdateUser } from '../types/User';
import { getUsers, getUserById, createUser, updateUser, deleteUser } from '../api/users';
import './AdminUsers.css';
import '../components/admin/Contributions.css';
import './AdminSkin.css';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import IconButton from '@mui/material/IconButton';
import ClearIcon from '@mui/icons-material/Clear';
import AdminPageHeader from '../components/admin/AdminPageHeader';
import { adminClearButtonSx } from '../components/admin/adminSx';
import UserContributionsTab from '../components/admin/UserContributionsTab';
import {
  ACCESS_FILTER_LABELS,
  AccessFilter,
  describeAccess,
  matchesAccessFilter,
} from '../utils/contributionStatus';

type UserDialogTab = 'details' | 'contributions';

const ACCESS_FILTERS = Object.keys(ACCESS_FILTER_LABELS) as AccessFilter[];

const isAccessFilter = (value: string | null): value is AccessFilter =>
  value !== null && (ACCESS_FILTERS as string[]).includes(value);

/** A new user starts as a Viewer, the role with the least access. */
const defaultRoles = (roles: string[]): string[] => {
  const viewer = roles.find(r => r.toLowerCase() === 'viewer');
  return viewer ? [viewer] : roles.length > 0 ? [roles[0]] : [];
};

/** Custodians see email addresses with most of the name hidden. */
const maskEmail = (email: string) => {
  if (!email) return '';
  const [name, domain] = email.split('@');
  if (!name || !domain) return email;
  if (name.length <= 2) return '*'.repeat(name.length) + '@' + domain;
  return name.slice(0, 2) + '***@' + domain;
};

const formatDate = (dateString: string): string => {
  const date = new Date(dateString);
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  const year = date.getFullYear();
  return `${month}/${day}/${year}`;
};

const AdminUsers: React.FC = () => {
  // Role-based access control
  const { session } = useAuth();
  const { isAdmin, isCustodian } = parseSessionRoles(session?.roles);
  const [searchParams, setSearchParams] = useSearchParams();
  const [users, setUsers] = useState<User[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [showModal, setShowModal] = useState(false);
  const [editingUser, setEditingUser] = useState<User | null>(null);
  const [formData, setFormData] = useState<CreateUser>({
    firstName: '',
    lastName: '',
    email: '',
    isActive: true,
    contributionsLocked: false,
    roles: [],
  });
  const [availableRoles, setAvailableRoles] = useState<string[]>([]);
  const [activeTab, setActiveTab] = useState<UserDialogTab>('details');
  const accessParam = searchParams.get('access');
  const accessFilter: AccessFilter = isAccessFilter(accessParam) ? accessParam : 'all';

  // Pagination, search, and sort state
  const [searchQuery, setSearchQuery] = useState('');
  const [sortField] = useState<'firstName' | 'lastName' | 'email'>('lastName');
  const [sortDirection] = useState<'asc' | 'desc'>('asc');


  useEffect(() => {
    if (!isAdmin && !isCustodian) {
      return;
    }
    loadUsers();
    loadRoles();
  }, []);

  // The Contributions page links here with ?edit=<user id> to open that user's Contributions tab (read-only for Custodians).
  useEffect(() => {
    const editId = Number(searchParams.get('edit'));
    if (!editId || loading) {
      return;
    }
    const user = users.find(u => u.id === editId);
    if (user) {
      handleEdit(user, 'contributions');
    }
    const next = new URLSearchParams(searchParams);
    next.delete('edit');
    setSearchParams(next, { replace: true });
  }, [loading, users, searchParams]);

  /** Reloads one user after their contributions change, so the Access column and summary stay current. */
  const refreshUser = useCallback(async (id: number) => {
    const response = await getUserById(id);
    if (response.data) {
      const fresh = response.data;
      setUsers(prev => prev.map(u => u.id === id ? fresh : u));
      setEditingUser(prev => prev && prev.id === id ? fresh : prev);
    }
  }, []);

  const setAccessFilter = (filter: AccessFilter) => {
    const next = new URLSearchParams(searchParams);
    if (filter === 'all') {
      next.delete('access');
    } else {
      next.set('access', filter);
    }
    setSearchParams(next, { replace: true });
  };

  /**
   * Only Admins create, change and delete users. Custodians may only look at a user's details, but may add, edit
   * and delete their contributions unless an Admin has locked them.
   */
  const readOnly = !isAdmin;
  const contributionsReadOnly = (user: User) => !isAdmin && user.contributionsLocked;

  const loadRoles = async () => {
    try {
      const { data, errors } = await (await import('../api/roles')).getRoles();
      if (errors.length > 0) {
        setError(errors.join(', '));
      } else {
        setAvailableRoles(data || []);
      }
    } catch (err) {
      setError('Failed to load roles');
    }
  };

  const loadUsers = async () => {
    setLoading(true);
    setError(null);
    const response = await getUsers();
    if (response.errors.length > 0) {
      setError(response.errors.join(', '));
    } else {
      setUsers(response.data || []);
    }
    setLoading(false);
  };

  const handleCreate = () => {
    setEditingUser(null);
    setFormData({
      firstName: '',
      lastName: '',
      email: '',
      isActive: true,
      contributionsLocked: false,
      roles: defaultRoles(availableRoles),
    });
    setError(null);
    setActiveTab('details');
    setShowModal(true);
  };

  const handleEdit = (user: User, tab: UserDialogTab = 'details') => {
    setEditingUser(user);
    setError(null);
    setActiveTab(tab);
    setFormData({
      firstName: user.firstName,
      lastName: user.lastName,
      email: user.email,
      isActive: user.isActive,
      contributionsLocked: user.contributionsLocked,
      roles: user.roles,
    });
    setShowModal(true);
  };

  const handleDelete = async (id: number) => {
    if (!confirm('Are you sure you want to delete this user?')) return;

    const response = await deleteUser(id);
    if (response.success) {
      setUsers(users.filter(u => u.id !== id));
    } else {
      alert('Error deleting user: ' + response.errors.join(', '));
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (readOnly) return;

    // Validate required fields
    if (!formData.firstName.trim()) {
      setError('First name is required');
      return;
    }
    if (!formData.lastName.trim()) {
      setError('Last name is required');
      return;
    }
    if (!formData.email.trim()) {
      setError('Email is required');
      return;
    }

    // Validate name lengths
    if (formData.firstName.length > 25) {
      setError('First name must be 25 characters or less');
      return;
    }
    if (formData.lastName.length > 25) {
      setError('Last name must be 25 characters or less');
      return;
    }

    // Validate email format
    const emailRegex = /^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$/;
    if (!emailRegex.test(formData.email)) {
      setError('Please enter a valid email address (e.g., user@example.com)');
      return;
    }

    if (editingUser) {
      // Update existing user
      const updateData: UpdateUser = {
        id: editingUser.id,
        ...formData,
      };
      const response = await updateUser(editingUser.id, updateData);
      if (response.errors.length > 0) {
        setError(response.errors.join(', '));
      } else if (response.data) {
        setUsers(users.map(u => u.id === editingUser.id ? response.data! : u));
        setShowModal(false);
      }
    } else {
      // Create new user
      const response = await createUser(formData);
      if (response.errors.length > 0) {
        setError(response.errors.join(', '));
      } else if (response.data) {
        // Stay open as Edit User so a first contribution can be added straight away.
        setUsers([...users, response.data]);
        setEditingUser(response.data);
        setActiveTab('contributions');
      }
    }
  };

  const handleRoleChange = (role: string) => {
    setFormData(prev => ({
      ...prev,
      roles: [role]
    }));
  };


  // Filter users based on search query and access
  const filteredUsers = users.filter(user => {
    if (!matchesAccessFilter(user.contributionSummary, accessFilter)) return false;
    if (!searchQuery) return true;
    const query = searchQuery.toLowerCase();
    const fullName = `${user.firstName} ${user.lastName}`.toLowerCase();
    return fullName.includes(query) || user.email.toLowerCase().includes(query);
  });

  // Sort filtered users
  const sortedUsers = [...filteredUsers].sort((a, b) => {
    let aVal: string, bVal: string;

    if (sortField === 'firstName') {
      aVal = a.firstName.toLowerCase();
      bVal = b.firstName.toLowerCase();
    } else if (sortField === 'lastName') {
      aVal = a.lastName.toLowerCase();
      bVal = b.lastName.toLowerCase();
    } else {
      aVal = a.email.toLowerCase();
      bVal = b.email.toLowerCase();
    }

    if (sortDirection === 'asc') {
      return aVal.localeCompare(bVal);
    } else {
      return bVal.localeCompare(aVal);
    }
  });

  // DataGrid paging (future-ready)
  const paginatedUsers = sortedUsers; // DataGrid will handle paging

  // Reset to page 1 when search changes
  const handleSearchChange = (query: string) => {
    setSearchQuery(query);
  };

  if (!isAdmin && !isCustodian) {
    return <div style={{ color: '#e0e0e0', background: '#1a1a1a', padding: '2em' }}>You do not have permission to view this page.</div>;
  }

  if (loading) {
    return <div className="admin-users-loading">Loading users...</div>;
  }

  return (
    <div className="admin-users admin-page">

      <AdminPageHeader
        title="Users"
        description={readOnly
          ? 'View users, and add or change their contributions unless an Admin has locked them.'
          : 'Manage user identity, active status, role assignment, and contributions.'}
      />

      {error && <div className="error-message">{error}</div>}

      <div className="users-controls" style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginBottom: 16 }}>
        <div className="search-box" style={{ display: 'flex', alignItems: 'center', gap: 8, maxWidth: 400 }}>
          <TextField
            label="Filter by Name or Email"
            variant="outlined"
            size="small"
            value={searchQuery}
            onChange={(e) => handleSearchChange(e.target.value)}
            className="admin-input"
            fullWidth={false}
            slotProps={{ inputLabel: { shrink: true } }}
            style={{ width: '100%', minWidth: 200, maxWidth: 400 }}
          />
          <TextField
            select
            label="Access"
            size="small"
            value={accessFilter}
            onChange={(e) => setAccessFilter(e.target.value as AccessFilter)}
            className="admin-input"
            slotProps={{ inputLabel: { shrink: true }, select: { native: true } }}
            style={{ minWidth: 180 }}
          >
            {ACCESS_FILTERS.map(f => <option key={f} value={f}>{ACCESS_FILTER_LABELS[f]}</option>)}
          </TextField>
          <Tooltip title="Clear filters">
            <IconButton
              sx={adminClearButtonSx}
              aria-label="clear filters"
              onClick={() => {
                setSearchQuery('');
                setAccessFilter('all');
              }}
            >
              <ClearIcon />
            </IconButton>
          </Tooltip>
        </div>
        {isAdmin && (
          <button className="btn-primary" onClick={handleCreate}>Add User</button>
        )}
      </div>

      <div className="admin-table-container">
        <div style={{ width: '100%' }}>
          <DataGrid
            autoHeight
            rows={paginatedUsers.map(u => ({ ...u, id: u.id }))}
            columns={[
              {
                field: 'lastName',
                headerName: 'Last Name',
                width: 130,
              },
              {
                field: 'firstName',
                headerName: 'First Name',
                width: 120,
              },
              {
                field: 'email',
                headerName: 'Email',
                flex: 1,
                minWidth: 200,
                renderCell: (params: GridRenderCellParams<User, string>) => isCustodian
                  ? <span>{maskEmail(params.value ?? '')}</span>
                  : <span>{params.value}</span>,
              },
              {
                field: 'lastActive',
                headerName: 'Last Active',
                width: 120,
                renderCell: (params: GridRenderCellParams<User, string>) => params.value ? formatDate(params.value) : 'Never',
              },
              {
                field: 'contributionSummary',
                headerName: 'Access',
                // Wide enough for a padlock and "! Review Lapsed 12/31/2026".
                width: 240,
                sortable: false,
                renderCell: (params: GridRenderCellParams<User>) => {
                  const access = describeAccess(params.row.contributionSummary);
                  const flagged = access.tone === 'warning' || access.tone === 'danger';
                  return (
                    <span className={`access-label access-label--${access.tone}`}>
                      {params.row.contributionsLocked && (
                        <span className="access-lock" role="img" aria-label="Contributions locked by an Admin"
                          title="Contributions locked by an Admin: Custodians cannot change them">🔒</span>
                      )}
                      {flagged ? '! ' : ''}{access.label}
                    </span>
                  );
                },
              },
              {
                field: 'roles',
                headerName: 'Roles',
                width: 110,
                renderCell: (params: GridRenderCellParams<User, string[]>) => (
                  <div className="roles-badges">
                    {params.value && params.value.map((role: string) => (
                      <span key={role} className="role-badge">{role}</span>
                    ))}
                  </div>
                ),
              },
              {
                field: 'isActive',
                headerName: 'Status',
                width: 90,
                renderCell: (params: GridRenderCellParams<User, boolean>) => (
                  <span
                    style={{
                      color: params.value ? '#4caf50' : '#f44336',
                    }}
                  >
                    {params.value ? 'Active' : 'Inactive'}
                  </span>
                ),
              },
              {
                field: 'actions',
                headerName: 'Actions',
                width: 170,
                sortable: false,
                renderCell: (params: GridRenderCellParams<User>) => (
                  <div className="actions-cell" style={{ display: 'flex', alignItems: 'center', height: '100%', gap: 8 }}>
                    <button className="btn-edit" style={{ minWidth: 70, padding: '8px 16px', borderRadius: 4, display: 'flex', alignItems: 'center', justifyContent: 'center', height: '36px' }} onClick={() => handleEdit(params.row, readOnly ? 'contributions' : 'details')}>
                      {contributionsReadOnly(params.row) ? 'View' : 'Edit'}
                    </button>
                    {isAdmin && (
                      <button className="btn-delete" style={{ minWidth: 70, padding: '8px 16px', borderRadius: 4, display: 'flex', alignItems: 'center', justifyContent: 'center', height: '36px' }} onClick={() => handleDelete(params.row.id)}>Delete</button>
                    )}
                  </div>
                ),
              },
            ]}
            pageSizeOptions={[10, 25, 50]}
            initialState={{
              pagination: { paginationModel: { pageSize: 10, page: 0 } },
              sorting: { sortModel: [{ field: 'lastName', sort: 'asc' }] },
            }}
            sortingOrder={['asc', 'desc', null]}
            disableColumnMenu
            slots={adminDataGridSlots}
            sx={adminDataGridSx}
          />
        </div>
      </div>

      {showModal && (
        <div className="modal-overlay" onClick={() => setShowModal(false)}>
          <div className="modal-content modal-content--wide" onClick={(e) => e.stopPropagation()}>
            <div className="modal-header">
              <h2>
                {!editingUser ? 'Create User' : `${contributionsReadOnly(editingUser) ? 'User' : 'Edit User'}: ${editingUser.firstName} ${editingUser.lastName}`}
              </h2>
              <button className="modal-close" onClick={() => setShowModal(false)}>×</button>
            </div>

            <div className="user-dialog-tabs" role="tablist">
              <button
                type="button"
                role="tab"
                aria-selected={activeTab === 'details'}
                className={`user-dialog-tab ${activeTab === 'details' ? 'active' : ''}`}
                onClick={() => setActiveTab('details')}
              >
                Details
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={activeTab === 'contributions'}
                className={`user-dialog-tab ${activeTab === 'contributions' ? 'active' : ''}`}
                onClick={() => setActiveTab('contributions')}
                disabled={!editingUser}
                title={editingUser ? undefined : 'Create the user first'}
              >
                Contributions{editingUser?.contributionSummary ? ` (${editingUser.contributionSummary.count})` : ''}
              </button>
            </div>

            {activeTab === 'contributions' && editingUser ? (
              <>
                <UserContributionsTab
                  user={editingUser}
                  readOnly={contributionsReadOnly(editingUser)}
                  notice={editingUser.contributionsLocked
                    ? (isAdmin
                      ? 'Locked: Custodians can see these contributions but cannot add, edit or delete them. Unlock on the Details tab.'
                      : 'An Admin has locked this user\'s contributions. Ask an Admin to change them.')
                    : undefined}
                  onChanged={() => refreshUser(editingUser.id)}
                />
                <div className="modal-actions">
                  <button type="button" className="btn-secondary" onClick={() => setShowModal(false)}>
                    Close
                  </button>
                </div>
              </>
            ) : (
            <>
            {error && <div className="error-message">{error}</div>}

            <form className="user-details-form" onSubmit={handleSubmit}>
              <fieldset className="user-details-fieldset" disabled={readOnly}>
              <div className="form-group">
                <label htmlFor="firstName">First Name</label>
                <input
                  type="text"
                  id="firstName"
                  value={formData.firstName}
                  onChange={(e) => setFormData({ ...formData, firstName: e.target.value })}
                  maxLength={25}
                />
              </div>

              <div className="form-group">
                <label htmlFor="lastName">Last Name</label>
                <input
                  type="text"
                  id="lastName"
                  value={formData.lastName}
                  onChange={(e) => setFormData({ ...formData, lastName: e.target.value })}
                  maxLength={25}
                />
              </div>

              <div className="form-group">
                <label htmlFor="email">Email</label>
                <input
                  type="text"
                  id="email"
                  value={readOnly && isCustodian ? maskEmail(formData.email) : formData.email}
                  onChange={(e) => setFormData({ ...formData, email: e.target.value })}
                  placeholder="user@example.com"
                />
              </div>

              <div className="form-group">
                <label htmlFor="role">Role</label>
                {availableRoles.length === 0 ? (
                  <span>Loading roles...</span>
                ) : (
                  <select
                    id="role"
                    className="role-select"
                    value={formData.roles[0] ?? ''}
                    onChange={(e) => handleRoleChange(e.target.value)}
                  >
                    {formData.roles.length === 0 && <option value="" disabled>Choose a role</option>}
                    {availableRoles.map(role => (
                      <option key={role} value={role}>{role}</option>
                    ))}
                  </select>
                )}
              </div>

              <div className="form-group">
                <label className="checkbox-label">
                  <input
                    type="checkbox"
                    checked={formData.isActive}
                    onChange={(e) => setFormData({ ...formData, isActive: e.target.checked })}
                  />
                  Active
                </label>
              </div>

              <div className="form-group">
                <label className="checkbox-label">
                  <input
                    type="checkbox"
                    checked={formData.contributionsLocked}
                    onChange={(e) => setFormData({ ...formData, contributionsLocked: e.target.checked })}
                  />
                  Lock Contributions
                </label>
                <div className="field-hint">Custodians can see this user's contributions but cannot add, edit or delete them.</div>
              </div>
              </fieldset>

              <div className="modal-actions">
                <button type="button" className="btn-secondary" onClick={() => setShowModal(false)}>
                  {readOnly ? 'Close' : 'Cancel'}
                </button>
                {!readOnly && (
                  <button type="submit" className="btn-primary">
                    {editingUser ? 'Update' : 'Create'}
                  </button>
                )}
              </div>
            </form>
            </>
            )}
          </div>
        </div>
      )}
    </div>
  );
};

export default AdminUsers;
