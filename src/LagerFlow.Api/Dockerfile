# Build from the repo root:  docker build -f src/LagerFlow.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# copy project files first so the restore layer is cached between builds
COPY src/LagerFlow.Domain/*.csproj src/LagerFlow.Domain/
COPY src/LagerFlow.Application/*.csproj src/LagerFlow.Application/
COPY src/LagerFlow.Infrastructure/*.csproj src/LagerFlow.Infrastructure/
COPY src/LagerFlow.Api/*.csproj src/LagerFlow.Api/
RUN dotnet restore src/LagerFlow.Api/LagerFlow.Api.csproj

COPY src/ src/
RUN dotnet publish src/LagerFlow.Api/LagerFlow.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# run as the non-root user that ships with the .NET images
USER $APP_UID
ENTRYPOINT ["dotnet", "LagerFlow.Api.dll"]
