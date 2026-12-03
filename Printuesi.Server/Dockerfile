
# Node.js tools for the referenced React .esproj
FROM node:24-bookworm-slim AS node


# STAGE 1: Base ASP.NET Core runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base

WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends cups-client \
    && rm -rf /var/lib/apt/lists/*

RUN mkdir -p /app/wwwroot/labels_output \
    && chown -R $APP_UID:$APP_UID /app/wwwroot/labels_output

ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

USER $APP_UID


# STAGE 2: Build ASP.NET Core and referenced projects
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

ARG BUILD_CONFIGURATION=Release

WORKDIR /src

# Copy Node.js and npm from the official Node image
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules

RUN ln -s /usr/local/lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm

# Verify both tools exist
RUN node --version && npm --version

# Copy project files
COPY ["Printuesi.Server/Printuesi.Server.csproj", "Printuesi.Server/"]
COPY ["printuesi.client/printuesi.client.esproj", "printuesi.client/"]

# Restore .NET dependencies
RUN dotnet restore "./Printuesi.Server/Printuesi.Server.csproj"

# Copy all source code
COPY . .

WORKDIR "/src/Printuesi.Server"

# Build application
RUN dotnet build "./Printuesi.Server.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/build \
    --no-restore


# STAGE 3: Publish
FROM build AS publish

ARG BUILD_CONFIGURATION=Release

RUN dotnet publish "./Printuesi.Server.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false


# STAGE 4: Final production image
FROM base AS final

WORKDIR /app

COPY --from=publish /app/publish .

ENTRYPOINT ["dotnet", "Printuesi.Server.dll"]
