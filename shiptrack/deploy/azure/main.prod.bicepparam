using 'main.bicep'

param environmentName = 'prod'
param containerRegistry = 'ghcr.io/cursorcanis'
// Keep one warm replica of each service in prod to avoid cold starts.
param minReplicas = 1

param sqlAdminPassword = readEnvironmentVariable('SQL_ADMIN_PASSWORD', '')
param jwtSigningKey = readEnvironmentVariable('JWT_SIGNING_KEY', '')
