import { createTheme } from '@mui/material/styles'

export const theme = createTheme({
  palette: {
    mode: 'dark',
    primary: { main: '#6ea8fe' },
    secondary: { main: '#b197fc' },
    background: { default: '#0b0f17', paper: '#121826' },
    success: { main: '#3ecf8e' }, warning: { main: '#f5b942' }, error: { main: '#ff6b6b' },
  },
  shape: { borderRadius: 8 },
  typography: { fontFamily: '"Inter", "Segoe UI", system-ui, sans-serif', h5: { fontWeight: 600 }, h6: { fontWeight: 600 } },
  components: { MuiPaper: { styleOverrides: { root: { backgroundImage: 'none', border: '1px solid #1e2738' } } } },
})
