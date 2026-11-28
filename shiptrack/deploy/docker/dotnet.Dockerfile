# One multi-stage Dockerfile for every .NET service. Build context = repo's shiptrack/ folder.
#   docker build -f deploy/docker/dotnet.Dockerfile \
#     --build-arg PROJECT=src/Services/Orders/ShipTrack.Orders.Api/ShipTrack.Orders.Api.csproj \
#     --build-arg ASSEMBLY=ShipTrack.Orders.Api -t shiptrack/orders .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
ARG CONFIGURATION=Release
WORKDIR /src

# Restore first (cached layer) using only project files and central build props.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ ./src/
RUN dotnet restore "$PROJECT"
RUN dotnet publish "$PROJECT" -c $CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG ASSEMBLY
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    APP_ASSEMBLY=${ASSEMBLY}.dll
# curl is used by the compose healthcheck.
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
# Run as the non-root user that ships with the .NET images.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet $APP_ASSEMBLY"]
