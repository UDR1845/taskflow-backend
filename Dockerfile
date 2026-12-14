# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props CodeMetricsConfig.txt .editorconfig ./
COPY src/TaskFlow.Models/TaskFlow.Models.csproj src/TaskFlow.Models/
COPY src/TaskFlow.Access/TaskFlow.Access.csproj src/TaskFlow.Access/
COPY src/TaskFlow.Core/TaskFlow.Core.csproj     src/TaskFlow.Core/
COPY src/TaskFlow.Api/TaskFlow.Api.csproj       src/TaskFlow.Api/
RUN dotnet restore src/TaskFlow.Api/TaskFlow.Api.csproj

COPY src/ src/
RUN dotnet publish src/TaskFlow.Api/TaskFlow.Api.csproj -c Release -o /app --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "TaskFlow.Api.dll"]
