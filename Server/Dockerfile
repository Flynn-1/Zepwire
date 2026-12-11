# F-15: version-pinned base (minor.patch preferred; digest pinning in CI is follow-up).
FROM mcr.microsoft.com/dotnet/aspnet:8.0.28-bookworm-slim

EXPOSE ${ASPNETCORE_HTTP_PORTS}

RUN apt-get -y update && apt-get -y install --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY Server/bin/publish /app

WORKDIR /app

USER $APP_UID

ENTRYPOINT ["dotnet", "Zepwire_Server.dll"]

HEALTHCHECK \
  CMD curl -f http://localhost:${ASPNETCORE_HTTP_PORTS}/api/healthcheck || exit 1