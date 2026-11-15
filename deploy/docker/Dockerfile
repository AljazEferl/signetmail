# SignetMail API — večstopenjski build. Zgradi iz korena repozitorija:
#   docker build -f deploy/docker/Dockerfile -t signetmail-api .

# Spletni portal (React) → src/SignetMail.Api/wwwroot/portal
FROM node:22-alpine AS portal
WORKDIR /src/src/signetmail-portal
COPY src/signetmail-portal/package.json src/signetmail-portal/package-lock.json ./
RUN npm ci
COPY src/signetmail-portal/ ./
RUN npm run build

# Outlook add-in → src/SignetMail.Api/wwwroot/addin (manifest in config.json sestavi API ob zahtevi)
FROM node:22-alpine AS addin
WORKDIR /src/src/signetmail-addin
COPY src/signetmail-addin/package.json src/signetmail-addin/package-lock.json ./
RUN npm ci
COPY src/signetmail-addin/ ./
RUN npm run build:hosted

# Dokumentacija (Markdown → statični HTML) → src/SignetMail.Api/wwwroot/docs
FROM node:22-alpine AS docs
WORKDIR /src/docs
COPY docs/package.json docs/package-lock.json ./
RUN npm ci
COPY docs/ ./
COPY src/signetmail-portal/public/favicon.svg /src/src/signetmail-portal/public/favicon.svg
RUN node build.mjs /src/src/SignetMail.Api/wwwroot/docs

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Najprej samo projektne datoteke, da se restore predpomni, dokler se odvisnosti ne spremenijo.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/SignetMail.Core/SignetMail.Core.csproj src/SignetMail.Core/
COPY src/SignetMail.Api/SignetMail.Api.csproj src/SignetMail.Api/
RUN dotnet restore src/SignetMail.Api/SignetMail.Api.csproj

COPY src/SignetMail.Core/ src/SignetMail.Core/
COPY src/SignetMail.Api/ src/SignetMail.Api/
COPY --from=portal /src/src/SignetMail.Api/wwwroot/portal src/SignetMail.Api/wwwroot/portal
COPY --from=addin /src/src/SignetMail.Api/wwwroot/addin src/SignetMail.Api/wwwroot/addin
COPY --from=docs /src/src/SignetMail.Api/wwwroot/docs src/SignetMail.Api/wwwroot/docs
RUN dotnet publish src/SignetMail.Api/SignetMail.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# GSSAPI za Negotiate/Kerberos (prijava Windows agenta). Keytab priklopi in nastavi KRB5_KTNAME.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

LABEL org.opencontainers.image.title="SignetMail" \
      org.opencontainers.image.vendor="SignetMail" \
      org.opencontainers.image.licenses="LicenseRef-SignetMail-EULA" \
      org.opencontainers.image.documentation="https://app.signetmail.si/docs/licensing.html" \
      org.opencontainers.image.description="SignetMail: free for up to 50 active users. By using it you accept the licence terms (EULA)."

WORKDIR /app
COPY --from=build /app .

# Predstavitvena stran (signetmail.si) in skripta za posodobitev: na strežniku ponudnika ju update.sh prekopira iz slike,
# zato za posodobitev strani ni treba ničesar prenašati z drugega računalnika (glej SIGNETMAIL_LANDING v update.sh).
COPY deploy/cloud/site /opt/signetmail/landing
COPY deploy/cloud/update.sh /opt/signetmail/deploy/update.sh
COPY deploy/cloud/backup.sh /opt/signetmail/deploy/backup.sh
COPY deploy/cloud/gtest/setup.sh /opt/signetmail/deploy/gtest-setup.sh
# Skripte in predlogi za ločene instance pilotov; update.sh jih na strežniku ponudnika osveži iz slike.
COPY deploy/cloud/new-pilot.sh deploy/cloud/remove-pilot.sh deploy/cloud/update-pilots.sh deploy/cloud/pilot-requests.sh /opt/signetmail/deploy/
COPY deploy/cloud/pilots /opt/signetmail/deploy/pilots
COPY deploy/cloud/caddy-sites /opt/signetmail/deploy/caddy-sites

# SQLite baza portala (privzeto data/signetmail.db): mapa mora biti zapisljiva za uporabnika "app".
# V produkciji jo priklopi kot volume ali uporabi PostgreSQL (SignetMail__Database__Provider=Postgres).
RUN mkdir -p /app/data && chown "$APP_UID" /app/data
VOLUME /app/data

# Privzeto HTTP na 8080 (za TLS glej deploy/docker/docker-compose.yml). Teče kot neprivilegiran uporabnik "app".
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "SignetMail.Api.dll"]
