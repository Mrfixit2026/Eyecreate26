output "api_url" {
  description = "HTTPS URL of the OTW API."
  value       = var.deploy_service ? google_cloud_run_v2_service.api[0].uri : null
}

output "cloud_sql_connection_name" {
  description = "Cloud SQL connection name for operational tooling."
  value       = google_sql_database_instance.main.connection_name
}

output "bootstrap_secret_name" {
  description = "Secret Manager secret to populate manually for one-time bootstrap."
  value       = google_secret_manager_secret.bootstrap_token.secret_id
}

output "database_admin_secret_name" {
  description = "Secret Manager secret containing the one-time database administrator credential."
  value       = google_secret_manager_secret.database_admin_password.secret_id
}

output "artifact_registry_repository" {
  description = "Docker repository path for the OTW API image."
  value       = "${var.region}-docker.pkg.dev/${var.project_id}/${google_artifact_registry_repository.api.repository_id}"
}
