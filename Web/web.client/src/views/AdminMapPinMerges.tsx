import { useCallback, useEffect, useRef, useState } from 'react';
import { DataGrid, GridColDef, GridPaginationModel } from '@mui/x-data-grid';
import { Box, FormControlLabel, IconButton, Switch, Tooltip } from '@mui/material';
import RefreshIcon from '@mui/icons-material/Refresh';
import { format, parseISO } from 'date-fns';
import './Admin.css';
import './AdminSkin.css';
import { getMapPinMerges, getMapPinMergeSettings, updateMapPinMergeSettings } from '../api/mapPinMerges';
import AdminPageHeader from '../components/admin/AdminPageHeader';
import { adminClearButtonSx } from '../components/admin/adminSx';
import { adminDataGridSlots, adminWrappingDataGridSx } from '../components/DataGridStyles';
import { useAuth } from '../hooks/useAuth';
import { MapPinMerge, MapPinMergePage } from '../types/MapPinMerge';
import { describeDevices, describeEvidence } from '../utils/mapPinMerge';
import { parseSessionRoles } from '../utils/roles';

const columns: GridColDef<MapPinMerge>[] = [
  { field: 'createdAt', headerName: 'Combined', width: 160, valueFormatter: (value: string) => format(parseISO(value), 'yyyy-MM-dd HH:mm:ss') },
  { field: 'beaconName', headerName: 'Beacon', width: 125 },
  { field: 'direction', headerName: 'Direction', width: 90, valueFormatter: (value: string | null) => value ?? '-' },
  {
    field: 'survivingMapPinID',
    headerName: 'Kept Pin',
    width: 165,
    renderCell: ({ row }) => <span>{row.survivingMapPinID}<br />{describeDevices(row.survivingAddresses)}</span>,
  },
  {
    field: 'removedMapPinID',
    headerName: 'Combined Pin',
    width: 165,
    renderCell: ({ row }) => <span>{row.removedMapPinID}<br />{describeDevices(row.removedAddresses)}</span>,
  },
  {
    field: 'evidence',
    headerName: 'Why',
    minWidth: 280,
    flex: 1,
    renderCell: ({ row }) => <span>{describeEvidence(row).map((line) => <div key={line}>{line}</div>)}</span>,
  },
];

function AdminMapPinMerges() {
  const { session } = useAuth();
  const { isAdmin } = parseSessionRoles(session?.roles);
  const [enabled, setEnabled] = useState<boolean>();
  const [isSaving, setIsSaving] = useState(false);
  const [paginationModel, setPaginationModel] = useState<GridPaginationModel>({ page: 0, pageSize: 25 });
  const [log, setLog] = useState<MapPinMergePage>({ items: [], totalCount: 0 });
  const [isLoading, setIsLoading] = useState(false);
  const [settingsError, setSettingsError] = useState<string>();
  const [logError, setLogError] = useState<string>();
  const latestRequest = useRef(0);

  const loadLog = useCallback(async () => {
    const request = ++latestRequest.current;
    setIsLoading(true);
    const response = await getMapPinMerges(paginationModel.page, paginationModel.pageSize);
    // A newer request replaces this one, so a slow answer never overwrites it.
    if (request !== latestRequest.current) {
      return;
    }
    setIsLoading(false);
    setLogError(response.errors.join(', ') || undefined);
    if (response.data) {
      setLog(response.data);
    }
  }, [paginationModel]);

  const loadSettings = useCallback(async () => {
    const response = await getMapPinMergeSettings();
    setSettingsError(response.errors.join(', ') || undefined);
    if (response.data) {
      setEnabled(response.data.movementMergeEnabled);
    }
  }, []);

  useEffect(() => {
    loadLog();
  }, [loadLog]);

  useEffect(() => {
    loadSettings();
  }, [loadSettings]);

  async function handleToggle(movementMergeEnabled: boolean) {
    setIsSaving(true);
    const response = await updateMapPinMergeSettings({ movementMergeEnabled });
    setIsSaving(false);
    setSettingsError(response.errors.join(', ') || undefined);
    if (response.data) {
      setEnabled(response.data.movementMergeEnabled);
    }
  }

  return (
    <Box className="admin-page admin-page--xwide" sx={{ width: '100%', minHeight: '100vh', boxSizing: 'border-box' }}>
      <Box sx={{ maxWidth: 1400, margin: '0 auto' }}>
        <AdminPageHeader
          title="Map Pin Merges"
          description="Map pins combined because they belong to one train. Merges are kept for 30 days."
        />

        {(settingsError || logError) && <div className="error-message" role="alert">{[settingsError, logError].filter(Boolean).join('; ')}</div>}

        <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 2 }}>
          <FormControlLabel
            control={
              <Switch
                checked={enabled ?? false}
                disabled={!isAdmin || enabled === undefined || isSaving}
                onChange={(e) => handleToggle(e.target.checked)}
              />
            }
            label="Combine DPU and HOT/EOT pins at multi-track beacons"
            sx={{ color: 'var(--admin-text-primary)', '& .MuiFormControlLabel-label.Mui-disabled': { color: 'var(--admin-text-secondary)' } }}
          />
          <Tooltip title="Refresh data">
            <span>
              <IconButton
                aria-label="refresh data"
                onClick={() => { loadLog(); loadSettings(); }}
                disabled={isLoading}
                sx={{ ...adminClearButtonSx, '&.Mui-disabled': { color: 'var(--admin-text-secondary)' } }}
              >
                <RefreshIcon />
              </IconButton>
            </span>
          </Tooltip>
        </Box>
        <p style={{ color: 'var(--admin-text-secondary)', marginTop: 0 }}>
          Pins are combined when they were heard together at the same two beacons in a row, going the same way, and no
          other pin could be the match. Turning this off takes effect with the next reading and does not separate pins
          already combined. To separate a wrong match, delete its pin from the map; the next readings start new pins.
          Single-track beacons always combine pins. {!isAdmin && 'Only an Admin can change this setting.'}
        </p>

        <DataGrid
          autoHeight
          rows={log.items}
          rowCount={log.totalCount}
          loading={isLoading}
          paginationMode="server"
          paginationModel={paginationModel}
          onPaginationModelChange={setPaginationModel}
          columns={columns}
          pageSizeOptions={[10, 25, 50]}
          disableColumnMenu
          disableColumnSorting
          disableRowSelectionOnClick
          getRowHeight={() => 'auto'}
          localeText={{ noRowsLabel: 'No pins have been combined in the last 30 days.' }}
          slots={adminDataGridSlots}
          sx={adminWrappingDataGridSx}
        />
      </Box>
    </Box>
  );
}

export default AdminMapPinMerges;
