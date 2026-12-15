import { AppBar, Box, Chip, Drawer, IconButton, List, ListItemButton, ListItemIcon, ListItemText, ListSubheader, Toolbar, Tooltip, Typography } from '@mui/material'
import LogoutIcon from '@mui/icons-material/Logout'
import { NavLink, Outlet } from 'react-router'
import { useAuth } from '../store/auth'
import { nav, planeTitle, type NavItem } from '../navigation'

const WIDTH = 264

export function AppShell() {
  const { tenantId, signOut } = useAuth()
  const groups = [...new Set(nav.map((n) => n.plane))]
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
            <List key={g} dense subheader={<ListSubheader sx={{ bgcolor: 'transparent', lineHeight: '32px', letterSpacing: 1 }}>{planeTitle[g]}</ListSubheader>}>
              {nav.filter((n: NavItem) => n.plane === g).map((n: NavItem) => (
                <ListItemButton key={n.path} component={NavLink} to={n.path} end={n.path === '/'}
                  sx={{ '&.active': { bgcolor: 'action.selected', borderRight: '2px solid', borderColor: 'primary.main' } }}>
                  <ListItemIcon sx={{ minWidth: 36 }}>{n.icon}</ListItemIcon>
                  <ListItemText primary={n.label} />
                  {!n.built && <Chip size="small" label={`P${n.phase}`} variant="outlined" sx={{ height: 18, fontSize: 10 }} />}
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
