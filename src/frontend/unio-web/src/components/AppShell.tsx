import { AppBar, Box, Chip, Drawer, IconButton, List, ListItemButton, ListItemIcon, ListItemText, ListSubheader, Toolbar, Tooltip, Typography } from '@mui/material'
import DashboardIcon from '@mui/icons-material/SpaceDashboardOutlined'
import DnsIcon from '@mui/icons-material/DnsOutlined'
import SmartToyIcon from '@mui/icons-material/SmartToyOutlined'
import BuildIcon from '@mui/icons-material/BuildOutlined'
import AccountTreeIcon from '@mui/icons-material/AccountTreeOutlined'
import AltRouteIcon from '@mui/icons-material/AltRouteOutlined'
import PlayCircleIcon from '@mui/icons-material/PlayCircleOutlineOutlined'
import ArticleIcon from '@mui/icons-material/ArticleOutlined'
import MonitorHeartIcon from '@mui/icons-material/MonitorHeartOutlined'
import BusinessIcon from '@mui/icons-material/BusinessOutlined'
import PeopleIcon from '@mui/icons-material/PeopleOutlineOutlined'
import ShieldIcon from '@mui/icons-material/ShieldOutlined'
import ExtensionIcon from '@mui/icons-material/ExtensionOutlined'
import SettingsIcon from '@mui/icons-material/SettingsOutlined'
import FactCheckIcon from '@mui/icons-material/FactCheckOutlined'
import LogoutIcon from '@mui/icons-material/Logout'
import type { ReactElement } from 'react'
import { NavLink, Outlet } from 'react-router'
import { useAuth } from '../store/auth'

export interface NavItem { path: string; label: string; icon: ReactElement; phase: number; group: string }

// Single source of truth for navigation. `phase` > implemented phase renders an honest "planned" page.
export const IMPLEMENTED_PHASE = 1
export const nav: NavItem[] = [
  { path: '/', label: 'Overview', icon: <DashboardIcon />, phase: 1, group: 'Operate' },
  { path: '/mcp-servers', label: 'MCP Servers', icon: <DnsIcon />, phase: 1, group: 'Operate' },
  { path: '/agents', label: 'Agents', icon: <SmartToyIcon />, phase: 4, group: 'Operate' },
  { path: '/tools', label: 'Tool Registry', icon: <BuildIcon />, phase: 3, group: 'Operate' },
  { path: '/orchestration', label: 'Orchestration', icon: <AccountTreeIcon />, phase: 5, group: 'Orchestrate' },
  { path: '/workflows', label: 'Workflows', icon: <AltRouteIcon />, phase: 5, group: 'Orchestrate' },
  { path: '/executions', label: 'Executions', icon: <PlayCircleIcon />, phase: 5, group: 'Orchestrate' },
  { path: '/logs', label: 'Logs & Traces', icon: <ArticleIcon />, phase: 6, group: 'Observe' },
  { path: '/health', label: 'System Health', icon: <MonitorHeartIcon />, phase: 6, group: 'Observe' },
  { path: '/organisations', label: 'Organisations & Tenants', icon: <BusinessIcon />, phase: 2, group: 'Govern' },
  { path: '/users', label: 'Users & Permissions', icon: <PeopleIcon />, phase: 2, group: 'Govern' },
  { path: '/security', label: 'Security & Governance', icon: <ShieldIcon />, phase: 2, group: 'Govern' },
  { path: '/audit', label: 'Audit & Compliance', icon: <FactCheckIcon />, phase: 2, group: 'Govern' },
  { path: '/integrations', label: 'Integrations', icon: <ExtensionIcon />, phase: 7, group: 'Configure' },
  { path: '/settings', label: 'System Configuration', icon: <SettingsIcon />, phase: 7, group: 'Configure' },
]

const WIDTH = 264

export function AppShell() {
  const { tenantId, signOut } = useAuth()
  const groups = [...new Set(nav.map((n) => n.group))]
  return (
    <Box sx={{ display: 'flex', minHeight: '100vh' }}>
      <AppBar position="fixed" elevation={0} sx={{ zIndex: (t) => t.zIndex.drawer + 1, bgcolor: 'background.paper', borderBottom: '1px solid #1e2738' }}>
        <Toolbar>
          <Typography variant="h6" sx={{ flexGrow: 1, letterSpacing: 1 }}>UNIO <Box component="span" sx={{ color: 'primary.main' }}>MCP</Box></Typography>
          <Chip size="small" variant="outlined" label={`Tenant ${tenantId?.slice(0, 8)}…`} sx={{ mr: 1 }} />
          <Tooltip title="Sign out"><IconButton aria-label="Sign out" onClick={signOut}><LogoutIcon /></IconButton></Tooltip>
        </Toolbar>
      </AppBar>
      <Drawer variant="permanent" sx={{ width: WIDTH, '& .MuiDrawer-paper': { width: WIDTH, boxSizing: 'border-box' } }}>
        <Toolbar />
        <Box component="nav" aria-label="Primary" sx={{ overflow: 'auto', pb: 2 }}>
          {groups.map((g) => (
            <List key={g} dense subheader={<ListSubheader sx={{ bgcolor: 'transparent', lineHeight: '32px' }}>{g}</ListSubheader>}>
              {nav.filter((n) => n.group === g).map((n) => (
                <ListItemButton key={n.path} component={NavLink} to={n.path} end={n.path === '/'}
                  sx={{ '&.active': { bgcolor: 'action.selected', borderRight: '2px solid', borderColor: 'primary.main' } }}>
                  <ListItemIcon sx={{ minWidth: 36 }}>{n.icon}</ListItemIcon>
                  <ListItemText primary={n.label} />
                  {n.phase > IMPLEMENTED_PHASE && <Chip size="small" label={`P${n.phase}`} variant="outlined" sx={{ height: 18, fontSize: 10 }} />}
                </ListItemButton>
              ))}
            </List>
          ))}
        </Box>
      </Drawer>
      <Box component="main" sx={{ flexGrow: 1, p: 3, minWidth: 0 }}>
        <Toolbar />
        <Outlet />
      </Box>
    </Box>
  )
}
