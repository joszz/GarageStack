# syntax=docker/dockerfile:1
# Only dist/ leaves this stage, so its OS packages never ship and are not upgraded here. The
# runtime stage below upgrades its own.
FROM node:26-alpine AS build
WORKDIR /app
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
# No version here: npm installs the one in package.json's packageManager field, so the pnpm
# version is pinned in one place for local installs, CI and every image. Node 25+ images no
# longer bundle corepack. The pnpm package's install script links the native binary for this
# platform (musl), so npm's allowScripts policy has to let it run, and `pnpm --version` prints
# the version the build runs.
# The pnpm version is read from package.json, which hadolint cannot see.
# hadolint ignore=DL3016
RUN --mount=type=cache,id=pnpm-store,target=/pnpm/store \
    npm install --global --no-fund --no-audit --allow-scripts=pnpm "$(node -p "require('./package.json').packageManager.split('+')[0]")" \
    && pnpm --version \
    && pnpm config set store-dir /pnpm/store \
    && pnpm config set minimum-release-age 0 \
    && pnpm install --frozen-lockfile --ignore-scripts
COPY . .
# Declared after install so a new version, or a demo build, does not bust the dependency layer
# cache: the demo stack in CI reuses the published image's install layer.
ARG APP_VERSION=0.0.0-local
ENV VITE_APP_VERSION=$APP_VERSION
ARG VITE_DEMO_MODE=false
ENV VITE_DEMO_MODE=$VITE_DEMO_MODE
# Vector basemap styles. Empty means the public OpenFreeMap styles; point these at your own tile
# server to keep map requests off a third party, and add that host to the Content-Security-Policy
# in nginx-security-headers.conf or the browser will block it.
ARG MAP_STYLE_DARK=
ARG MAP_STYLE_LIGHT=
ARG MAP_STYLE_COLORFUL=
ENV VITE_MAP_STYLE_DARK=$MAP_STYLE_DARK
ENV VITE_MAP_STYLE_LIGHT=$MAP_STYLE_LIGHT
ENV VITE_MAP_STYLE_COLORFUL=$MAP_STYLE_COLORFUL
RUN pnpm run build

# The slim variant is the same nginx build without the optional dynamic modules (njs, XSLT, GeoIP,
# image filter, ACME) and the libraries they pull in. nginx.conf loads none of them.
FROM nginx:1.31-alpine-slim AS runtime
ARG OS_PATCH_DATE=0
RUN echo "os patch date: ${OS_PATCH_DATE}" && apk upgrade --no-cache
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY nginx-base-headers.conf /etc/nginx/snippets/garagestack-base-headers.conf
COPY nginx-security-headers.conf /etc/nginx/snippets/garagestack-security-headers.conf
COPY nginx-app.conf /etc/nginx/snippets/garagestack-app.conf
# Where a folder with extra colour themes can be mounted.
RUN mkdir -p /usr/share/garagestack/themes
EXPOSE 80
HEALTHCHECK --interval=10s --timeout=5s --start-period=5s --retries=5 \
	CMD wget --quiet --tries=1 --spider http://127.0.0.1/ || exit 1
