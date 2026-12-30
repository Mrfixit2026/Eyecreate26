# Eyecreate26
OTW school bus tracker

## Desktop prototype

The first Windows executable prototype is in [`OTWApp`](OTWApp/README.md). It provides
interactive Parent, Driver and District screens using local demo data.

The initial backend foundation is in [`OTW.Api`](OTW.Api/README.md). It adds
organization setup, authentication and tenant-scoped school management; it is
not yet a production deployment.

The Google Cloud production infrastructure scaffold is in
[`infra/gcp`](infra/gcp/README.md). It defines Cloud SQL, Cloud Run, KMS,
Secret Manager and a guarded one-time bootstrap flow; it has not been applied
to a live project.
