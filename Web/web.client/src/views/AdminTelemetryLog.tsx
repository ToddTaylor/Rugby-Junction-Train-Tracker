import { adminDataGridSlots, adminWrappingDataGridSx } from '../components/DataGridStyles';
import { useEffect, useState } from "react";
import './Admin.css';
import '../App.css';
import './AdminSubdivisions.css';
import './AdminTelemetryLog.css';
import { DataGrid, GridColDef, GridPaginationModel, GridSortModel } from '@mui/x-data-grid';
import { Box, TextField, FormControl, InputLabel, Select, MenuItem, IconButton, Tooltip, Checkbox, ListItemText } from '@mui/material';
import ClearIcon from '@mui/icons-material/Clear';
import RefreshIcon from '@mui/icons-material/Refresh';
import { getTelemetryLogPage, TelemetryLogFilters, TelemetryLogPage } from '../api/telemetryLog';
import { telemetryMessage, telemetryStatus } from '../utils/telemetryMessage';
import { format, parseISO } from "date-fns";
import AdminPageHeader from '../components/admin/AdminPageHeader';
import './AdminSkin.css';
import { adminClearButtonSx } from '../components/admin/adminSx';

const NO_FILTERS: TelemetryLogFilters = { beaconNames: [], sources: [], addressIds: '', trainIds: '', pinIds: '' };

function AdminTelemetryLog() {
    const [filters, setFilters] = useState<TelemetryLogFilters>(NO_FILTERS);
    const [appliedFilters, setAppliedFilters] = useState<TelemetryLogFilters>(NO_FILTERS);
    const [paginationModel, setPaginationModel] = useState<GridPaginationModel>({ page: 0, pageSize: 25 });
    const [sortModel, setSortModel] = useState<GridSortModel>([]);
    const [refreshCount, setRefreshCount] = useState(0);
    const [log, setLog] = useState<TelemetryLogPage>({ rows: [], totalCount: 0, beaconNames: [] });
    const [isLoading, setIsLoading] = useState(false);

    const changeFilter = (change: Partial<TelemetryLogFilters>) => setFilters(prev => ({ ...prev, ...change }));
    // Clicking a value in the grid shows only the rows with that value, whatever was filtered before.
    const showOnly = (filter: Partial<TelemetryLogFilters>) => setFilters({ ...NO_FILTERS, ...filter });

    const filterMenuProps = {
        PaperProps: {
            sx: {
                backgroundColor: 'var(--admin-bg-surface-alt)',
                color: 'var(--admin-text-primary)',
                border: '1px solid var(--admin-border)',
                '& .MuiMenuItem-root': {
                    color: 'var(--admin-text-primary)',
                },
                '& .MuiMenuItem-root:hover': {
                    backgroundColor: 'var(--admin-row-hover)',
                },
                '& .MuiMenuItem-root.Mui-selected': {
                    backgroundColor: 'rgba(44, 137, 232, 0.22)',
                },
                '& .MuiMenuItem-root.Mui-selected:hover': {
                    backgroundColor: 'rgba(44, 137, 232, 0.3)',
                },
                '& .MuiCheckbox-root': {
                    color: 'var(--admin-text-secondary)',
                },
                '& .MuiCheckbox-root.Mui-checked': {
                    color: 'var(--admin-accent)',
                },
            },
        },
    };

    // Waits for a pause in typing, then goes back to the first page of the new result.
    useEffect(() => {
        const timer = setTimeout(() => {
            setAppliedFilters(filters);
            setPaginationModel(prev => prev.page === 0 ? prev : { ...prev, page: 0 });
        }, 300);
        return () => clearTimeout(timer);
    }, [filters]);

    useEffect(() => {
        const request = new AbortController();
        const sort = sortModel[0];
        setIsLoading(true);
        getTelemetryLogPage({
            filters: appliedFilters,
            page: paginationModel.page,
            pageSize: paginationModel.pageSize,
            sort: sort?.sort ? { field: sort.field, descending: sort.sort === 'desc' } : undefined
        }, request.signal)
            .then(page => {
                if (!request.signal.aborted) {
                    setLog(page);
                }
            })
            .catch(error => {
                if (!request.signal.aborted) {
                    console.error('Error fetching telemetries:', error);
                }
            })
            .finally(() => {
                if (!request.signal.aborted) {
                    setIsLoading(false);
                }
            });
        // A newer request replaces this one, so a slow answer never overwrites it.
        return () => request.abort();
    }, [appliedFilters, paginationModel, sortModel, refreshCount]);

    const columns: GridColDef[] = [
        {
            field: 'beaconName',
            headerName: 'Beacon',
            width: 115,
            renderCell: (params: any) => {
                const beaconName = params.row?.beaconName;
                if (!beaconName) return <span>-</span>;
                return (
                    <a
                        href="#"
                        style={{ color: 'var(--admin-accent)', textDecoration: 'underline', cursor: 'pointer' }}
                        onClick={e => {
                            e.preventDefault();
                            showOnly({ beaconNames: [beaconName] });
                        }}
                    >
                        {beaconName}
                    </a>
                );
            },
        },
        {
            field: 'mapPinID',
            headerName: 'Pin ID',
            description: 'The map pin (train) this reading was applied to. Readings with the same Address ID but different Pin IDs came from different trains.',
            width: 88,
            renderCell: (params: any) => {
                const mapPinID = params.row?.mapPinID;
                if (mapPinID === undefined || mapPinID === null) return <span>-</span>;
                return (
                    <a
                        href="#"
                        style={{ color: 'var(--admin-accent)', textDecoration: 'underline', cursor: 'pointer' }}
                        onClick={e => {
                            e.preventDefault();
                            showOnly({ pinIds: String(mapPinID) });
                        }}
                    >
                        {mapPinID}
                    </a>
                );
            },
        },
        {
            field: 'addressID',
            headerName: 'Address ID',
            width: 115,
            renderCell: (params: any) => {
                const addressID = params.row?.addressID;
                if (addressID === undefined || addressID === null) return <span>-</span>;
                return (
                    <a
                        href="#"
                        style={{ color: 'var(--admin-accent)', textDecoration: 'underline', cursor: 'pointer' }}
                        onClick={e => {
                            e.preventDefault();
                            showOnly({ addressIds: String(addressID) });
                        }}
                    >
                        {addressID}
                    </a>
                );
            },
        },
        {
            field: 'trainID',
            headerName: 'Train ID',
            description: 'The train ID a DPU reports. HOT and EOT devices have none.',
            width: 96,
            renderCell: (params: any) => {
                const trainID = params.row?.trainID;
                if (trainID === undefined || trainID === null) return <span>-</span>;
                return (
                    <a
                        href="#"
                        style={{ color: 'var(--admin-accent)', textDecoration: 'underline', cursor: 'pointer' }}
                        onClick={e => {
                            e.preventDefault();
                            showOnly({ trainIds: String(trainID) });
                        }}
                    >
                        {trainID}
                    </a>
                );
            },
        },
        {
            field: 'moving',
            headerName: 'Moving',
            width: 92,
            type: 'boolean',
                renderCell: (params: any) => {
                    const moving = params.row?.moving;
                    if (moving === null || moving === undefined) {
                        return <span>-</span>;
                    }
                    return moving
                        ? <span style={{ color: '#4caf50', fontSize: '1.2em', fontWeight: 'bold' }}>✓</span>
                        : <span style={{ color: '#f44336', fontSize: '1.2em', fontWeight: 'bold' }}>✕</span>;
                },
        },
        {
            field: 'brakePipePressure',
            headerName: 'BP',
            width: 58,
            renderCell: (params: any) =>
                params.row?.brakePipePressure !== undefined && params.row?.brakePipePressure !== null
                    ? <span>{params.row.brakePipePressure}</span>
                    : <span>-</span>,
        },
        { field: 'source', headerName: 'Source', width: 88 },
        {
            field: 'lastUpdate',
            headerName: 'Last Update',
            width: 145,
            renderCell: (params: any) =>
                    params.row?.lastUpdate
                        ? format(parseISO(params.row.lastUpdate), 'yyyy-MM-dd HH:mm:ss')
                        : '',
        },
        {
            field: 'discarded',
            headerName: 'Status',
            description: 'Accepted readings update the map. Discarded readings do not.',
            width: 85,
            renderCell: ({ row }) => (
                <span style={{ color: row.discarded ? '#ff8a80' : '#81c784' }}>{telemetryStatus(row)}</span>
            ),
        },
        {
            field: 'message',
            headerName: 'Message',
            description: 'Why a reading was discarded, or a note about an accepted one.',
            minWidth: 260,
            flex: 1,
            sortable: false,
            renderCell: ({ row }) => <span>{telemetryMessage(row)}</span>,
        },
    ];

    // Ensure proper wrapping of all JSX elements
    return (
        <Box
            className="admin-page admin-page--xwide"
            sx={{
                width: '100%',
                minHeight: '100vh',
                boxSizing: 'border-box',
            }}
        >
            <Box
                sx={{
                    maxWidth: 1400,
                    margin: '0 auto',
                }}
            >
                <AdminPageHeader
                    title="Telemetry Log"
                    description="Inspect raw telemetry packets and quickly filter by beacon, source, and train identifiers."
                />

                <Box sx={{ display: 'flex', alignItems: 'center', gap: 2, mb: 2 }}>
                    <FormControl sx={{ minWidth: 220, backgroundColor: 'var(--admin-bg-surface-alt)', borderRadius: 1, border: '1px solid var(--admin-border)' }} size="small">
                        <InputLabel
                            id="beacon-name-select-label"
                            sx={{
                                color: 'var(--admin-text-primary)',
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                padding: '0 4px',
                                zIndex: 1,
                            }}
                        >
                            Filter by Beacon Name
                        </InputLabel>
                        <Select
                            labelId="beacon-name-select-label"
                            multiple
                            value={filters.beaconNames}
                            label="Filter by Beacon Name"
                            MenuProps={filterMenuProps}
                            onChange={e => {
                                const value = e.target.value;
                                changeFilter({ beaconNames: typeof value === 'string' ? value.split(',') : value });
                            }}
                            renderValue={(selected) =>
                                selected.length === 0 ? <em>All</em> : selected.join(', ')
                            }
                            sx={{
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                color: 'var(--admin-text-primary)',
                                borderRadius: 1,
                                '.MuiSelect-icon': { color: 'var(--admin-text-primary)' },
                            }}
                        >
                            <MenuItem value="" disabled>
                                <em>All</em>
                            </MenuItem>
                            {log.beaconNames.map(name => (
                                <MenuItem key={name} value={name}>
                                    <Checkbox checked={filters.beaconNames.indexOf(name) > -1} />
                                    <ListItemText primary={name} />
                                </MenuItem>
                            ))}
                        </Select>
                    </FormControl>
                    <FormControl sx={{ minWidth: 160, backgroundColor: 'var(--admin-bg-surface-alt)', borderRadius: 1, border: '1px solid var(--admin-border)' }} size="small">
                        <InputLabel
                            id="source-select-label"
                            sx={{
                                color: 'var(--admin-text-primary)',
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                padding: '0 4px',
                                zIndex: 1,
                            }}
                        >
                            Filter by Source
                        </InputLabel>
                        <Select
                            labelId="source-select-label"
                            multiple
                            value={filters.sources}
                            label="Filter by Source"
                            MenuProps={filterMenuProps}
                            onChange={e => {
                                const value = e.target.value;
                                changeFilter({ sources: typeof value === 'string' ? value.split(',') : value });
                            }}
                            renderValue={(selected) =>
                                selected.length === 0 ? <em>All</em> : selected.join(', ')
                            }
                            sx={{
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                color: 'var(--admin-text-primary)',
                                borderRadius: 1,
                                '.MuiSelect-icon': { color: 'var(--admin-text-primary)' },
                            }}
                        >
                            <MenuItem value="" disabled>
                                <em>All</em>
                            </MenuItem>
                            {['EOT', 'HOT', 'DPU'].map(source => (
                                <MenuItem key={source} value={source}>
                                    <Checkbox checked={filters.sources.indexOf(source) > -1} />
                                    <ListItemText primary={source} />
                                </MenuItem>
                            ))}
                        </Select>
                    </FormControl>
                    <TextField
                        label="Filter by Address ID"
                        variant="outlined"
                        size="small"
                        value={filters.addressIds}
                        onChange={e => changeFilter({ addressIds: e.target.value })}
                        slotProps={{ inputLabel: { shrink: true } }}
                        sx={{
                            backgroundColor: 'var(--admin-bg-surface-alt)',
                            borderRadius: 1,
                            '& .MuiOutlinedInput-root': {
                                color: 'var(--admin-text-primary)',
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                '& fieldset': { borderColor: 'var(--admin-border)' },
                                '&:hover fieldset': { borderColor: 'var(--admin-border)' },
                                '&.Mui-focused fieldset': { borderColor: 'var(--admin-accent)' },
                            },
                            '& label': { color: 'var(--admin-text-secondary)', backgroundColor: 'var(--admin-bg-surface-alt)', padding: '0 4px' },
                            '& label.Mui-focused': { color: 'var(--admin-accent)', backgroundColor: 'var(--admin-bg-surface-alt)' },
                        }}
                    />
                    <TextField
                        label="Filter by Train ID"
                        variant="outlined"
                        size="small"
                        value={filters.trainIds}
                        onChange={e => changeFilter({ trainIds: e.target.value })}
                        slotProps={{ inputLabel: { shrink: true } }}
                        sx={{
                            backgroundColor: 'var(--admin-bg-surface-alt)',
                            borderRadius: 1,
                            '& .MuiOutlinedInput-root': {
                                color: 'var(--admin-text-primary)',
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                '& fieldset': { borderColor: 'var(--admin-border)' },
                                '&:hover fieldset': { borderColor: 'var(--admin-border)' },
                                '&.Mui-focused fieldset': { borderColor: 'var(--admin-accent)' },
                            },
                            '& label': { color: 'var(--admin-text-secondary)', backgroundColor: 'var(--admin-bg-surface-alt)', padding: '0 4px' },
                            '& label.Mui-focused': { color: 'var(--admin-accent)', backgroundColor: 'var(--admin-bg-surface-alt)' },
                        }}
                    />
                    <TextField
                        label="Filter by Pin ID"
                        variant="outlined"
                        size="small"
                        value={filters.pinIds}
                        onChange={e => changeFilter({ pinIds: e.target.value })}
                        slotProps={{ inputLabel: { shrink: true } }}
                        sx={{
                            backgroundColor: 'var(--admin-bg-surface-alt)',
                            borderRadius: 1,
                            '& .MuiOutlinedInput-root': {
                                color: 'var(--admin-text-primary)',
                                backgroundColor: 'var(--admin-bg-surface-alt)',
                                '& fieldset': { borderColor: 'var(--admin-border)' },
                                '&:hover fieldset': { borderColor: 'var(--admin-border)' },
                                '&.Mui-focused fieldset': { borderColor: 'var(--admin-accent)' },
                            },
                            '& label': { color: 'var(--admin-text-secondary)', backgroundColor: 'var(--admin-bg-surface-alt)', padding: '0 4px' },
                            '& label.Mui-focused': { color: 'var(--admin-accent)', backgroundColor: 'var(--admin-bg-surface-alt)' },
                        }}
                    />
                    <Tooltip title="Clear filters">
                        <IconButton
                            aria-label="clear filters"
                            onClick={() => setFilters(NO_FILTERS)}
                            sx={{ ml: 1, ...adminClearButtonSx }}
                        >
                            <ClearIcon />
                        </IconButton>
                    </Tooltip>
                    <Tooltip title="Refresh data">
                        <span>
                            <IconButton
                                aria-label="refresh data"
                                onClick={() => setRefreshCount(count => count + 1)}
                                disabled={isLoading}
                                sx={{ ...adminClearButtonSx, '&.Mui-disabled': { color: 'var(--admin-text-secondary)' } }}
                            >
                                <RefreshIcon />
                            </IconButton>
                        </span>
                    </Tooltip>
                </Box>
                <DataGrid
                    autoHeight
                    rows={log.rows}
                    rowCount={log.totalCount}
                    loading={isLoading}
                    paginationMode="server"
                    paginationModel={paginationModel}
                    onPaginationModelChange={setPaginationModel}
                    sortingMode="server"
                    sortModel={sortModel}
                    onSortModelChange={setSortModel}
                    columns={columns}
                    pageSizeOptions={[5, 10, 25]}
                    sortingOrder={['asc', 'desc', null]}
                    disableColumnMenu
                    slots={adminDataGridSlots}
                    sx={adminWrappingDataGridSx}
                    getRowHeight={() => 'auto'}
                    getRowClassName={(params) => params.row.discarded ? 'discarded-row' : ''}
                />
            </Box>
        </Box>
    );
}

export default AdminTelemetryLog;
