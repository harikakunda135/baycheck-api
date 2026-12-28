data "azurerm_resource_group" "shared" {
  name = "rg-${var.shared_prefix}-${var.shared_env}"
}

data "azurerm_service_plan" "shared" {
  name                = "asp-${var.shared_prefix}-${var.shared_env}"
  resource_group_name = data.azurerm_resource_group.shared.name
}

data "azurerm_mssql_server" "shared" {
  name                = "sql-${var.shared_prefix}-${var.shared_env}"
  resource_group_name = data.azurerm_resource_group.shared.name
}

resource "azurerm_linux_web_app" "api" {
  name                = "app-${var.prefix}-api-${var.env}"
  location            = data.azurerm_resource_group.shared.location
  resource_group_name = data.azurerm_resource_group.shared.name
  service_plan_id     = data.azurerm_service_plan.shared.id

  site_config {
    application_stack { dotnet_version = "10.0" }
    always_on = false
  }

  app_settings = merge(
    {
      ASPNETCORE_ENVIRONMENT               = var.env
      ConnectionStrings__DefaultConnection = "Server=tcp:${data.azurerm_mssql_server.shared.fully_qualified_domain_name},1433;Initial Catalog=${azurerm_mssql_database.sql.name};Persist Security Info=False;User ID=${var.sql_admin_login};Password=${var.sql_admin_password};MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;"
      Authentication__Authority            = var.authentication_authority
      Authentication__Audience             = var.authentication_audience
    },
    { for i, origin in var.allowed_origins : "Cors__AllowedOrigins__${i}" => origin }
  )

  https_only = true
}

resource "azurerm_mssql_database" "sql" {
  name           = "sqldb-${var.prefix}-${var.env}"
  server_id      = data.azurerm_mssql_server.shared.id
  sku_name       = "Basic"
  max_size_gb    = 2
  zone_redundant = false
}
