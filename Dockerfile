# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/CampusConnect.Api/CampusConnect.Api.csproj backend/CampusConnect.Api/
RUN dotnet restore backend/CampusConnect.Api/CampusConnect.Api.csproj

COPY backend/CampusConnect.Api/ backend/CampusConnect.Api/
RUN dotnet publish backend/CampusConnect.Api/CampusConnect.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .
COPY index.html ./index.html
COPY pages ./pages
COPY css ./css
COPY js ./js
COPY assets ./assets
RUN mkdir -p /data /app/App_Data && chmod 777 /data /app/App_Data

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=8080
ENV CAMPUS_ALLOW_DEMO_SESSION=true
ENV CAMPUS_TRUST_PROXY=true

EXPOSE 8080

ENTRYPOINT ["dotnet", "CampusConnect.Api.dll"]
