# One Dockerfile for every .NET service (v0). The Fine Service is ONE image for E1, E2 and E3: the strategy is
# chosen at deploy time by the STRATEGY environment variable (ADR 0006), never at build time.
#   docker build --build-arg PROJECT=src/FineService/Fines.Api/Fines.Api.csproj --build-arg ASSEMBLY=Fines.Api .
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
COPY . .
ARG PROJECT
RUN dotnet restore "$PROJECT" --locked-mode \
 && dotnet publish "$PROJECT" -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS runtime
WORKDIR /app
COPY --from=build /app .
ARG ASSEMBLY
ENV APP_ASSEMBLY=${ASSEMBLY}.dll
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_ASSEMBLY\""]
