FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore before copying source so NuGet layer stays cached across code changes
COPY ["src/POS.Api/POS.Api.csproj", "src/POS.Api/"]
COPY ["src/POS.Application/POS.Application.csproj", "src/POS.Application/"]
COPY ["src/POS.Domain/POS.Domain.csproj", "src/POS.Domain/"]
COPY ["src/POS.Infrastructure/POS.Infrastructure.csproj", "src/POS.Infrastructure/"]
COPY ["src/POS.Contracts/POS.Contracts.csproj", "src/POS.Contracts/"]
RUN dotnet restore "src/POS.Api/POS.Api.csproj"

# Copy only backend projects and the embedded AI business guide
COPY src/POS.Domain/ src/POS.Domain/
COPY src/POS.Contracts/ src/POS.Contracts/
COPY src/POS.Application/ src/POS.Application/
COPY src/POS.Infrastructure/ src/POS.Infrastructure/
COPY src/POS.Api/ src/POS.Api/
COPY docs/pos_business_logic.md docs/pos_business_logic.md

RUN dotnet publish "src/POS.Api/POS.Api.csproj" -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV TZ=Asia/Ho_Chi_Minh

COPY --from=publish --chown=app:app /app/publish .
USER app

EXPOSE 8080
# Honor Render's injected PORT while defaulting to 8080 for local Docker Compose
ENTRYPOINT ["sh", "-c", "exec dotnet POS.Api.dll --urls http://0.0.0.0:${PORT:-8080}"]
