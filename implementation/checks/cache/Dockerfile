FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS build
WORKDIR /src
COPY *.csproj *.cs ./
RUN dotnet publish -c Release -o /probe
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1
WORKDIR /probe
COPY --from=build /probe ./
USER $APP_UID
ENTRYPOINT ["dotnet", "CacheProbe.dll"]
