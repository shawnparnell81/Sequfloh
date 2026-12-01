# Web app build
FROM node:24-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npx tsc -b && npx vite build --outDir /out/wwwroot --emptyOutDir

# API build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY server/Torqd.Api/Torqd.Api.csproj server/Torqd.Api/
RUN dotnet restore server/Torqd.Api/Torqd.Api.csproj
COPY server/Torqd.Api/ server/Torqd.Api/
RUN dotnet publish server/Torqd.Api/Torqd.Api.csproj -c Release -o /out/app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# fonts for the monthly quality report PDF and charts
RUN apt-get update && apt-get install -y --no-install-recommends fonts-liberation && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=api /out/app ./
COPY --from=web /out/wwwroot ./wwwroot
ENV ASPNETCORE_URLS=http://0.0.0.0:10000
EXPOSE 10000
ENTRYPOINT ["dotnet", "Torqd.Api.dll"]
