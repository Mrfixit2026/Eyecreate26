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
directory. Set `OTW_DATABASE_PATH` to choose another location. SQLite is for
local single-instance development only. For PostgreSQL, set
`OTW_DATABASE_PROVIDER=postgres`, `OTW_DATABASE_HOST`, `OTW_DATABASE_NAME`,
`OTW_DATABASE_USER` and `OTW_DATABASE_PASSWORD`. The Data Protection key ring
is stored in the database and shared across instances. Production at-rest
protection is provided by the Google Cloud KMS-encrypted Cloud SQL disk in the
GCP scaffold.

`POST /api/bootstrap` requires a high-entropy `OTW_BOOTSTRAP_TOKEN` setting in
the `X-OTW-Bootstrap-Token` header. The API fails closed when the token is not
configured. Keep it out of source control and disable the setting after the
first administrator is created. The configured token must contain at least 32
UTF-8 bytes. For local setup, set the token in the process environment before
running the API; do not add it to application settings.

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

Use the Google Cloud scaffold in `infra/gcp` for production database and key
storage. Put the API behind TLS, temporarily mount the bootstrap secret only
during provisioning, and remove that mount and service-account access after
setup. Add account recovery, invitations, audit history, retention controls,
and operational monitoring before storing student or trip data. The current
service is a foundation prototype, not a production-ready student-data system.
