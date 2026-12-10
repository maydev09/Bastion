# One image with the backend and the frontend (ADR 0011).

# osmium reads the OpenStreetMap extract (housing surroundings). Pinned here once: production runs this stage's
# osmium, and scripts/osmium.sh runs the same stage on developer machines and in CI, so every place has one version.
# First in the file: the legacy builder builds every stage up to its target.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble AS osmium
ARG OSMIUM_VERSION=1.16.0
RUN apt-get update && apt-get install --yes --no-install-recommends "osmium-tool=${OSMIUM_VERSION}-*" \
    && rm -rf /var/lib/apt/lists/*

FROM node:24.22.3-trixie-slim AS web
WORKDIR /src
COPY package.json package-lock.json .npmrc ./
RUN npm ci
COPY tsconfig.json vite.config.ts ./
COPY src/Web src/Web
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS backend
WORKDIR /src
COPY . .
COPY --from=web /src/src/Host/Bastion.Host/wwwroot src/Host/Bastion.Host/wwwroot
# The commit the image is built from, its date on master, its pull request and the repository: the version
# the UI shows. CI passes them; .git is not copied into the image.
ARG SOURCE_REVISION=""
ARG SOURCE_REVISION_DATE=""
ARG PULL_REQUEST_NUMBER=""
ARG REPOSITORY_URL=""
# The OpenAPI document is generated and checked in CI, not needed here.
RUN dotnet publish src/Host/Bastion.Host --configuration Release --runtime linux-x64 --self-contained false \
    -p:OpenApiGenerateDocuments=false -p:SourceRevisionId="$SOURCE_REVISION" -p:SourceRevisionDate="$SOURCE_REVISION_DATE" \
    -p:PullRequestNumber="$PULL_REQUEST_NUMBER" -p:RepositoryUrl="$REPOSITORY_URL" --output /app \
    && mv /app/.playwright /playwright

FROM osmium
# iproute2: the VPN check runs `ip route get` (ADR 0019).
RUN apt-get update && apt-get install --yes --no-install-recommends iproute2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
# Firefox is started once to read its User-Agent. It depends only on the Playwright version, so it
# is installed before the app is copied: a code change then reuses the cached Firefox layer
# (hundreds of MB) instead of building, pushing and pulling it again.
# The NuGet package makes Playwright's node executable only for its owner (root), but the app runs as `app`.
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
COPY --from=backend /playwright .playwright
RUN chmod 0755 .playwright/node/linux-x64/node \
    && .playwright/node/linux-x64/node .playwright/package/cli.js install --with-deps firefox \
    && rm -rf /var/lib/apt/lists/*
COPY --from=backend /app .
RUN mkdir /data && chown app:app /data
USER app
VOLUME /data
# The default port of the .NET image (ASPNETCORE_HTTP_PORTS).
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bastion.Host.dll"]
