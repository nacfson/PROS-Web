FROM node:22-alpine AS client-build
WORKDIR /src/client
COPY client/package*.json ./
RUN npm ci
COPY client/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server-build
WORKDIR /src
COPY PROS.slnx ./
COPY data/maps/maps.json ./data/maps/maps.json
COPY server/ ./server/
COPY --from=client-build /src/server/wwwroot ./server/wwwroot
RUN dotnet publish server/Pros.Server.csproj -c Release -o /app/publish --no-restore || \
    dotnet publish server/Pros.Server.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=server-build /app/publish ./
ENV PORT=5000
EXPOSE 5000
ENTRYPOINT ["dotnet", "Pros.Server.dll"]
