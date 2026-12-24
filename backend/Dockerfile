# Built from the backend folder: docker build -f backend/Dockerfile backend
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY SnapPick.COMMON/SnapPick.COMMON.csproj SnapPick.COMMON/
COPY SnapPick.DAL/SnapPick.DAL.csproj SnapPick.DAL/
COPY SnapPick.BLL/SnapPick.BLL.csproj SnapPick.BLL/
COPY SnapPick.API/SnapPick.API.csproj SnapPick.API/
RUN dotnet restore SnapPick.API/SnapPick.API.csproj
COPY . .
RUN dotnet publish SnapPick.API/SnapPick.API.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /app/logs && chown $APP_UID /app/logs
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SnapPick.API.dll"]
