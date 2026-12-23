# Stage 1: Build the React/Vite frontend (outputs to /src/Server/wwwroot)
FROM node:22-alpine AS frontend-build
WORKDIR /src/Zepwire.Web

COPY Zepwire.Web/package.json Zepwire.Web/package-lock.json ./
RUN npm ci

COPY Zepwire.Web/ ./
RUN npm run build

# Stage 2: Restore, overlay built frontend, and publish the .NET 10 backend
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS backend-build
WORKDIR /src

COPY Directory.Build.props global.json ./
COPY Shared/Shared.csproj Shared/
COPY Server/Server.csproj Server/
RUN dotnet restore Server/Server.csproj

COPY Shared/ Shared/
COPY Server/ Server/
RUN rm -rf Server/wwwroot/assets
COPY --from=frontend-build /src/Server/wwwroot/ Server/wwwroot/

# PublishFrontend MSBuild target has ContinueOnError="true" so skipping npm here is safe
RUN dotnet publish Server/Server.csproj -c Release -o /app/publish --no-restore

# Stage 3: Minimal runtime image
# F-15: version-pinned base (minor.patch preferred; digest pinning in CI is follow-up).
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble AS base
WORKDIR /app
EXPOSE 5000
ENV ASPNETCORE_URLS=http://*:5000
ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=backend-build /app/publish /app
RUN mkdir -p /app/AppData /app/wwwroot/Content /app/ZepwireStorage \
    && chown -R $APP_UID:$APP_UID /app/AppData /app/wwwroot/Content /app/ZepwireStorage

USER $APP_UID
ENTRYPOINT ["dotnet", "Zepwire_Server.dll"]
