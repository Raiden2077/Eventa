FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Eventa.Api/Eventa.Api.csproj src/Eventa.Api/
RUN dotnet restore src/Eventa.Api/Eventa.Api.csproj

COPY src/Eventa.Api/ src/Eventa.Api/
RUN dotnet publish src/Eventa.Api/Eventa.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production
ENV EVENTA_DATA_DIR=/app/data
ENV PORT=8080

RUN mkdir -p /app/data
COPY --from=build /app/publish .

EXPOSE 8080
ENTRYPOINT ["dotnet", "Eventa.Api.dll"]
