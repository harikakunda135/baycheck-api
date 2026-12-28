output "api_url" {
  value = "https://${azurerm_linux_web_app.api.default_hostname}"
}

output "sql_fqdn" {
  value = data.azurerm_mssql_server.shared.fully_qualified_domain_name
}

output "resource_group_name" {
  value = data.azurerm_resource_group.shared.name
}

output "database_name" {
  value = azurerm_mssql_database.sql.name
}
