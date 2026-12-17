FROM mcr.microsoft.com/dotnet/sdk:10.0.401@sha256:e70cdb7f80b0348f5cb85f19a8f670fca061f033d57eed12fa003d58b0e06317 AS build
WORKDIR /source
COPY . .
RUN dotnet publish src/Rewards/Navigation.Rewards.Worker/Navigation.Rewards.Worker.csproj -c Release -o /app/publish --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:a84a78a01d38f9fe54058562a507c0fc24f9193625a4d3df124755a985d14d72
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Navigation.Rewards.Worker.dll"]
