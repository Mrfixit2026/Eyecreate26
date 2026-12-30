FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY OTW.Api/OTW.Api.csproj OTW.Api/
RUN dotnet restore OTW.Api/OTW.Api.csproj
COPY OTW.Api/ OTW.Api/
RUN dotnet publish OTW.Api/OTW.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "OTW.Api.dll"]
