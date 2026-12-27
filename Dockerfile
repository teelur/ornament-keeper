# The build stages output platform-independent files, so they run natively on the
# builder instead of under emulation. Only the final runtime stage targets each platform.
FROM --platform=$BUILDPLATFORM node:24-slim AS client
WORKDIR /client
ENV COREPACK_ENABLE_DOWNLOAD_PROMPT=0
RUN corepack enable
COPY client/package.json client/yarn.lock client/.yarnrc.yml ./
RUN yarn install --immutable
COPY client/ ./
RUN yarn build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS server
WORKDIR /server
COPY server/OrnamentKeeper.Api/OrnamentKeeper.Api.csproj OrnamentKeeper.Api/
RUN dotnet restore OrnamentKeeper.Api
COPY server/OrnamentKeeper.Api/ OrnamentKeeper.Api/
RUN dotnet publish OrnamentKeeper.Api -c Release -o /publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=server /publish ./
COPY --from=client /client/dist ./wwwroot
# A new volume mounted here takes over this owner, so the app can write to it.
RUN mkdir /photos && chown $APP_UID /photos
ENV Photos__Path=/photos
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "OrnamentKeeper.Api.dll"]
