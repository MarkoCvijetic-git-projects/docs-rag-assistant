// Parameters for the dev environment. No secrets and no IDs here: the developer's object ID is
// passed on the command line (see infra/README.md), so the repo stays free of tenant-specific values.
using 'main.bicep'

param environmentName = 'dev'
param location = 'swedencentral'
param searchSku = 'free'
param chatCapacityK = 50
param embeddingCapacityK = 100
param judgeCapacityK = 50
