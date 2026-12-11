FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["AquaCo/AquaCo.csproj", "AquaCo/"]
WORKDIR "/src/AquaCo"
RUN dotnet restore "AquaCo.csproj"

WORKDIR "/src"
COPY . .
WORKDIR "/src/AquaCo"
RUN dotnet publish "AquaCo.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "AquaCo.dll"]