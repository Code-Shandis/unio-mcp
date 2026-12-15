import { Paper, Typography } from '@mui/material'
import { PageHeader } from '../components/common'

/** Honest placeholder: states what is not built yet. No fabricated data. */
export function PlannedPage({ title, phase }: { title: string; phase: number }) {
  return (
    <>
      <PageHeader title={title} />
      <Paper sx={{ p: 4, textAlign: 'center' }}>
        <Typography variant="h6" gutterBottom>Not implemented yet</Typography>
        <Typography color="text.secondary">This area is scheduled for Phase {phase} of the implementation plan. See docs/CHECKLIST.md.</Typography>
      </Paper>
    </>
  )
}
