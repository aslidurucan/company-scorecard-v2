# Build context: repository root (compose.yaml). The root .dockerignore keeps bin/obj/node_modules out.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 MSBUILDDISABLENODEREUSE=1
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY src/backend/ src/backend/
RUN dotnet publish src/backend/Scorecard.Api/Scorecard.Api.csproj -c Release -o /app -nodeReuse:false --disable-build-servers

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ENV TZ=Europe/Istanbul ASPNETCORE_HTTP_PORTS=8080
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
# No curl in this image: the API checks itself (Scorecard.Api --healthcheck).
HEALTHCHECK --interval=5s --timeout=4s --start-period=10s --retries=6 CMD ["dotnet", "Scorecard.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "Scorecard.Api.dll"]
