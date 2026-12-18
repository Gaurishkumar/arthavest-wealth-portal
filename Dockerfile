# One image: React pages + API. Build from the repository root:  docker build -t arthavest .

FROM node:22-alpine AS web
WORKDIR /repo/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build -- --outDir /repo/wwwroot

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY Directory.Build.props ./
COPY src/ src/
COPY --from=web /repo/wwwroot src/WealthPortal.Api/wwwroot
RUN dotnet publish src/WealthPortal.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# The base image ships a non-root user. App_Data is the only folder it may write to (local documents and mail).
RUN mkdir -p App_Data && chown $APP_UID App_Data
USER $APP_UID
ENTRYPOINT ["dotnet", "WealthPortal.Api.dll"]
