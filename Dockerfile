# F-15: version-pinned base (minor.patch preferred; digest pinning in CI is follow-up).
FROM mcr.microsoft.com/dotnet/aspnet:8.0.28-bookworm-slim AS base
WORKDIR /app
EXPOSE 5000
ENV ASPNETCORE_URLS=http://*:5000
ENV ASPNETCORE_ENVIRONMENT=Production

COPY Server/publish /app
RUN mkdir -p /app/AppData /app/wwwroot/Content /app/ZepwireStorage \
    && chown -R $APP_UID:$APP_UID /app/AppData /app/wwwroot/Content /app/ZepwireStorage

USER $APP_UID
ENTRYPOINT ["dotnet", "Zepwire_Server.dll"]
