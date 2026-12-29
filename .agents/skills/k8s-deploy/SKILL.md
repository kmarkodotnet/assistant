---
name: k8s-deploy
description: Docker és Kubernetes/Helm deployment szabványok. Használd Dockerfile, compose, Helm chart, CI pipeline készítésekor vagy infra-hibáknál.
---
# Docker & K8s szabványok
## Docker
- Multi-stage: sdk→runtime (.NET, non-root user), node→nginx (Angular)
- Image tag = git SHA; `latest` tilos K8s-ben
- .dockerignore kötelező; healthcheck minden image-ben
## docker-compose (lokális)
app-api + app-web + postgres, `depends_on: condition: service_healthy`, named volume a DB-nek.
## Helm chart (deploy/chart/)
- Deployment: liveness+readiness probe, resources requests/limits, 2+ replika az API-ra
- ConfigMap a konfignak, Secret-referencia a titkoknak (értékek SOHA a chartban)
- Ingress + Service; HPA CPU 70%-ra; PodDisruptionBudget
- `helm lint` és `helm template` zöld = kapu
## CI (GitHub Actions)
build → unit teszt → docker build → compose-os E2E → image push → (manuális kapu) helm upgrade
## Makefile célok
up, down, test, e2e, build-images, deploy, logs
## Megfigyelhetőség (kötelező minden termékben — az /operate előfeltétele)
- Strukturált JSON-logok stdout-ra (Serilog compact / Angular: hibák a BE
  /api/v1/client-logs végpontjára)
- /healthz (liveness) és /readyz (readiness) végpontok; /metrics ha van Prometheus
- Korrelációs azonosító (TraceId) minden kérésen, loggal együtt
- Helm chartban: a probe-ok ezekre a végpontokra mutatnak
- Smoke suite (@smoke) deploy-verifikációként is futtatható: `make smoke`
