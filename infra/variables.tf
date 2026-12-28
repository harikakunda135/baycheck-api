variable "prefix" {
  type    = string
  default = "baycheck"
}

variable "env" {
  type    = string
  default = "dev"
}

variable "shared_prefix" {
  type = string
}

variable "shared_env" {
  type    = string
  default = "dev"
}

variable "sql_admin_login" {
  type = string
}

variable "sql_admin_password" {
  type      = string
  sensitive = true
}

variable "allowed_origins" {
  type    = list(string)
  default = []
}

variable "authentication_authority" {
  type = string
}

variable "authentication_audience" {
  type = string
}
