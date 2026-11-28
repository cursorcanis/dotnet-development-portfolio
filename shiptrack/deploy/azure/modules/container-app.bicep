// Reusable Azure Container App with health probes, secrets and HTTP autoscaling.

@description('Container app name (also its internal DNS name inside the environment).')
param name string
param location string
param environmentId string
param image string

@description('Plain environment variables.')
param env object = {}

@description('Secret environment variables: { ENV_VAR_NAME: { secretName: string, value: string } }.')
@secure()
param secretEnv object = {}

@description('Expose to the internet (true) or only inside the environment (false).')
param external bool = false
param targetPort int = 8080
param minReplicas int = 0
param maxReplicas int = 3
param cpu string = '0.25'
param memory string = '0.5Gi'
param stickySessions bool = false

@description('Probe path; empty disables probes (for non-.NET images).')
param healthPath string = '/health'

var plainEnv = [for item in items(env): { name: item.key, value: string(item.value) }]
var secretRefs = [for item in items(secretEnv): { name: item.key, secretRef: item.value.secretName }]
var secrets = [for item in items(secretEnv): { name: item.value.secretName, value: item.value.value }]

resource app 'Microsoft.App/containerApps@2024-03-01' = {
  name: name
  location: location
  properties: {
    managedEnvironmentId: environmentId
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: secrets
      ingress: {
        external: external
        targetPort: targetPort
        transport: 'auto'
        allowInsecure: !external
        stickySessions: stickySessions ? { affinity: 'sticky' } : null
      }
    }
    template: {
      containers: [
        {
          name: name
          image: image
          resources: { cpu: json(cpu), memory: memory }
          env: concat(plainEnv, secretRefs)
          probes: empty(healthPath) ? [] : [
            { type: 'Liveness', httpGet: { path: '${healthPath}/live', port: targetPort }, periodSeconds: 30, initialDelaySeconds: 10 }
            { type: 'Readiness', httpGet: { path: '${healthPath}/ready', port: targetPort }, periodSeconds: 15, initialDelaySeconds: 10 }
          ]
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          { name: 'http', http: { metadata: { concurrentRequests: '50' } } }
        ]
      }
    }
  }
}

output fqdn string = app.properties.configuration.ingress.fqdn
output url string = 'https://${app.properties.configuration.ingress.fqdn}'
