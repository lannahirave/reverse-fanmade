FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
RUN apt-get update && apt-get install --yes --no-install-recommends clang zlib1g-dev && rm -rf /var/lib/apt/lists/*
WORKDIR /source
COPY global.json ./
COPY traffic traffic
COPY backend backend
RUN dotnet publish backend/ReVerse.Capture.csproj --configuration Release --use-current-runtime \
      -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false --output /server \
    && rm -f /server/*.pdb /server/*.dbg \
    && mkdir /data

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled
LABEL org.opencontainers.image.source="https://github.com/lannahirave/reverse-fanmade" \
      org.opencontainers.image.title="ReVerse server"
WORKDIR /server
COPY --from=build /server ./
COPY --from=build --chown=$APP_UID:$APP_UID /data /data
ENV ASPNETCORE_HTTP_PORTS= \
    Server__Enabled=true \
    Server__DataDirectory=/data
USER $APP_UID
VOLUME /data
EXPOSE 6080/tcp 5070/udp
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s CMD ["./ReVerse.Capture", "--health", "6080"]
ENTRYPOINT ["./ReVerse.Capture"]
