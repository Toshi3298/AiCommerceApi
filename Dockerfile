FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

WORKDIR /src

COPY ["AiCommerceApi.csproj", "./"]

RUN dotnet restore "AiCommerceApi.csproj"

COPY . .

RUN dotnet publish "AiCommerceApi.csproj" \
    --configuration Release \
    --output /app/publish \
    /p:UseAppHost=false


FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "AiCommerceApi.dll"]