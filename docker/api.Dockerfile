# --platform=$BUILDPLATFORM: a dotnet SDK natívan tud más RID-re publikálni
# (nincs szükség QEMU-emulációra a build-stage-hez, ami buildx multi-arch
# build-nél jelentősen felgyorsítja a CI-t) — csak a végső runtime image lesz
# TARGETPLATFORM-os. Lásd docs/deploy-docker-images.md.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY ["src/FamilyOs.Api/FamilyOs.Api.csproj", "src/FamilyOs.Api/"]
COPY ["src/FamilyOs.Application/FamilyOs.Application.csproj", "src/FamilyOs.Application/"]
COPY ["src/FamilyOs.Domain/FamilyOs.Domain.csproj", "src/FamilyOs.Domain/"]
COPY ["src/FamilyOs.Infrastructure/FamilyOs.Infrastructure.csproj", "src/FamilyOs.Infrastructure/"]
COPY ["src/FamilyOs.Infrastructure.Ai/FamilyOs.Infrastructure.Ai.csproj", "src/FamilyOs.Infrastructure.Ai/"]
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
# sharing=locked a cache-mountokon: a multi-arch buildnel a harom platform (amd64/arm64/arm/v7)
# PARHUZAMOSAN restore-ol ugyanabba a NuGet-cache-be, es a NuGet temp-fajljai egymast torlik
# ("Could not find file .../rfqesiy4.1ir", v1.0.0-rc.1 release-futas). A locked mod sorosit.
# TARGETARCH -> .NET RID (buildx adja: amd64/arm64/arm+TARGETVARIANT=v7).
# KRITIKUS: enélkül a publikált binárisok mindig linux-x64-re készültek
# volna, függetlenül a cél image architektúrájától ("exec format error"
# arm64/arm Pi-n).
RUN case "$TARGETARCH" in \
      amd64) echo linux-x64 > /tmp/dotnet_rid ;; \
      arm64) echo linux-arm64 > /tmp/dotnet_rid ;; \
      arm)   echo linux-arm > /tmp/dotnet_rid ;; \
      *) echo "Ismeretlen TARGETARCH: $TARGETARCH" >&2; exit 1 ;; \
    esac
RUN --mount=type=cache,id=nuget-api,sharing=locked,target=/root/.nuget/packages \
    --mount=type=cache,id=dotnet-sdk-api,sharing=locked,target=/root/.dotnet \
    dotnet restore src/FamilyOs.Api/FamilyOs.Api.csproj -r $(cat /tmp/dotnet_rid)
COPY . .
RUN --mount=type=cache,id=nuget-api,sharing=locked,target=/root/.nuget/packages \
    --mount=type=cache,id=dotnet-sdk-api,sharing=locked,target=/root/.dotnet \
    dotnet publish src/FamilyOs.Api/FamilyOs.Api.csproj \
      -c Release -o /app/publish --no-restore \
      -r $(cat /tmp/dotnet_rid) --no-self-contained \
      -p:DebugType=none -p:DebugSymbols=false \
      /maxcpucount

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "FamilyOs.Api.dll"]
