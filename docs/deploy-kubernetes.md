# Kubernetes (Helm) telepítés

Ez a dokumentum a `deploy/chart/family-os/` Helm chart telepítését írja le. A chart az API,
a Workers és a Web (Angular+nginx) komponenseket Deployment-ként, a PostgreSQL-t (pgvector)
opcionálisan egy egyszerű StatefulSet-ként telepíti. Ollama a klaszteren kívüli (vagy
klaszteren belüli, de a chart hatókörén kívül futó) szolgáltatásnak számít — a
`config.ai.ollamaBaseUrl` értékkel kell rá mutatni.

## Előfeltételek

- Kubernetes-klaszter (1.26+) és hozzáférés `kubectl`-lel
- Helm 3.14+
- Image-ek elérhető registry-ben (`docker compose build` + `docker push`, vagy CI build/push), vagy
  `image.pullPolicy=IfNotPresent` mellett helyben betöltött image-ek (pl. `kind load` / `k3d image import`)

## 1. Image-ek

A chart három image-et vár: `<repo>/family-os-api`, `<repo>/family-os-workers`,
`<repo>/family-os-web`, ugyanazzal a taggel (alapértelmezetten `Chart.appVersion`, CI-ben a
git SHA). Állítsd be:

```yaml
image:
  registry: ghcr.io/sajat-szervezet
  tag: "<git-sha>"
```

## 2. Secret létrehozása (titok SOHA nem kerül a chartba/values-ba)

A chart kizárólag egy már létező Secret-re hivatkozik (`secrets.existingSecretName`,
alapértelmezetten `family-os-secrets`). Hozd létre a namespace-ben:

```bash
kubectl create namespace family-os

kubectl -n family-os create secret generic family-os-secrets \
  --from-literal=POSTGRES_PASSWORD='<eros-jelszo>' \
  --from-literal=APP_DB_PASSWORD='<eros-jelszo>' \
  --from-literal=GMAIL_CLIENT_SECRET='<ha-hasznalod>' \
  --from-literal=TOOLCALL_SIGNING_KEY='<ha-hasznalod-a-NL-commands-feature-et>' \
  --from-literal=TEST_LOGIN_SECRET='<csak-nem-production-tesztkornyezetben>'
```

Kötelező kulcsok: `POSTGRES_PASSWORD`, `APP_DB_PASSWORD`. A többi opcionális — a Deployment
template `optional: true` secretKeyRef-fel hivatkozik rájuk, hiányukban az adott env var
egyszerűen üres marad.

Ha Ingress TLS-t is használsz (lásd lent), a TLS Secret-et is külön, kézzel hozd létre:

```bash
kubectl -n family-os create secret tls family-os-tls \
  --cert=family-os.crt --key=family-os.key
```

## 3. Telepítés

```bash
make helm-lint   # helm lint + helm template > /dev/null — kapu
make deploy      # helm upgrade --install family-os deploy/chart/family-os -n family-os --create-namespace
```

Egyedi értékekkel:

```bash
helm upgrade --install family-os deploy/chart/family-os \
  -n family-os --create-namespace \
  -f my-values.yaml
```

Fontos `values.yaml` kulcsok:

| Kulcs | Jelentés |
|---|---|
| `postgres.external` | `false`: a chart beépített, egyszerű StatefulSet-je fut (demó/kisüzem). `true`: külső/managed Postgresre mutat (`postgres.externalHost`/`externalPort`) |
| `ingress.enabled` | Ingress erőforrás létrehozása (opcionális; alapból `false`) |
| `ingress.tls.secretName` | Meglévő `kubernetes.io/tls` Secret neve — a chart SOHA nem generál certet |
| `api.replicaCount` / `api.autoscaling.*` | Alapból 1 replika, HPA kikapcsolva (RWO PVC + indulási migráció miatt — lásd 4. szakasz és az "Ismert korlát"). Bekapcsolva: CPU 70%-ra, 2–6 replika; ReadWriteMany PVC kell hozzá |
| `config.ai.ollamaBaseUrl` | Kötelező éles beállítás — az Ollama (klaszteren kívüli vagy belüli) elérése |
| `secrets.existingSecretName` | A 2. lépésben létrehozott Secret neve |

## 4. Perzisztencia és skálázás (FONTOS)

Az API és a Workers két PVC-t osztanak meg:

- **documents** (`/data/documents`) — feltöltött dokumentumok
- **dp-keys** (`/var/lib/family-os/dp-keys`) — ASP.NET Core Data Protection kulcsok (a
  cookie-alapú auth ezeken múlik; ha az API-replikák eltérő kulcsokat generálnának, a
  meglévő session-ök érvénytelenné válnának replikák között)

Alapértelmezett `accessMode: ReadWriteOnce`. Amíg `api.replicaCount=1`, ez működik. Mihelyt
**`api.replicaCount` > 1** (pl. ha bekapcsolod az `api.autoscaling`-et — alapból ki van kapcsolva), minden API/Workers podnak
ugyanazt a PVC-t kell egyszerre, írásra csatolnia — ehhez **ReadWriteMany**-t támogató
StorageClass kell (pl. NFS, CephFS, Azure Files, AWS EFS). Ha a klaszterben nincs ilyen:

- állítsd `api.autoscaling.enabled=false` és `api.replicaCount=1` értékre, VAGY
- állíts be `accessMode: ReadWriteMany`-t egy megfelelő StorageClass-szal, VAGY
- (haladó) particionáld a dokumentum-tárolást objektumtárra (S3/MinIO) — ez jelenleg nincs
  implementálva, külön fejlesztési feladat lenne.

A `logs` könyvtár (helyi compose-ban named volume) Kubernetesben szándékosan `emptyDir` —
a strukturált JSON-logok stdout-ra mennek, amit a klaszter log-aggregátora (pl. Loki/ELK)
gyűjt be; nincs szükség perzisztens logvolume-ra.

A `backup` compose-profil (pg_dump + age titkosítás) jelenleg **nincs** Helm-ben
automatizálva (nincs CronJob-sablon) — ez nyitott kockázat, lásd a záróriportot.

## 5. Health-check

```bash
kubectl -n family-os port-forward svc/family-os-web 80:80
curl http://localhost/healthz/live
curl http://localhost/healthz/ready
```

Az API liveness/readiness próbák a `/healthz/live` és `/healthz/ready` végpontokra mutatnak
(lásd `src/FamilyOs.Api/Program.cs`). A Workers komponensnek nincs HTTP szervere — a
liveness/readiness próba `pgrep -f FamilyOs.Workers.dll` exec-próba.

## 6. Hangfire háttérfeladatok megfigyelése

Nincs Hangfire dashboard (sem Helmben, sem az API-ban nincs regisztrálva — lásd
`docs/DELIVERY.md` 9c. szakaszát). Logok és Postgres táblák alapján figyelhető:

```bash
kubectl -n family-os logs -l app.kubernetes.io/component=workers --tail=200 -f
```

## 7. `helm lint` / `helm template` kapu

```bash
make helm-lint
```

Ez a `helm lint deploy/chart/family-os` és a `helm template ... > /dev/null` parancsokat
futtatja — mindkettőnek hibamentesen kell lefutnia. A CI `helm` job-ja ugyanezt végzi el
minden PR-en (lásd `.github/workflows/ci.yml`).

## Ismert korlátok / nyitott kockázatok

- A beépített Postgres StatefulSet demó/kisüzemi célra való (nincs replikáció, failover).
- Nincs automatizált backup CronJob a Helm chartban.
- `ReadWriteMany` storage hiányában `api.replicaCount` gyakorlatilag 1-re korlátozódik.
- Az Ollama-kapcsolat (`config.ai.ollamaBaseUrl`) manuális konfiguráció — nincs
  Helm-sablon magára az Ollama szolgáltatásra.

## Ismert korlát — migráció több API-replikánál

Az API minden pod indulásakor lefuttatja az EF Core migrációkat és a seedet
(`DbSeedRunner`). A chart alapértelmezése ezért `api.replicaCount: 1` és
`api.autoscaling.enabled: false`. Ha több replikára skálázol, előbb futtasd a
migrációt egyszer (pl. `kubectl scale deploy family-os-api --replicas=1`, várd meg
a readiness-t, majd skálázz fel), vagy vezess be egy `pre-upgrade` Helm hook Jobot
a migrációra — ez a chart jelen verziójában még nincs implementálva.
