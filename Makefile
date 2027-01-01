.PHONY: up down build test test-all test-integration lint migrate-up init-tls backup restore test-privacy ci zap-scan eval \
	rpi-buildx-setup rpi-build rpi-save rpi-push rpi-up rpi-up-all rpi-down strong-pc-up strong-pc-down \
	helm-lint deploy images images-local up-images \
	android-sync android-apk android-smoke
	android-sync android-apk android-publish android-publish-ca

up:
	docker compose up -d

down:
	docker compose down

# ---- Előre buildelt multi-arch image-ek (Windows/RPi/szerver, build nélkül futtatható
#      stack) — lásd docs/deploy-docker-images.md. IMAGE_PREFIX/IMAGE_TAG a
#      docker-compose.images.yml-lyel megegyező env-változók.
IMAGE_PREFIX ?= ghcr.io/kmarkodotnet/
IMAGE_TAG ?= latest
IMAGE_PLATFORMS ?= linux/amd64,linux/arm64,linux/arm/v7

# Multi-arch build + push egy registrybe (előtte `docker login` és
# `make rpi-buildx-setup` szükséges — ugyanazt a buildx buildert használja).
images:
	docker buildx build --platform $(IMAGE_PLATFORMS) -f docker/api.Dockerfile -t $(IMAGE_PREFIX)family-os-api:$(IMAGE_TAG) --push .
	docker buildx build --platform $(IMAGE_PLATFORMS) -f docker/workers.Dockerfile -t $(IMAGE_PREFIX)family-os-workers:$(IMAGE_TAG) --push .
	docker buildx build --platform $(IMAGE_PLATFORMS) -f docker/web.Dockerfile -t $(IMAGE_PREFIX)family-os-web:$(IMAGE_TAG) --push .

# Csak a gép natív platformjára, helyi image store-ba (gyors, teszteléshez) —
# nincs --push, nincs szükség registry-fiókra.
images-local:
	docker buildx build -f docker/api.Dockerfile -t $(IMAGE_PREFIX)family-os-api:$(IMAGE_TAG) --load .
	docker buildx build -f docker/workers.Dockerfile -t $(IMAGE_PREFIX)family-os-workers:$(IMAGE_TAG) --load .
	docker buildx build -f docker/web.Dockerfile -t $(IMAGE_PREFIX)family-os-web:$(IMAGE_TAG) --load .

# A stack indítása a publikált/helyi image-ekből, build NÉLKÜL.
up-images:
	docker compose -f docker-compose.yml -f docker-compose.images.yml pull
	docker compose -f docker-compose.yml -f docker-compose.images.yml up -d --no-build

build:
	dotnet build FamilyOs.sln

test:
	dotnet test FamilyOs.sln --filter "Category!=Integration"

test-all:
	dotnet test FamilyOs.sln

test-integration:
	dotnet test FamilyOs.sln --filter "Category=Integration"

lint:
	dotnet csharpier --check .

migrate-up:
	dotnet ef database update --project src/FamilyOs.Infrastructure --startup-project src/FamilyOs.Api

fe-install:
	cd frontend && npm ci --legacy-peer-deps

fe-build:
	cd frontend && npm run build:prod

fe-test:
	cd frontend && npm test

fe-lint:
	cd frontend && npm run lint

fe-e2e:
	cd frontend && npm run e2e:smoke

fe-e2e-all:
	cd frontend && npm run e2e

# TLS inicializálás
init-tls:
	@echo "Initializing TLS CA and certificates..."
	@chmod +x scripts/init-tls-ca.sh && ./scripts/init-tls-ca.sh

# Backup futtatás (manuális)
backup:
	@docker compose run --rm backup /etc/periodic/daily/backup

# Restore — kötelező FILE= paraméter, pl.: make restore FILE=/data/backups/db/x.dump
restore:
	@if [ -z "$(FILE)" ]; then \
		echo "Hiba: add meg a FILE valtozot, pl. make restore FILE=/data/backups/db/family-os-20241215_020001.dump"; \
		exit 1; \
	fi
	@docker compose run --rm -v $(PWD)/scripts/restore.sh:/restore.sh:ro backup /restore.sh $(FILE)

# Privacy assertion teszt (CI red gate)
test-privacy:
	dotnet test tests/FamilyOs.Infrastructure.Tests --filter "Category=PrivacyAssertion" --no-build

# Full CI
ci:
	dotnet build FamilyOs.sln --no-incremental
	dotnet test FamilyOs.sln
	cd frontend && npm run build:prod

# AI-minőség eval-harness (F2, 06-ai-minoseg-vegrehajtasi-terv) — NEM része a make test/ci-nek
# (Category=Eval trait), mert valós, helyi Ollama-t igényel. OLLAMA_BASE_URL és EVAL_MODEL
# felülírható env-ből; a seed a reprodukálhatóság kedvéért fixen 42 (F1 kontraktja).
eval:
	OLLAMA_BASE_URL=$${OLLAMA_BASE_URL:-http://localhost:11434} \
	EVAL_MODEL=$${EVAL_MODEL:-qwen3-coder:30b} \
	EVAL_GIT_SHA=$$(git rev-parse --short HEAD) \
	dotnet test tests/FamilyOs.Eval --filter "Category=Eval"

# Helm chart lint + render — kapu (AGENTS.md "Minőségi kapuk": helm lint + helm template hibamentes)
helm-lint:
	helm lint deploy/chart/family-os
	helm template family-os deploy/chart/family-os > /dev/null

# Helm telepítés/upgrade. Előfeltétel: a family-os-secrets Secret létezik a namespace-ben
# (lásd docs/deploy-kubernetes.md). Egyedi értékekhez: make deploy HELM_ARGS="-f my-values.yaml"
deploy:
	helm upgrade --install family-os deploy/chart/family-os \
	  -n family-os --create-namespace \
	  $(HELM_ARGS)

# ZAP scan (needs running stack)
zap-scan:
	@docker run --rm -t zaproxy/zap-stable zap-baseline.py \
	  -t http://localhost:8080 \
	  -r zap-report.html || true

# ---- Android (Capacitor) — lásd docs/fable_review_sonnet_implement/08-android-port-terv-full.md, M1 ----
# Előfeltétel a CI-gépen: JDK 21 (Temurin — lásd android.yml:35 és app/build.gradle
# sourceCompatibility/targetCompatibility), Android SDK (compileSdk/targetSdk 35, minSdk 29
# a frontend/android/variables.gradle-ben pinnelve) — lásd a terv 4. szakaszát.
# `assembleDebug` az AGP alapértelmezett, automatikusan generált debug-keystore-jával írja
# alá az APK-t (nincs repóba tett keystore — az release-aláírás csak M8.1-ben jön, K3/K4
# emberi kapuval).
android-sync: fe-build
	cd frontend && npx cap sync android

android-apk: android-sync
	cd frontend/android && ./gradlew assembleDebug
	@echo "Debug APK: frontend/android/app/build/outputs/apk/debug/app-debug.apk"

# ---- Android emulátoros smoke (Maestro) — M7.2, lásd 08-android-port-terv-full.md M7 ----
# Helyi futtatás ELŐFELTÉTELEI (a CI-ben a .github/workflows/android-smoke.yml intézi
# mindezt automatikusan — ez a target a helyi megismétléshez/hibakereséshez való):
#   1. Futó Android emulátor (API 34, `google_apis` image — NEM `google_apis_playstore`,
#      mert a CA-telepítés `adb root`-ot igényel), pl.:
#        $ANDROID_HOME/emulator/emulator -avd <avd-name> -no-snapshot-save
#   2. Maestro CLI telepítve és a PATH-on (`curl -Ls "https://get.maestro.mobile.dev" | bash`).
#   3. A compose-stack fut, HTTPS-en, a teszt-CA-val, amely tartalmazza az emulátor
#      host-loopback címét (10.0.2.2) a SAN-ban:
#        LAN_IP=10.0.2.2 ./scripts/init-tls-ca.sh family-os.local 10.0.2.2
#        docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d --build postgres api workers web
#   4. A CA telepítve az emulátorra (adb root + /data/misc/user/0/cacerts-added/ — lásd
#      a CI-workflow "Install CA" lépését), és a debug APK telepítve (`make android-apk`
#      után `adb install -r frontend/android/app/build/outputs/apk/debug/app-debug.apk`).
# HATÓKÖR: csak a 01/02 flow (szerver-beállítás + bejelentkező oldal látható) — a 03
# (offline-overlay) bejelentkezett állapotot igényel, lásd a YAML-ok fejlécét.
android-smoke: ## emulator + Maestro smoke (web 8443-on, lasd docker-compose.smoke.yml)
	maestro test frontend/android/maestro/01-setup-server.yaml frontend/android/maestro/02-test-login.yaml
# ---- M8.2 — Android APK/CA publikálás a /downloads/ statikus útvonalra ----
# (08-android-port-terv-full.md, docker/nginx/family-os.conf /downloads/ location,
# docs/android/README.md M8 szakasz.) A `web` service futó konténerébe másol a
# `downloads` named volume-ba (`docker compose cp` — NEM igényel image-rebuildet, sem a
# konténer leállítását). Kötelező: APK= a lemezen lévő .apk elérési útja (pl. a CI-ból
# letöltött `app-release.apk` artifact, vagy helyi `make android-apk` debug-build).
# Használat: make android-publish APK=frontend/android/app/build/outputs/apk/release/app-release.apk
android-publish:
	@test -n "$(APK)" || (echo "Hiba: add meg az APK valtozot, pl. make android-publish APK=frontend/android/app/build/outputs/apk/release/app-release.apk" && exit 1)
	@test -f "$(APK)" || (echo "Hiba: nem talalhato fajl: $(APK)" && exit 1)
	docker compose cp "$(APK)" web:/usr/share/nginx/html/downloads/family-os.apk
	@echo "Publikalva: /downloads/family-os.apk"

# A belső CA-tanúsítvány publikálása ugyanoda (docker/nginx/certs/ca.crt, lásd
# scripts/init-tls-ca.sh) — a mobile-setup.page.ts és a downloads/index.html is erre a
# fájlnévre hivatkozik. Csak akkor kell újra futtatni, ha a CA rotálódott.
android-publish-ca:
	@test -f docker/nginx/certs/ca.crt || (echo "Hiba: docker/nginx/certs/ca.crt nem talalhato - eloszor futtasd: make init-tls" && exit 1)
	docker compose cp docker/nginx/certs/ca.crt web:/usr/share/nginx/html/downloads/family-os-ca.crt
	@echo "Publikalva: /downloads/family-os-ca.crt"

# ---- Raspberry Pi cross-build — lásd docs/deploy-raspberry-pi.md ----
# RPI_PLATFORM/RPI_TAG együtt változtatandó a Pi architektúrája szerint:
#   64-bit Pi (Pi 3/4/5, Zero 2 W 64-bit OS-sel): linux/arm64  + arm64-latest (alapértelmezett)
#   32-bit Pi (bármelyik Pi 32-bit OS-sel):       linux/arm/v7 + armv7-latest
RPI_PLATFORM ?= linux/arm64
RPI_TAG ?= arm64-latest
RPI_REGISTRY ?=

# Egyszeri lépés: buildx builder QEMU-emulációval a cross-buildhez
rpi-buildx-setup:
	docker buildx create --name family-os-rpi --driver docker-container --use 2>/dev/null || docker buildx use family-os-rpi
	docker buildx inspect --bootstrap

# api/workers/web image-ek buildelése a célplatformra és betöltése a helyi
# Docker image store-ba (csak megtekintésre/exportra jó, natívan nem
# futtatható más architektúrájú gépen). A `web` image mindig ide épül,
# a Postgres/Ollama service-eket ez NEM érinti (azok a docker-compose.yml-ből
# jönnek, image-ként, nem itt buildelve — lásd docker-compose.strong-pc.yml
# 32-bit topológia esetén).
rpi-build:
	docker buildx build --platform $(RPI_PLATFORM) -f docker/api.Dockerfile -t family-os-api:$(RPI_TAG) --load .
	docker buildx build --platform $(RPI_PLATFORM) -f docker/workers.Dockerfile -t family-os-workers:$(RPI_TAG) --load .
	docker buildx build --platform $(RPI_PLATFORM) -f docker/web.Dockerfile -t family-os-web:$(RPI_TAG) --load .

# image-ek exportálása egy tömörített tar-ba, LAN-on belüli átvitelhez
# (scp-vel a Pi-re, majd `docker load -i` — nincs szükség registry-re)
rpi-save: rpi-build
	mkdir -p dist/rpi
	docker save family-os-api:$(RPI_TAG) family-os-workers:$(RPI_TAG) family-os-web:$(RPI_TAG) | gzip > dist/rpi/family-os-images-$(RPI_TAG).tar.gz
	@echo "Kész: dist/rpi/family-os-images-$(RPI_TAG).tar.gz"
	@echo "Másold át a Pi-re, pl.: scp dist/rpi/family-os-images-$(RPI_TAG).tar.gz pi@<pi-ip>:~/"
	@echo "A Pi-n: gunzip -c family-os-images-$(RPI_TAG).tar.gz | docker load"

# Alternatíva rpi-save helyett: közvetlen push egy registrybe (pl. ghcr.io/felhasznalo)
# RPI_REGISTRY beállítása kötelező, előtte `docker login` szükséges.
rpi-push:
	@test -n "$(RPI_REGISTRY)" || (echo "Hiba: add meg a RPI_REGISTRY változót, pl. make rpi-push RPI_REGISTRY=docker.io/felhasznalo/" && exit 1)
	docker buildx build --platform $(RPI_PLATFORM) -f docker/api.Dockerfile -t $(RPI_REGISTRY)family-os-api:$(RPI_TAG) --push .
	docker buildx build --platform $(RPI_PLATFORM) -f docker/workers.Dockerfile -t $(RPI_REGISTRY)family-os-workers:$(RPI_TAG) --push .
	docker buildx build --platform $(RPI_PLATFORM) -f docker/web.Dockerfile -t $(RPI_REGISTRY)family-os-web:$(RPI_TAG) --push .

# A Pi-n futtatandó parancsok (dokumentáció, nem helyi végrehajtásra szánt).
# Előre buildelt image-eket húz (docker-compose.images.yml — IMAGE_PREFIX/IMAGE_TAG,
# pl. a RPI_REGISTRY-vel pusholt saját image-ekhez: IMAGE_PREFIX=$(RPI_REGISTRY)
# IMAGE_TAG=$(RPI_TAG)) + a Pi-specifikus mem_limit/AI-tuning felülbírálást
# (docker-compose.rpi.yml). Ollama SOHA nem fut ebben a compose-stackben — mindig
# natívan, lásd docs/deploy-docker-images.md (B) szcenárió.
#
# A) osztott topológia (postgres egy másik, "erős" gépen fut) — ezért az
# api/workers/web --no-deps-szel indul, hogy a compose NE próbálja meg a
# (Pi-n nem létező) postgres service-t is helyben elindítani:
rpi-up:
	docker compose -f docker-compose.yml -f docker-compose.images.yml -f docker-compose.rpi.yml pull api workers web
	docker compose -f docker-compose.yml -f docker-compose.images.yml -f docker-compose.rpi.yml up -d --no-build --no-deps api workers web

# B) minden-egy-gépen topológia (postgres IS a Pi-n fut; Ollama natívan a Pi OS-én):
rpi-up-all:
	docker compose -f docker-compose.yml -f docker-compose.images.yml -f docker-compose.rpi.yml pull
	docker compose -f docker-compose.yml -f docker-compose.images.yml -f docker-compose.rpi.yml up -d --no-build

rpi-down:
	docker compose -f docker-compose.yml -f docker-compose.images.yml -f docker-compose.rpi.yml down

# A Pi-től külön, "erős" gépen futtatandó (postgres — az Ollama NEM ezzel
# indul, natívan telepítve fut ezen a gépen, lásd a docker-compose.strong-pc.yml
# fejlécét), split topológia esetén — lásd docs/deploy-raspberry-pi.md 5. szakasz:
strong-pc-up:
	docker compose -f docker-compose.yml -f docker-compose.strong-pc.yml up -d --no-deps postgres

strong-pc-down:
	docker compose -f docker-compose.yml -f docker-compose.strong-pc.yml down
