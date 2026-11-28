using 'main.bicep'

param environmentName = 'dev'
param containerRegistry = 'ghcr.io/cursorcanis'
param minReplicas = 0

// Supplied at deploy time (pipeline secrets) — never commit real values:
param sqlAdminPassword = readEnvironmentVariable('SQL_ADMIN_PASSWORD', '')
param jwtSigningKey = readEnvironmentVariable('JWT_SIGNING_KEY', '')
