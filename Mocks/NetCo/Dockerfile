FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["NetCo/NetCo.csproj", "NetCo/"]
WORKDIR "/src/NetCo"
RUN dotnet restore "NetCo.csproj"

WORKDIR "/src"
COPY . .
WORKDIR "/src/NetCo"
RUN dotnet publish "NetCo.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "NetCo.dll"]