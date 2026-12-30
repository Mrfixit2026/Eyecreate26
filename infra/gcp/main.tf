terraform {
  required_version = ">= 1.11.0"

  required_providers {
    google = {
      source  = "hashicorp/google"
      version = ">= 7.0, < 8.0"
    }
    google-beta = {
      source  = "hashicorp/google-beta"
      version = ">= 7.0, < 8.0"
    }
    random = {
      source  = "hashicorp/random"
      version = ">= 3.6, < 4.0"
    }
  }

  backend "gcs" {}
}

provider "google" {
  project = var.project_id
  region  = var.region
}

provider "google-beta" {
  project = var.project_id
  region  = var.region
}

locals {
  required_apis = toset([
    "artifactregistry.googleapis.com",
    "cloudkms.googleapis.com",
    "compute.googleapis.com",
    "iam.googleapis.com",
    "run.googleapis.com",
    "secretmanager.googleapis.com",
    "servicenetworking.googleapis.com",
    "sqladmin.googleapis.com",
    "vpcaccess.googleapis.com",
  ])
}

resource "google_project_service" "required" {
  for_each           = local.required_apis
  project            = var.project_id
  service            = each.value
  disable_on_destroy = false
}

resource "google_artifact_registry_repository" "api" {
  location      = var.region
  repository_id = "otw"
  description   = "On The Way API container images"
  format        = "DOCKER"

  depends_on = [google_project_service.required]
}

resource "google_kms_key_ring" "otw" {
  name     = "otw-production"
  location = var.region

  depends_on = [google_project_service.required]
}

resource "google_kms_crypto_key" "cloud_sql" {
  name            = "otw-cloud-sql"
  key_ring        = google_kms_key_ring.otw.id
  rotation_period = "7776000s"

  lifecycle {
    prevent_destroy = true
  }
}

resource "google_project_service_identity" "cloud_sql" {
  provider = google-beta
  project  = var.project_id
  service  = "sqladmin.googleapis.com"

  depends_on = [google_project_service.required]
}

resource "google_kms_crypto_key_iam_member" "cloud_sql" {
  crypto_key_id = google_kms_crypto_key.cloud_sql.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = "serviceAccount:${google_project_service_identity.cloud_sql.email}"
}

resource "google_compute_network" "otw" {
  name                    = "otw-production"
  auto_create_subnetworks = false

  depends_on = [google_project_service.required]
}

resource "google_compute_global_address" "private_services" {
  name          = "otw-private-services"
  purpose       = "VPC_PEERING"
  address_type  = "INTERNAL"
  prefix_length = 16
  network       = google_compute_network.otw.id
}

resource "google_service_networking_connection" "private_services" {
  network                 = google_compute_network.otw.id
  service                 = "servicenetworking.googleapis.com"
  reserved_peering_ranges = [google_compute_global_address.private_services.name]

  depends_on = [google_project_service.required]
}

resource "google_vpc_access_connector" "api" {
  name          = "otw-api"
  region        = var.region
  network       = google_compute_network.otw.name
  ip_cidr_range = "10.8.0.0/28"
  min_instances = 2
  max_instances = 3

  depends_on = [google_project_service.required]
}

resource "google_sql_database_instance" "main" {
  name                     = var.database_instance_name
  database_version         = "POSTGRES_16"
  region                   = var.region
  deletion_protection      = true
  encryption_key_name      = google_kms_crypto_key.cloud_sql.id
  root_password_wo         = random_password.database_admin.result
  root_password_wo_version = var.database_admin_password_version

  settings {
    tier                        = var.database_tier
    availability_type           = "REGIONAL"
    disk_type                   = "PD_SSD"
    disk_size                   = 100
    disk_autoresize             = true
    disk_autoresize_limit       = 1000
    deletion_protection_enabled = true

    backup_configuration {
      enabled                        = true
      point_in_time_recovery_enabled = true
      transaction_log_retention_days = 7

      backup_retention_settings {
        retained_backups = 14
        retention_unit   = "COUNT"
      }
    }

    ip_configuration {
      ipv4_enabled    = false
      private_network = google_compute_network.otw.id
      ssl_mode        = "ENCRYPTED_ONLY"
    }

    maintenance_window {
      day          = 7
      hour         = 3
      update_track = "stable"
    }
  }

  depends_on = [
    google_kms_crypto_key_iam_member.cloud_sql,
    google_service_networking_connection.private_services,
  ]
}

resource "google_sql_database" "app" {
  name     = var.database_name
  instance = google_sql_database_instance.main.name
}

resource "random_password" "database" {
  length  = 40
  special = false
  keepers = {
    rotation_version = tostring(var.database_password_version)
  }
}

resource "random_password" "database_admin" {
  length  = 40
  special = false
  keepers = {
    rotation_version = tostring(var.database_admin_password_version)
  }
}

resource "google_sql_user" "app" {
  name                = "otw_app"
  instance            = google_sql_database_instance.main.name
  password_wo         = random_password.database.result
  password_wo_version = var.database_password_version
}

resource "google_secret_manager_secret" "database_password" {
  secret_id = "otw-database-password"

  replication {
    auto {}
  }

  depends_on = [google_project_service.required]
}

resource "google_secret_manager_secret_version" "database_password" {
  secret                 = google_secret_manager_secret.database_password.id
  secret_data_wo         = random_password.database.result
  secret_data_wo_version = var.database_password_version
}

resource "google_secret_manager_secret" "database_admin_password" {
  secret_id = "otw-database-admin-password"

  replication {
    auto {}
  }

  depends_on = [google_project_service.required]
}

resource "google_secret_manager_secret_version" "database_admin_password" {
  secret                 = google_secret_manager_secret.database_admin_password.id
  secret_data_wo         = random_password.database_admin.result
  secret_data_wo_version = var.database_admin_password_version
}

resource "google_secret_manager_secret" "bootstrap_token" {
  secret_id = "otw-bootstrap-token"

  replication {
    auto {}
  }

  depends_on = [google_project_service.required]
}

resource "google_service_account" "runtime" {
  account_id   = "otw-api-runtime"
  display_name = "On The Way API runtime"
}

resource "google_project_iam_member" "runtime_cloud_sql" {
  project = var.project_id
  role    = "roles/cloudsql.client"
  member  = "serviceAccount:${google_service_account.runtime.email}"
}

resource "google_secret_manager_secret_iam_member" "runtime_database_password" {
  secret_id = google_secret_manager_secret.database_password.secret_id
  role      = "roles/secretmanager.secretAccessor"
  member    = "serviceAccount:${google_service_account.runtime.email}"
}

resource "google_secret_manager_secret_iam_member" "runtime_bootstrap_token" {
  count     = var.bootstrap_enabled ? 1 : 0
  secret_id = google_secret_manager_secret.bootstrap_token.secret_id
  role      = "roles/secretmanager.secretAccessor"
  member    = "serviceAccount:${google_service_account.runtime.email}"
}

resource "google_cloud_run_v2_service" "api" {
  count    = var.deploy_service ? 1 : 0
  name     = "otw-api"
  location = var.region
  ingress  = "INGRESS_TRAFFIC_ALL"

  lifecycle {
    precondition {
      condition     = length(trimspace(var.container_image)) > 0
      error_message = "container_image is required when deploy_service is true."
    }
  }

  template {
    service_account = google_service_account.runtime.email

    scaling {
      min_instance_count = var.min_instances
      max_instance_count = var.max_instances
    }

    vpc_access {
      connector = google_vpc_access_connector.api.id
      egress    = "PRIVATE_RANGES_ONLY"
    }

    containers {
      image = var.container_image

      ports {
        container_port = 8080
      }

      resources {
        limits = {
          cpu    = "1"
          memory = "512Mi"
        }
      }

      env {
        name  = "OTW_DATABASE_PROVIDER"
        value = "postgres"
      }
      env {
        name  = "OTW_DATABASE_HOST"
        value = "/cloudsql/${google_sql_database_instance.main.connection_name}"
      }
      env {
        name  = "OTW_DATABASE_NAME"
        value = google_sql_database.app.name
      }
      env {
        name  = "OTW_DATABASE_USER"
        value = google_sql_user.app.name
      }
      env {
        name = "OTW_DATABASE_PASSWORD"
        value_source {
          secret_key_ref {
            secret  = google_secret_manager_secret.database_password.secret_id
            version = google_secret_manager_secret_version.database_password.version
          }
        }
      }

      dynamic "env" {
        for_each = var.bootstrap_enabled ? [1] : []
        content {
          name = "OTW_BOOTSTRAP_TOKEN"
          value_source {
            secret_key_ref {
              secret  = google_secret_manager_secret.bootstrap_token.secret_id
              version = "latest"
            }
          }
        }
      }

      volume_mounts {
        name       = "cloudsql"
        mount_path = "/cloudsql"
      }
    }

    volumes {
      name = "cloudsql"
      cloud_sql_instance {
        instances = [google_sql_database_instance.main.connection_name]
      }
    }
  }

  depends_on = [
    google_project_iam_member.runtime_cloud_sql,
    google_secret_manager_secret_iam_member.runtime_database_password,
    google_secret_manager_secret_iam_member.runtime_bootstrap_token,
    google_secret_manager_secret_version.database_password,
    google_sql_user.app,
  ]
}

resource "google_cloud_run_v2_service_iam_member" "public_api" {
  count    = var.deploy_service ? 1 : 0
  project  = var.project_id
  location = google_cloud_run_v2_service.api[0].location
  name     = google_cloud_run_v2_service.api[0].name
  role     = "roles/run.invoker"
  member   = "allUsers"
}
