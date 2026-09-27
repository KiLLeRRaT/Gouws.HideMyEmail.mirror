# syntax=docker/dockerfile:1

# ---- 1. Build the SPA ---------------------------------------------------------------------------
# Pinned to the dev machine's Node/npm (24.21.0 / npm 11.19.0) that writes package-lock.json;
# bump together with .nvmrc, ClientApp/package.json "engines" and regenerate the lock.
FROM node:24.21.0 AS spa
WORKDIR /src/ClientApp
COPY src/Gouws.HideMyEmail.Web/ClientApp/package.json \
	src/Gouws.HideMyEmail.Web/ClientApp/package-lock.json ./
RUN npm ci
COPY src/Gouws.HideMyEmail.Web/ClientApp/ ./
RUN npm run build

# ---- 2. Publish the API -------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG GITVERSION_SEMVER=0.0.0
ARG GITVERSION_INFORMATIONALVERSION=0.0.0
WORKDIR /src
COPY src/Directory.Build.props src/
COPY src/Gouws.HideMyEmail.Web/Gouws.HideMyEmail.Web.csproj src/Gouws.HideMyEmail.Web/
# .git is not in the build context, so GitVersion is off; the version comes from the build args.
RUN dotnet restore src/Gouws.HideMyEmail.Web/Gouws.HideMyEmail.Web.csproj \
	-p:DisableGitVersionTask=true
COPY src/Gouws.HideMyEmail.Web/ src/Gouws.HideMyEmail.Web/
RUN dotnet publish src/Gouws.HideMyEmail.Web/Gouws.HideMyEmail.Web.csproj \
	--configuration Release --no-restore --output /app/publish -p:UseAppHost=false \
	/p:DisableGitVersionTask=true /p:Version=${GITVERSION_SEMVER} \
	/p:InformationalVersion=${GITVERSION_INFORMATIONALVERSION}

# ---- 3. Runtime ---------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
	ASPNETCORE_HTTP_PORTS=8088

# /data holds the SQLite DB and the Data Protection key ring; owned by the non-root app user.
RUN mkdir -p /data/keys && chown -R "$APP_UID" /data

COPY --from=build /app/publish ./
# SpaStaticFiles RootPath is ClientApp/dist relative to the content root (/app).
COPY --from=spa /src/ClientApp/dist ./ClientApp/dist

USER $APP_UID
EXPOSE 8088
VOLUME /data

# The aspnet image has no curl/wget; the app has a built-in probe mode.
HEALTHCHECK --interval=30s --timeout=10s --start-period=30s --retries=3 \
	CMD ["dotnet", "Gouws.HideMyEmail.Web.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "Gouws.HideMyEmail.Web.dll"]
