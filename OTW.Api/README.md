# On The Way API foundation

This service is the first backend slice for the rollout: one-time platform
bootstrap, password-based sign-in, district organization setup, role claims,
and tenant-scoped school records. The SQLite database is local-development
storage, not a production multi-instance database.

## Run locally

```bash
dotnet run --project OTW.Api
```

The service listens on the URL printed by ASP.NET Core. The first
`POST /api/bootstrap` creates the only platform administrator. Sign in with
that account, then use `POST /api/organizations` to create a district and its
first DistrictAdmin account. No default credentials are included.

The default SQLite file is stored in the user's local application data
directory. Set `OTW_DATABASE_PATH` to choose another location; use a private
directory for the database and its data-protection keys, which are kept beside
the file so local sessions survive restarts. Back up and protect both together.

Run the foundation smoke test after building the service:

```bash
dotnet build OTW.Api/OTW.Api.csproj -c Release
python3 OTW.Api/tests/foundation_smoke.py
```

## Initial endpoints

- `POST /api/bootstrap` — one-time platform administrator setup
- `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`
- `POST /api/organizations` — PlatformAdmin only
- `GET /api/organizations/current` — current tenant only
- `GET /api/schools`, `POST /api/schools` — tenant-scoped; creation is DistrictAdmin only
- `GET /health`

Passwords are stored as salted PBKDF2-SHA256 hashes. Login is rate limited;
session cookies are HTTP-only and SameSite strict. Tenant IDs for school
queries come from the authenticated session, not request parameters.

## Before a real pilot

Do not expose `/api/bootstrap` publicly during deployment; restrict it to a
trusted provisioning path and disable it after setup. Put the API behind TLS,
use a managed production database and protected shared data-protection keys,
and add account recovery, invitations, audit history, retention controls, and
operational monitoring before storing student or trip data. The current
service is a foundation prototype, not a production-ready student-data system.
