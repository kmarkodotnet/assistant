# --platform=$BUILDPLATFORM: lásd docker/api.Dockerfile megjegyzését.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY ["src/FamilyOs.Workers/FamilyOs.Workers.csproj", "src/FamilyOs.Workers/"]
COPY ["src/FamilyOs.Application/FamilyOs.Application.csproj", "src/FamilyOs.Application/"]
COPY ["src/FamilyOs.Domain/FamilyOs.Domain.csproj", "src/FamilyOs.Domain/"]
COPY ["src/FamilyOs.Infrastructure/FamilyOs.Infrastructure.csproj", "src/FamilyOs.Infrastructure/"]
COPY ["src/FamilyOs.Infrastructure.Ai/FamilyOs.Infrastructure.Ai.csproj", "src/FamilyOs.Infrastructure.Ai/"]
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
# TARGETARCH -> .NET RID — lásd docker/api.Dockerfile megjegyzését (ugyanaz a hiba itt is
# fennállt: hardcode-olt linux-x64 "exec format error"-t okozott volna arm64/arm Pi-n).
RUN case "$TARGETARCH" in \
      amd64) echo linux-x64 > /tmp/dotnet_rid ;; \
      arm64) echo linux-arm64 > /tmp/dotnet_rid ;; \
      arm)   echo linux-arm > /tmp/dotnet_rid ;; \
      *) echo "Ismeretlen TARGETARCH: $TARGETARCH" >&2; exit 1 ;; \
    esac
RUN --mount=type=cache,id=nuget-workers,sharing=locked,target=/root/.nuget/packages \
    --mount=type=cache,id=dotnet-sdk-workers,sharing=locked,target=/root/.dotnet \
    dotnet restore src/FamilyOs.Workers/FamilyOs.Workers.csproj -r $(cat /tmp/dotnet_rid)
COPY . .
RUN --mount=type=cache,id=nuget-workers,sharing=locked,target=/root/.nuget/packages \
    --mount=type=cache,id=dotnet-sdk-workers,sharing=locked,target=/root/.dotnet \
    dotnet publish src/FamilyOs.Workers/FamilyOs.Workers.csproj \
      -c Release -o /app/publish --no-restore \
      -r $(cat /tmp/dotnet_rid) --no-self-contained \
      -p:DebugType=none -p:DebugSymbols=false \
      /maxcpucount

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# procps: a Helm chart workers-podjának liveness/readiness exec-probe-ja pgrep-et hív
# (deploy/chart/family-os/templates/workers-deployment.yaml); az aspnet alapimage nem tartalmazza.
RUN apt-get update && apt-get install -y --no-install-recommends \
    tesseract-ocr \
    tesseract-ocr-hun \
    tesseract-ocr-eng \
    procps \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FamilyOs.Workers.dll"]
