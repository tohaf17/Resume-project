FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY ["Resume Maker.API/ResumeMaker.API.csproj", "Resume Maker.API/"]
COPY ["ResumeMaker.Application/ResumeMaker.Application.csproj", "ResumeMaker.Application/"]
COPY ["ResumeMaker.Domain/ResumeMaker.Domain.csproj", "ResumeMaker.Domain/"]
COPY ["ResumeMaker.Infrastructure/ResumeMaker.Infrastructure.csproj", "ResumeMaker.Infrastructure/"]

RUN dotnet restore "Resume Maker.API/ResumeMaker.API.csproj"

COPY . .
RUN dotnet publish "Resume Maker.API/ResumeMaker.API.csproj" \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

RUN apt-get update \
    && apt-get install -y --no-install-recommends fontconfig fonts-dejavu-core fonts-liberation \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "ResumeMaker.API.dll"]
