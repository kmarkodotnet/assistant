# Family OS — futtatás előre buildelt Docker image-ekből (build nélkül)

> Státusz: v1.0 · Dátum: 2026-12-28 · Nyelv: magyar
> Kiegészíti: [DELIVERY.md](DELIVERY.md) (OAuth, backup, TLS — ott van
> részletesen) és [deploy-raspberry-pi.md](deploy-raspberry-pi.md)
> (Pi-specifikus hardver/OS-kérdések, cross-build). Ez a dokumentum azt írja
> le, hogyan indítsd a stacket **anélkül, hogy bármit is buildelnél** — a
> `.github/workflows/release.yml` már elkészítette és publikálta az
> image-eket a `ghcr.io/kmarkodotnet/` registrybe.

Ez a laikus-barát verzió: nem kell `dotnet`, `node`, `npm`, se buildx —
csak Docker (Desktop Windows/macOS-en, Engine Linuxon/Raspberry Pi-n) és egy
internetkapcsolat az image-ek letöltéséhez (egyszer).

## 0. Mit igazoltunk — arm/v7 verdikt

A kérdés: fut-e a Family OS 32-bit Raspberry Pi OS-en is, vagy csak
64-bit-en? Ellenőrizve `docker manifest inspect`-tel (2026-12-28):

| Image | linux/amd64 | linux/arm64 | linux/arm/v7 (32-bit) |
|---|---|---|---|
| `mcr.microsoft.com/dotnet/sdk:10.0` | ✅ | ✅ | ✅ |
| `mcr.microsoft.com/dotnet/aspnet:10.0` | ✅ | ✅ | ✅ |
| `node:22-alpine` | ✅ | ✅ | ✅ |
| `nginx:1.25-alpine` | ✅ | ✅ | ✅ |
| `pgvector/pgvector:pg16` (postgres) | ✅ | ✅ | ❌ nincs 32-bit |
| `ollama/ollama` | ✅ | ✅ | ❌ nincs 32-bit |

**Verdikt: a .NET 10 ÉS a web-image minden bázis-image-e publikál
linux/arm/v7-et is** — tehát az `api`/`workers`/`web` image a `release.yml`
3 platformra épül: `linux/amd64, linux/arm64, linux/arm/v7`. Egyedül a
Postgres és az Ollama nem fut 32-biten — de ezek ebben a stackben soha
nincsenek a Pi-n buildelve/futtatva kényszerítve: a Postgres mindig
konténerben fut (csak 64-bit Pi-n, lásd (B) szcenárió lent), az Ollama pedig
**mindig natívan telepítve** fut (soha nem konténerben), ezért ennek sincs
32-bit akadálya a gyakorlatban.

**Fontos, ettől független korlát:** a `docker/api.Dockerfile` és
`docker/workers.Dockerfile` korábban hardcode-olt `linux-x64` .NET RID-del
publikáltak — ez minden nem-amd64 image-et működésképtelenné tett volna
("exec format error" a Pi-n). Ez javítva lett (`TARGETARCH` alapján
automatikusan `linux-x64`/`linux-arm64`/`linux-arm` RID-et választ a build),
a multi-arch image-ek ettől futnak ténylegesen a célarchitektúrán.

## 1. Image-névtér és tagek

A `release.yml` a következő image-eket publikálja minden `vX.Y.Z` git
tag-re (és a legutóbbi main-ágbeli buildet `latest`-ként):

```
ghcr.io/kmarkodotnet/family-os-api:latest     (vagy :v1.2.3, :1.2)
ghcr.io/kmarkodotnet/family-os-workers:latest
ghcr.io/kmarkodotnet/family-os-web:latest
```

Ezeket a `docker-compose.images.yml` felülbírálás húzza be a `build:`
szakaszok helyett — lásd a fájl fejlécét. Két env-változó vezérli:

```
IMAGE_PREFIX=ghcr.io/kmarkodotnet/   # saját registry esetén írd felül
IMAGE_TAG=latest                     # vagy egy konkrét verzió, pl. v1.2.3
```

## 2. Közös előfeltétel mindhárom forgatókönyvhöz

```bash
# repo klónozása VAGY a release GitHub oldaláról letöltött
# family-os-compose-bundle.zip kicsomagolása (csak a compose-fájlokat,
# .env.example-t és a scripts/docker/nginx segédfájlokat tartalmazza —
# nincs szükség a teljes forráskódra)
cp .env.example .env
# töltsd ki a .env-et: POSTGRES_PASSWORD, APP_DB_PASSWORD, BOOTSTRAP_ADMIN_EMAIL,
# ALLOWED_EMAILS, GOOGLE_CLIENT_ID/SECRET stb. — részletek: DELIVERY.md 2b.

./scripts/init-tls-ca.sh family-os.lan   # belső TLS-CA (DELIVERY.md 5.)
```

---

## (A) Szcenárió: minden egy Windows PC-n (Docker Desktop)

A legegyszerűbb eset: egy gép, Docker Desktop, minden service rajta fut.

```bash
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env pull
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env up -d --no-build
```

(vagy — ha a repo is megvan — `make up-images`)

**Ollama ezen a gépen:** az alap `docker-compose.yml` defaultja
`OLLAMA_HOST` hiányában `host.docker.internal:11434`-re mutat, ami Docker
Desktopon automatikusan a HOST gép felé fordítódik. Két lehetőséged van:

- **Natívan, Windows alól** (ajánlott, egyszerűbb és a GPU-dat is
  kihasználja): telepítsd az [Ollama Windows-appot](https://ollama.com/download),
  hagyd az alapértelmezett `127.0.0.1:11434`-en — a konténerek
  `host.docker.internal`-on át elérik. Nincs más teendő.
- **Konténerben, de akkor GPU-passthrough kell**: ez a stack szándékosan
  NEM futtat Ollama-konténert (lásd 4. szakasz), mert az NVIDIA
  GPU-passthrough Docker Desktop + WSL2 alatt külön telepítést igényel
  (`NVIDIA Container Toolkit` a WSL2-disztróban, lásd
  [NVIDIA dokumentáció](https://docs.nvidia.com/cuda/wsl-user-guide/index.html))
  és réteg réteg hátán bonyolítja a setupot GPU nélküli előnyök nélkül —
  ha mégis ezt választod, saját felelősségre indíts egy külön
  `ollama/ollama` konténert `--gpus=all`-lal, és állítsd `OLLAMA_HOST`-ot
  a konténer nevére.

---

## (B) Szcenárió: Raspberry Pi (64-bit) + GPU-s PC (split topológia)

Az `api`/`workers`/`web` a Pi-n fut (alacsony fogyasztás), a **Postgres és
az Ollama egy másik, GPU-s PC-n** — ez a split-GPU topológia, amit a kérdés
már "támogatottnak" feltételezett, és ami után ez a dokumentum egységesíti:
most ugyanaz az `OLLAMA_HOST`/`DB_HOST` mechanizmus működik build-es ÉS
image-es módban is.

**1. A GPU-s PC-n** (Windows vagy Linux):

```bash
# Postgres konténerben, publikálva az 5432-es porton a LAN-ra:
docker compose -f docker-compose.yml -f docker-compose.strong-pc.yml --env-file .env up -d --no-deps postgres
# (vagy: make strong-pc-up)

# Ollama NATÍVAN telepítve (nem konténerben — lásd 0. és 4. szakasz),
# beállítva, hogy a LAN-ra is figyeljen:
#   Windows: OLLAMA_HOST=0.0.0.0:11434 környezeti változó, majd app/service újraindítás
#   Linux:   Environment="OLLAMA_HOST=0.0.0.0:11434" az ollama.service drop-in fájljában,
#            majd `sudo systemctl daemon-reload && sudo systemctl restart ollama`
```

Tűzfalon engedélyezd az 5432 és 11434 portot **csak a LAN alhálózat
felől** (NE a teljes internet felé — LAN-only elv, ADR-0003). Jegyezd fel a
gép LAN IP-jét (pl. `192.168.1.50`).

**2. A Raspberry Pi-n** (64-bit OS — 32-bit esetén lásd
[deploy-raspberry-pi.md](deploy-raspberry-pi.md) 2. szakasz az
OS-cseréhez):

```bash
# .env-ben:
DB_HOST=192.168.1.50
OLLAMA_HOST=192.168.1.50
RPI_API_MEM_LIMIT=512m   # opcionális, lásd docker-compose.rpi.yml

docker compose -f docker-compose.yml -f docker-compose.images.yml \
  -f docker-compose.rpi.yml --env-file .env pull api workers web
docker compose -f docker-compose.yml -f docker-compose.images.yml \
  -f docker-compose.rpi.yml --env-file .env up -d --no-build --no-deps api workers web
```

(vagy: `make rpi-up`)

Ellenőrzés: `nc -zv $DB_HOST 5432` és `nc -zv $OLLAMA_HOST 11434` a Pi-ről.

---

## (C) Szcenárió: minden egy (Linux vagy Windows) szerveren

Megegyezik (A)-val, csak nem feltétlenül Docker Desktop a runtime (lehet
sima Docker Engine egy Linux szerveren is — ugyanaz a parancs):

```bash
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env pull
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env up -d --no-build
```

Linux Docker Engine-en a `docker-compose.yml` már tartalmaz egy
`extra_hosts: host.docker.internal:host-gateway` bejegyzést az
api/workers service-eken, hogy a `host.docker.internal` default
(natívan ugyanazon a szerveren futó Ollama) itt is működjön — Docker
Desktopon ez a sor ártalmatlanul redundáns.

Ha a Postgres/Ollama mégis külön gépen van: ugyanaz, mint (B)-nél, csak a
Pi-specifikus `docker-compose.rpi.yml`-t hagyd el (nincs rá szükség, ha a
futtató gép nem gyenge hardver).

---

## 3. Miért nincs Ollama-konténer ebben a stackben

Szándékos döntés (lásd commit "ollama runs on pc, easy to manual setup" és
`docker-compose.strong-pc.yml` fejléce): a GPU-passthrough Dockerben
(NVIDIA Container Toolkit, WSL2-specifikus lépések, driver-verzió-ütközések)
sokkal törékenyebb és nehezebben hibakereshető, mint egy natív Ollama
telepítés, miközben a natív install ugyanúgy elérhető a konténerekből a
`host.docker.internal`/`OLLAMA_HOST` mechanizmuson át. Az API/Workers kódja
(`OllamaOptions`, `Ai:Ollama:BaseUrl`) csak egy HTTP base URL-t vár — teljesen
mindegy neki, hogy az Ollama konténerben vagy natívan fut-e a célgépen.

## 4. Frissítés egy új verzióra

```bash
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env pull
docker compose -f docker-compose.yml -f docker-compose.images.yml --env-file .env up -d --no-build
```

Konkrét verzióra rögzítve: `IMAGE_TAG=v1.3.0` a `.env`-ben (vagy a parancs
elé írva) a `latest` helyett.

## 5. Saját registry / helyi build-ek

Ha nem akarsz a `ghcr.io/kmarkodotnet/`-re támaszkodni, buildeld és
pusholt a saját registrydbe:

```bash
make rpi-buildx-setup   # egyszeri előkészítés (buildx + QEMU)
make images IMAGE_PREFIX=docker.io/sajat-felhasznalo/ IMAGE_TAG=v1.0.0
```

Csak a gép natív platformjára, gyors helyi teszthez (nincs multi-arch,
nincs push):

```bash
make images-local IMAGE_TAG=dev
```
