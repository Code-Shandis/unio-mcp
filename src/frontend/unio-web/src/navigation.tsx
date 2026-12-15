import AccountTreeIcon from '@mui/icons-material/AccountTreeOutlined'
import AdminPanelSettingsIcon from '@mui/icons-material/AdminPanelSettingsOutlined'
import AnalyticsIcon from '@mui/icons-material/AnalyticsOutlined'
import ArticleIcon from '@mui/icons-material/ArticleOutlined'
import BuildIcon from '@mui/icons-material/BuildOutlined'
import BusinessIcon from '@mui/icons-material/BusinessOutlined'
import CableIcon from '@mui/icons-material/CableOutlined'
import DashboardIcon from '@mui/icons-material/SpaceDashboardOutlined'
import DnsIcon from '@mui/icons-material/DnsOutlined'
import EngineeringIcon from '@mui/icons-material/EngineeringOutlined'
import GavelIcon from '@mui/icons-material/GavelOutlined'
import HubIcon from '@mui/icons-material/HubOutlined'
import MemoryIcon from '@mui/icons-material/MemoryOutlined'
import MonitorHeartIcon from '@mui/icons-material/MonitorHeartOutlined'
import NotificationsIcon from '@mui/icons-material/NotificationsActiveOutlined'
import PlayCircleIcon from '@mui/icons-material/PlayCircleOutlineOutlined'
import QueueIcon from '@mui/icons-material/QueueOutlined'
import RouteIcon from '@mui/icons-material/AltRouteOutlined'
import ShowChartIcon from '@mui/icons-material/ShowChartOutlined'
import SmartToyIcon from '@mui/icons-material/SmartToyOutlined'
import SpeedIcon from '@mui/icons-material/SpeedOutlined'
import TimelineIcon from '@mui/icons-material/TimelineOutlined'
import TuneIcon from '@mui/icons-material/TuneOutlined'
import PeopleIcon from '@mui/icons-material/PeopleOutlineOutlined'
import type { ReactElement } from 'react'

export type Plane = 'control' | 'runtime' | 'observability'

export interface NavItem {
  path: string
  label: string
  icon: ReactElement
  plane: Plane | 'unified'
  /** Phase/increment in which the screen becomes real. Items beyond what is built render an honest "not implemented" page. */
  phase: number
  built: boolean
}

export const planeTitle: Record<Plane | 'unified', string> = {
  unified: 'Platform',
  control: 'UNIO CONTROL',
  runtime: 'UNIO RUNTIME',
  observability: 'UNIO OBSERVABILITY',
}

// Single source of truth for navigation (spec: docs/fundamentals/layers.md §8).
export const nav: NavItem[] = [
  { path: '/', label: 'Unified Overview', icon: <DashboardIcon />, plane: 'unified', phase: 1, built: true },

  { path: '/control', label: 'Overview', icon: <TuneIcon />, plane: 'control', phase: 1, built: true },
  { path: '/control/mcp-registry', label: 'MCP Registry', icon: <DnsIcon />, plane: 'control', phase: 1, built: true },
  { path: '/control/agent-registry', label: 'Agent Registry', icon: <SmartToyIcon />, plane: 'control', phase: 4, built: false },
  { path: '/control/tool-registry', label: 'Tool Registry', icon: <BuildIcon />, plane: 'control', phase: 3, built: false },
  { path: '/control/workflow-definitions', label: 'Workflow Definitions', icon: <RouteIcon />, plane: 'control', phase: 5, built: false },
  { path: '/control/governance', label: 'Governance', icon: <GavelIcon />, plane: 'control', phase: 2, built: false },
  { path: '/control/organisations', label: 'Organisations', icon: <BusinessIcon />, plane: 'control', phase: 2, built: false },
  { path: '/control/access', label: 'Access Management', icon: <PeopleIcon />, plane: 'control', phase: 2, built: false },
  { path: '/control/runtime-admin', label: 'Runtime Administration', icon: <AdminPanelSettingsIcon />, plane: 'control', phase: 3, built: false },

  { path: '/runtime', label: 'Runtime Overview', icon: <HubIcon />, plane: 'runtime', phase: 1, built: true },
  { path: '/runtime/connections', label: 'MCP Connections', icon: <CableIcon />, plane: 'runtime', phase: 3, built: false },
  { path: '/runtime/workers', label: 'Active Workers', icon: <EngineeringIcon />, plane: 'runtime', phase: 3, built: false },
  { path: '/runtime/agent-executions', label: 'Agent Executions', icon: <PlayCircleIcon />, plane: 'runtime', phase: 5, built: false },
  { path: '/runtime/tool-executions', label: 'Tool Executions', icon: <BuildIcon />, plane: 'runtime', phase: 5, built: false },
  { path: '/runtime/workflow-executions', label: 'Workflow Executions', icon: <AccountTreeIcon />, plane: 'runtime', phase: 5, built: false },
  { path: '/runtime/queue', label: 'Execution Queue', icon: <QueueIcon />, plane: 'runtime', phase: 5, built: false },
  { path: '/runtime/capacity', label: 'Runtime Capacity', icon: <MemoryIcon />, plane: 'runtime', phase: 5, built: false },

  { path: '/observability/health', label: 'System Health', icon: <MonitorHeartIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/metrics', label: 'Metrics Explorer', icon: <ShowChartIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/traces', label: 'Distributed Traces', icon: <TimelineIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/logs', label: 'Centralised Logs', icon: <ArticleIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/alerts', label: 'Alerts', icon: <NotificationsIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/performance', label: 'Performance Analytics', icon: <SpeedIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/infrastructure', label: 'Infrastructure Monitoring', icon: <DnsIcon />, plane: 'observability', phase: 6, built: false },
  { path: '/observability/execution-analytics', label: 'Execution Analytics', icon: <AnalyticsIcon />, plane: 'observability', phase: 6, built: false },
]
