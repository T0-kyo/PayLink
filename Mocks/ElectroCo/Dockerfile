FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Hardcode the exact project name
COPY ["ElectroCo/ElectroCo.csproj", "ElectroCo/"]
WORKDIR "/src/ElectroCo"
RUN dotnet restore "ElectroCo.csproj"

WORKDIR "/src"
COPY . .
WORKDIR "/src/ElectroCo"
RUN dotnet publish "ElectroCo.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "ElectroCo.dll"]