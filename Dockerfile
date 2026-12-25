# One file for all eight services. Build from the repository root:
#   docker build --build-arg SERVICE=Booking -t parkease-booking:1.4.0 .
# SERVICE is Gateway, Auth, ParkingLot, Spot, Vehicle, Booking, Payment or Notification.

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG SERVICE
WORKDIR /repo
COPY protos protos
COPY src src
RUN test -n "$SERVICE" || (echo "Pass --build-arg SERVICE=<name>" && exit 1)
RUN dotnet publish "src/Services/ParkEase.$SERVICE/ParkEase.$SERVICE.API/ParkEase.$SERVICE.API.csproj" \
      -c Release -o /app -p:UseAppHost=false \
 && printf '#!/bin/sh\nexec dotnet "ParkEase.%s.API.dll" "$@"\n' "$SERVICE" > /app/start \
 && chmod +x /app/start

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
# Logs go to the console as JSON, so the container needs no writable folder.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Endpoints__Host=* \
    Endpoints__RestPort=8080 \
    Endpoints__GrpcPort=8081
EXPOSE 8080 8081
USER $APP_UID
# "docker run <image> --migrate" applies the database migrations and stops.
ENTRYPOINT ["./start"]
