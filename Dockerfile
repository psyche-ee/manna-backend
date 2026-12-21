FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files and restore as a separate layer for better caching.
COPY manna-backend.slnx ./
COPY manna-backend/manna-backend.csproj ./manna-backend/
COPY manna-backend.Tests/manna-backend.Tests.csproj ./manna-backend.Tests/
RUN dotnet restore manna-backend/manna-backend.csproj

# Copy the rest of the source and publish the API.
COPY . ./
RUN dotnet publish manna-backend/manna-backend.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app/publish .

# Render provides PORT at runtime; the app binds to it when PORT is set.
EXPOSE 8080

ENTRYPOINT ["dotnet", "manna-backend.dll"]