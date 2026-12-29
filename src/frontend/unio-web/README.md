# unio-web

The UNIO MCP admin UI: React, TypeScript, Vite, MUI, TanStack Query, Zustand, React Router, React Hook Form and Zod.

It talks to the Control plane API only (`/api/v1`, `/dev/token`, `/health`), plus the runtime readiness probe through
`/plane/runtime/health/ready`. In containers `nginx.conf` does the proxying.

```bash
npm install
npm run dev         # http://localhost:5173, needs the API on :8080 (see the root README)
npm run lint && npm run typecheck && npm test && npm run build
node scripts/screenshots.mjs   # regenerate docs/images from a running stack
```

Error handling relies on the API's problem details: `code`, `title`, `correlationId` and, for validation failures,
`errors` keyed by PascalCase property name.
