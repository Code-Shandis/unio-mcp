# Contributing to UNIO MCP

Thanks for helping! This project aims to be a serious, secure control plane for MCP servers and AI agents, so contributions
are held to a clear standard. Please read this and the [Code of Conduct](CODE_OF_CONDUCT.md).

## Ways to contribute
- Report bugs and request features via issues (use the templates).
- Pick up an item from [`docs/CHECKLIST.md`](docs/CHECKLIST.md) — anything unchecked is fair game; comment on an issue first for larger work.
- Improve docs, tests and accessibility.
- Security issues: see [SECURITY.md](SECURITY.md) — **do not** file them publicly.

## Development setup
Prerequisites: Docker and Node 24 (Ruby 4.0 is optional). See the README "Quick start".

```bash
# backend: tests, RuboCop, Brakeman and bundler-audit in disposable containers
scripts/test.sh

# frontend
cd src/frontend/unio-web && npm ci && npm run lint && npm run typecheck && npm test && npm run build
```

## Ground rules
1. **Respect the architecture.** Dependencies point inward: `app/domain` ← `app/use_cases` ← `app/adapters` and `app/controllers`. Use cases receive their collaborators; only the `Container` in `app/adapters` wires them. ActiveRecord classes are mappings without behaviour. The two planes share only the gems in `src/backend/gems`. `control/test/architecture` enforces this. Significant decisions get an ADR in `docs/architecture/adr/`.
2. **Tests with every change.** Bug fixes include a regression test. Tenant-owned data needs a cross-tenant test.
3. **Security first.** Tenant id comes only from the token claim; every tenant-owned table needs RLS in its migration and every query goes through `TenantSession`; outbound calls to user-supplied URLs go through the egress or endpoint guard; never log or persist secrets.
4. **Be honest in docs.** Don't tick a checklist item or claim a feature unless it is implemented and verified. No fake data in the UI.
5. **Keep it clean.** RuboCop (rails-omakase), Brakeman and bundler-audit must pass.
6. **Migrations** are reviewed SQL: keep RLS and grant statements, run them with the admin role (`bin/migrate`), and never create an `xmin` column (it is PostgreSQL's own, used for optimistic concurrency). Schema dumps are disabled because they lose RLS and grants.

## Pull requests
- Branch from `main`; keep PRs focused and small enough to review.
- Use [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:`, `test:`, `chore:`).
- Fill in the PR template; CI must be green.
- By contributing you agree your work is licensed under the project's [Apache-2.0 license](LICENSE). We use the
  [Developer Certificate of Origin](https://developercertificate.org/): sign off commits with `git commit -s`.

## Regenerating README screenshots
With the stack running: `cd src/frontend/unio-web && node scripts/screenshots.mjs` (uses installed Edge/Chrome).
