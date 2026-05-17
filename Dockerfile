# ─── Stage 1: Build React frontend ───────────────────────────────
FROM node:22-alpine AS frontend-build
WORKDIR /app
COPY package.json package-lock.json* ./
RUN npm ci
COPY index.html vite.config.ts tsconfig.json ./
COPY src ./src
RUN npm run build

# ─── Stage 2: Build .NET backend ─────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src
COPY KnowledgeBaseApi/KnowledgeBaseApi.csproj ./KnowledgeBaseApi/
# Restore packages (add Npgsql here if needed)
COPY KnowledgeBaseApi/NuGet.config ./KnowledgeBaseApi/
RUN dotnet restore KnowledgeBaseApi/KnowledgeBaseApi.csproj \
    --configfile KnowledgeBaseApi/NuGet.config \
    || dotnet restore KnowledgeBaseApi/KnowledgeBaseApi.csproj \
       --source https://api.nuget.org/v3/index.json
COPY KnowledgeBaseApi/ ./KnowledgeBaseApi/
RUN dotnet publish KnowledgeBaseApi/KnowledgeBaseApi.csproj \
    -c Release -o /app/publish --no-restore || \
    dotnet publish KnowledgeBaseApi/KnowledgeBaseApi.csproj \
    -c Release -o /app/publish

# ─── Stage 3: Runtime image ──────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend-build /app/publish .
# Copy built React SPA into wwwroot so .NET serves it as static files
COPY --from=frontend-build /app/KnowledgeBaseApi/wwwroot ./wwwroot
EXPOSE 3000
ENV ASPNETCORE_URLS=http://0.0.0.0:3000
ENTRYPOINT ["dotnet", "KnowledgeBaseApi.dll"]
