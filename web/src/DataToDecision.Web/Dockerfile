# Build context: web/src/DataToDecision.Web (see docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY DataToDecision.Web.csproj ./
RUN dotnet restore DataToDecision.Web.csproj
COPY . ./
RUN dotnet publish DataToDecision.Web.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# QuestPDF renders with Skia: it needs fontconfig and at least one font.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish ./
RUN mkdir -p /storage /keys && chown -R app:app /storage /keys
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    Storage__RootPath=/storage \
    DataProtection__KeysPath=/keys \
    UseHttpsRedirection=false
EXPOSE 8080
ENTRYPOINT ["dotnet", "DataToDecision.Web.dll"]
