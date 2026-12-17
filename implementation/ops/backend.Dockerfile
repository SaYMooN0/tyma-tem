FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS build
WORKDIR /src
COPY backend/ backend/
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore backend/Platform.slnx --locked-mode --disable-parallel && \
    dotnet build backend/Platform.slnx -c Release --maxcpucount:2 --no-restore && \
    for service in IdentityService TestsCreationService TestsStorageService SessionsService TestTakingService MonitoringService GradingService ResultsService; do \
      project="backend/$service/$service.Application/$service.Application.csproj"; \
      dotnet publish "$project" -c Release --no-build --no-restore -o "/service/$service" || exit $?; \
    done

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /service/ ./
COPY ops/start-service.sh /app/start-service.sh
ARG VCS_REF=local
LABEL org.opencontainers.image.revision=$VCS_REF
USER $APP_UID
ENTRYPOINT ["/bin/sh", "/app/start-service.sh"]
