# --platform=$BUILDPLATFORM: az Angular build kimenete platform-független
# statikus JS/CSS/HTML, így a build-stage futhat a natív (gyorsabb) host-
# architektúrán is, miközben a végső nginx runtime image a valódi
# TARGETPLATFORM-ra készül — lásd docker/api.Dockerfile megjegyzését.
FROM --platform=$BUILDPLATFORM node:22-alpine AS build
WORKDIR /app
COPY frontend/package.json frontend/package-lock.json ./
# --legacy-peer-deps: a package-lock.json-ban van egy @angular/animations
# <-> @angular/common peer-verzió ütközés, amit a helyi fejlesztői
# node_modules toleránsabb (régebbi) npm-mel installálva sosem ütött ki,
# de tiszta konténerbeli telepítésnél (node:22-alpine friss npm-mel) elakad.
# Ez a build-időre szűkített workaround, nem oldja meg a lockfile-t.
RUN npm install --legacy-peer-deps
COPY frontend/ .
RUN npm run build:prod

FROM nginx:1.25-alpine AS runtime
COPY --from=build /app/dist/family-os/browser /usr/share/nginx/html
COPY docker/nginx/family-os.conf /etc/nginx/conf.d/default.conf
# M8.2 (08-android-port-terv-full.md): a letöltő-oldal (index.html) a képbe épül; az üres
# `downloads` named volume ELSŐ indításkor Docker által automatikusan átmásolja ide (lásd
# docker-compose.yml megjegyzése) — az APK/CA a volume-ba `make android-publish`-sal kerül,
# nem image-rebuilddel.
COPY docker/nginx/downloads /usr/share/nginx/html/downloads
EXPOSE 80 443
