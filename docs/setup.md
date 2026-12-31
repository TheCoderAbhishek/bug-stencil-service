# Setup on your computer

These steps take a new Windows computer from the ZIP file or a Git clone to a running service. For other systems, see
[Without LocalDB](#without-localdb-macos-linux).

## 1. Install the tools

| Tool | Version | Needed for |
|---|---|---|
| .NET SDK | 10.0.400 or a later 10.0 version | Everything |
| SQL Server Express LocalDB | 2019 or later | The database |
| Docker Desktop | Any current version | Tests, and trying the container |
| Git | Any current version | Version control |
| Node.js | 22.22 or later | Only to build the web app |

```powershell
winget install Microsoft.DotNet.SDK.10
winget install Git.Git
winget install Docker.DockerDesktop
```

LocalDB comes with Visual Studio (workload "Data storage and processing") and with the
[SQL Server Express installer](https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb).
Open a new terminal, then check:

```powershell
dotnet --version
sqllocaldb info
```

## 2. Start the service

Run these in the folder that holds `BugStencil.slnx`:

```powershell
dotnet dev-certs https --trust
dotnet tool restore
dotnet ef database update -p src/BugStencil.Infrastructure -s src/BugStencil.Api
dotnet run --project src/BugStencil.Api
```

| Command | What it does |
|---|---|
| 1 | Makes a local HTTPS certificate. Windows asks you to trust it. Needed once. |
| 2 | Installs the database tool, at the version this repository uses |
| 3 | Creates the database `BugStencil`. Run it again after you get a new migration. |
| 4 | Starts the service |

Open <https://localhost:7180>. You see Scalar, where you can read and try every route. <https://localhost:7180/health> answers
"Healthy".

## 3. Add the web app

The pages that people use are in the separate `bug-stencil-web` repository. Its `docs/setup.md` starts it beside this
service. For that, start the service with the web app's address:

```powershell
$env:App__Origin = "https://localhost:5173"; dotnet run --project src/BugStencil.Api
```

Or serve a finished web build from the service itself, at <https://localhost:7180>. In the web folder run `npm ci` and
`npm run build`. Then, in a new terminal in this folder:

```powershell
$env:ASPNETCORE_WEBROOT = (Resolve-Path ..\bug-stencil-web\dist); dotnet run --project src/BugStencil.Api
```

## Change settings

`src/BugStencil.Api/appsettings.Development.json` has working values for your computer. To use others, set an environment
variable, such as `App__Origin` above, or keep them in user secrets, which stay outside this folder:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "<connection string>" --project src/BugStencil.Api
```

Every setting is listed in the [README](../README.md#settings). `.env.example` is for containers. .NET does not read `.env`
files by itself.

## Without LocalDB (macOS, Linux)

Run SQL Server in Docker, and give the service its address. Choose your own password: at least 8 characters with upper and
lower case letters and a digit.

```powershell
docker run -d --name bugstencil-sql -e ACCEPT_EULA=Y -e "MSSQL_SA_PASSWORD=<password>" -p 127.0.0.1:1433:1433 mcr.microsoft.com/mssql/server:2022-latest
dotnet user-secrets set "ConnectionStrings:Default" "Server=127.0.0.1,1433;Database=BugStencil;User Id=sa;Password=<password>;TrustServerCertificate=true" --project src/BugStencil.Api
```

Then continue with step 2. The service was developed and tested on Windows. On other systems only the container was tried.

## Run the tests

```powershell
dotnet test
```

Docker must be running. The API tests start their own SQL Server in a container and remove it afterwards. The first run
downloads about 1.5 GB.

## If something does not work

| What you see | What to do |
|---|---|
| `A compatible .NET SDK was not found` | Install .NET SDK 10.0.400 or later. `global.json` asks for it. |
| `Cannot open database "BugStencil"` | Run the `dotnet ef database update` command from step 2 |
| `Cannot create file … BugStencil.mdf because it already exists` | LocalDB was reset and forgot the database, but its files are still in your user folder. If you do not need the old data, delete `BugStencil.mdf` and `BugStencil_log.ldf` there and run the command again. |
| `The term 'sqllocaldb' is not recognized` or `error: 52` | LocalDB is not installed. Install it, or use Docker as above. |
| The browser warns about the certificate | Run `dotnet dev-certs https --clean`, then `dotnet dev-certs https --trust` |
| Sign-in works in Scalar but not in the web app | `App__Origin` must be the address in the browser, and it must start with `https://` |
| `address already in use` | Another copy is running on port 7180. Stop it. |
| `The build failed` while running `dotnet ef` | Stop the running service first. It holds the files that the build replaces. |
| Tests fail with a Docker error | Start Docker Desktop and wait until it says it is running |
