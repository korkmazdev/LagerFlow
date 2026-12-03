# Build from the repo root:  docker build -f src/LagerFlow.Worker/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# copy project files first so the restore layer is cached between builds
COPY src/LagerFlow.Domain/*.csproj src/LagerFlow.Domain/
COPY src/LagerFlow.Application/*.csproj src/LagerFlow.Application/
COPY src/LagerFlow.Infrastructure/*.csproj src/LagerFlow.Infrastructure/
COPY src/LagerFlow.Worker/*.csproj src/LagerFlow.Worker/
RUN dotnet restore src/LagerFlow.Worker/LagerFlow.Worker.csproj

COPY src/ src/
RUN dotnet publish src/LagerFlow.Worker/LagerFlow.Worker.csproj -c Release -o /app --no-restore

# aspnet (not runtime) because Infrastructure uses ASP.NET Core's PasswordHasher
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# run as the non-root user that ships with the .NET images
USER $APP_UID
ENTRYPOINT ["dotnet", "LagerFlow.Worker.dll"]
