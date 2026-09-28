# SignetMail API — večstopenjski build. Zgradi iz korena repozitorija:
#   docker build -f deploy/docker/Dockerfile -t signetmail-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Najprej samo projektne datoteke, da se restore predpomni, dokler se odvisnosti ne spremenijo.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/SignetMail.Core/SignetMail.Core.csproj src/SignetMail.Core/
COPY src/SignetMail.Api/SignetMail.Api.csproj src/SignetMail.Api/
RUN dotnet restore src/SignetMail.Api/SignetMail.Api.csproj

COPY src/SignetMail.Core/ src/SignetMail.Core/
COPY src/SignetMail.Api/ src/SignetMail.Api/
RUN dotnet publish src/SignetMail.Api/SignetMail.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# GSSAPI za Negotiate/Kerberos (prijava Windows agenta). Keytab priklopi in nastavi KRB5_KTNAME.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .

# Privzeto HTTP na 8080 (za TLS glej deploy/docker/docker-compose.yml). Teče kot neprivilegiran uporabnik "app".
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "SignetMail.Api.dll"]
