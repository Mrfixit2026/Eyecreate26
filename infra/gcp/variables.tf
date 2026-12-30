variable "project_id" {
  description = "Google Cloud project ID that owns the production resources."
  type        = string
}

variable "region" {
  description = "Single region for Cloud Run, Cloud SQL, KMS and VPC resources."
  type        = string
}

variable "container_image" {
  description = "Published OTW API image in Artifact Registry."
  type        = string
  default     = ""
}

variable "deploy_service" {
  description = "Create the Cloud Run service after the container image has been pushed."
  type        = bool
  default     = false
}

variable "database_instance_name" {
  description = "Cloud SQL instance name."
  type        = string
  default     = "otw-production"
}

variable "database_name" {
  description = "PostgreSQL database created for the OTW API."
  type        = string
  default     = "otw"
}

variable "database_tier" {
  description = "Cloud SQL machine tier. Review regional availability and cost before apply."
  type        = string
  default     = "db-custom-2-7680"
}

variable "database_password_version" {
  description = "Increment to rotate the application database password."
  type        = number
  default     = 1
}

variable "database_admin_password_version" {
  description = "Increment to rotate the Cloud SQL administrator password."
  type        = number
  default     = 1
}

variable "min_instances" {
  description = "Minimum Cloud Run instances."
  type        = number
  default     = 1
}

variable "max_instances" {
  description = "Maximum Cloud Run instances."
  type        = number
  default     = 5
}

variable "bootstrap_enabled" {
  description = "Temporarily mount the one-time bootstrap secret in Cloud Run."
  type        = bool
  default     = false

  validation {
    condition     = !var.bootstrap_enabled || var.deploy_service
    error_message = "bootstrap_enabled can only be true when deploy_service is true."
  }
}
