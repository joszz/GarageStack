# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
ARG APP_VERSION=0.0.0-local
# Shared build settings (target framework, analyzers) and central package versions. MSBuild
# finds them by walking up from each project folder, so they sit one level above the projects.
COPY ["Directory.Build.props", "Directory.Packages.props", "BannedSymbols.txt", ".editorconfig", "./"]
COPY ["src/GarageStack.Core/GarageStack.Core.csproj", "GarageStack.Core/"]
COPY ["src/GarageStack.Data/GarageStack.Data.csproj", "GarageStack.Data/"]
COPY ["src/GarageStack.Api/GarageStack.Api.csproj", "GarageStack.Api/"]
# The NuGet cache lives in a BuildKit cache mount, so a local rebuild after a package change
# only downloads what changed. sharing=locked makes parallel builds take turns (compose builds
# the API and Worker at once): NuGet keeps its locks in each container's own /tmp, so two
# restores into one shared folder delete each other's files. publish restores again rather than
# rely on the restore layer, because BuildKit can keep that layer after it evicts the mount.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
	dotnet restore "GarageStack.Api/GarageStack.Api.csproj"
COPY src/GarageStack.Core/ GarageStack.Core/
COPY src/GarageStack.Data/ GarageStack.Data/
COPY src/GarageStack.Api/ GarageStack.Api/
WORKDIR /src/GarageStack.Api
# ${APP_VERSION#v} strips a leading "v" (e.g. a tag name), which MinVer rejects
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
	dotnet publish -c Release -o /app /p:MinVerVersionOverride=${APP_VERSION#v}

# Alpine with the "extra" globalization set: full ICU data (the API answers in en, nl, es and
# pt) and tzdata (climate schedules keep their start time in an IANA zone) are built in. About
# 38 MB smaller compressed than the default Ubuntu image, with the same .NET runtime.
FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine-extra AS runtime
WORKDIR /app
# OS_PATCH_DATE busts the layer cache so apk upgrade actually re-runs instead of
# reusing a stale cached layer from before an OS package fix was published.
ARG OS_PATCH_DATE=0
# krb5-libs   -- libgssapi_krb5, which .NET loads for GSSAPI authentication
# setpriv     -- docker-entrypoint.sh drops root with it (part of util-linux on Debian and
#                Ubuntu, a package of its own on Alpine)
# No curl: the healthcheck uses busybox wget.
RUN echo "os patch date: ${OS_PATCH_DATE}" \
	&& apk upgrade --no-cache \
	&& apk add --no-cache krb5-libs setpriv
COPY --from=build /app .
COPY --chmod=755 src/GarageStack.Api/docker-entrypoint.sh /docker-entrypoint.sh
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=15s --retries=5 \
	CMD wget --quiet --tries=1 --spider http://127.0.0.1:8080/health || exit 1
ENTRYPOINT ["/docker-entrypoint.sh"]
