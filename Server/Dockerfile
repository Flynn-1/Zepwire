FROM mcr.microsoft.com/dotnet/aspnet:8.0

EXPOSE ${ASPNETCORE_HTTP_PORTS}

RUN apt-get -y update && apt-get -y install --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY Server/bin/publish /app

WORKDIR /app

USER $APP_UID

ENTRYPOINT ["dotnet", "Zepwire_Server.dll"]

HEALTHCHECK \
  CMD curl -f http://localhost:${ASPNETCORE_HTTP_PORTS}/api/healthcheck || exit 1