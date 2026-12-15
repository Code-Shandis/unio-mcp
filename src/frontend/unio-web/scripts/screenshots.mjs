// Regenerates the README screenshots from a running local stack (see README "Quick start").
// Usage: node scripts/screenshots.mjs [baseUrl] [tenantId]     (uses the installed Edge/Chrome: no browser download)
import { chromium } from '@playwright/test'
import { mkdirSync } from 'node:fs'

const base = process.argv[2] ?? 'http://localhost:5173'
const tenant = process.argv[3] ?? '5e1a0000-0000-4000-8000-000000000001'
const out = new URL('../../../../docs/images/', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')
mkdirSync(out, { recursive: true })

const browser = await chromium.launch({ channel: process.env.BROWSER_CHANNEL ?? 'msedge' })
const page = await browser.newPage({ viewport: { width: 1440, height: 860 }, deviceScaleFactor: 1 })

await page.goto(base)
await page.getByLabel('Tenant ID').fill(tenant)
await page.screenshot({ path: `${out}login.png` })
await page.getByRole('button', { name: 'Sign in' }).click()

await page.getByText('UNIO RUNTIME').first().waitFor()
await page.waitForTimeout(1500)
await page.screenshot({ path: `${out}overview.png` })

await page.getByRole('link', { name: 'MCP Registry' }).click()
await page.getByText('github-tools').waitFor()
await page.waitForTimeout(800)
await page.screenshot({ path: `${out}mcp-servers.png` })
await page.getByRole('link', { name: 'Runtime Overview' }).click()
await page.getByTestId('workers-online').waitFor()
await page.waitForTimeout(1500)
await page.screenshot({ path: `${out}runtime.png` })
await page.getByRole('link', { name: 'MCP Registry' }).click()

await page.getByRole('button', { name: 'Register server' }).click()
await page.getByRole('textbox', { name: /^Name/ }).fill('payments-gateway')
await page.getByRole('textbox', { name: /^Endpoint URL/ }).fill('http://169.254.169.254/latest')
await page.getByRole('button', { name: 'Register', exact: true }).click()
await page.getByText(/blocked by egress policy/i).waitFor()
await page.screenshot({ path: `${out}ssrf-blocked.png` })

await browser.close()
console.log('screenshots written to', out)
