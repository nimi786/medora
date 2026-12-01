# Medora

Medora is a doctor appointment booking platform. This
repository holds Sprint 1 to 10: patient registration and profile history,
doctor catalog search, and admin doctor onboarding, with an Express API at
the root and a React UI in `web/`. See
`specs/app_spec.md` for the full specification; the spec is the source of
truth.

## Stack

Node.js 22+ with Express, MySQL (local XAMPP / MariaDB) through `mysql2`, and
Vitest for testing. The database setup is in
[docs/database-setup.md](docs/database-setup.md).

## Quick start

Run everything from the repository root.

```bash
# 0. Start MySQL in XAMPP, create the `medora` database, and copy .env.example to .env
#    (step by step: docs/database-setup.md)

# 1. Install dependencies (root and web/; web/ is installed automatically)
npm install

# 2. Apply the database schema (the API also does this on start)
npm run migrate

# 3. Seed demo data (optional: the API also seeds an empty database on start)
npm run seed

# 4. Start the API and the web UI together
npm start         # same as `npm run dev`
```

`npm start` runs both processes in one terminal, with output prefixed
`[api]` and `[web]`:

- API: http://localhost:4000 (applies migrations, seeds if empty)
- Web UI: http://localhost:5173 (proxies `/api` to port 4000)

Press Ctrl+C to stop both. Open http://localhost:5173 and log in with a
seeded account (below).

### Run the tests

```bash
npm test                        # Vitest suite (unit, API, architecture)
npm run test:coverage           # writes coverage/coverage.xml and coverage/lcov.info
cd web && npx playwright test   # end-to-end tests; starts both servers itself
```

### Running the pieces separately

```bash
npm run start:api               # API only, port 4000
npm run start:web               # web UI only, port 5173 (needs the API for data)
cd web && npm run dev           # equivalent to start:web
```

`GET /api/health` returns `{"status":"ok"}` once the server is listening.
The database connection comes from the `DB_HOST`, `DB_PORT`, `DB_USER`,
`DB_PASSWORD`, and `DB_NAME` environment variables (or a `.env` file). See
`.env.example`.

## Seeded accounts (synthetic, example.test domains)

- Admin: `admin.one@example.test` / `Sample-Pass-1`
- Patients: `ava.thompson@example.test`, `noah.patel@example.test`,
  `riley.chen@example.test` (same password)

Log in with `POST /api/auth/login` to obtain a bearer token, then call
`GET /api/doctors` with `Authorization: Bearer <token>`.

## CI

GitLab CI runs the test suite on merge requests and on the dev and main branches.
