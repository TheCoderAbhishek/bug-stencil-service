# BugStencil service

**[Open the live BugStencil app](https://bug-stencil.aridentris.com)**

The backend of BugStencil. A client opens a private link and describes a bug. A developer reads the report and
tracks its status. The service gives each report a quality score from 0 to 100.

It is an ASP.NET Core API on .NET 10 with SQL Server. It has 15 routes under `/api`.

[![Watch the demo video](docs/demo/bugstencil-demo.jpg)](docs/demo/bugstencil-demo.mp4)

| Document | Holds |
|---|---|
| [Product tour](docs/product-tour.md) | Every feature with screenshots, and the [demo video](docs/demo/bugstencil-demo.mp4) |
| [Setup](docs/setup.md) | From a new computer to a running service, and help with problems |
| [API guide](docs/api.md) | Features, routes, error codes and rules |
| [Deployment](docs/deployment.md) | Building the container, database, settings, example for Cloud Run |
| [From the ZIP file to GitHub](docs/github.md) | Restoring this folder on another computer and pushing it |
| [Test report](docs/test-report.md) | What was tested, results and known limits |

The pages people use are in a second repository, `bug-stencil-web`. This one also runs and tests alone.

## Run it on your computer

You need the .NET 10 SDK (10.0.400 or later) and SQL Server LocalDB.

```powershell
dotnet dev-certs https --trust
dotnet tool restore
dotnet ef database update -p src/BugStencil.Infrastructure -s src/BugStencil.Api
dotnet run --project src/BugStencil.Api
```

If a step fails, see [Setup](docs/setup.md). Then open <https://localhost:7180>. In development it opens Scalar, where you can read and try every route.

- Always use HTTPS. The cookies are refused over plain HTTP.
- The service never changes the database when it starts. After you pull a new migration, run the third command again.
- Screenshots are saved in `.localdata/`, which Git ignores.

To use another SQL Server, keep its connection string out of the repository:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "<connection string>" --project src/BugStencil.Api
```

## Run the tests

Docker must be running. The API tests start their own temporary SQL Server.

```powershell
dotnet test
```

## Settings

| Setting | Needed | Meaning |
|---|---|---|
| `ConnectionStrings__Default` | Always | SQL Server connection string |
| `App__Origin` | Always | Public address, such as `https://bugs.example.com`. Reporting links start with it. |
| `Storage__Bucket` | When hosted | Private Google Cloud Storage bucket for screenshots |
| `Storage__LocalPath` | Development only | Folder for screenshots, used in place of a bucket |
| `Keys__CertificatePath` | When hosted | PFX file that encrypts the cookie keys stored in SQL |
| `Keys__CertificatePassword` | If the file has one | Password of that file |
| `Keys__PreviousCertificatePaths__0` | During replacement | Earlier certificate, so existing sessions keep working |
| `ApiDocs__Enabled` | Optional | Shows Scalar and the OpenAPI document. On in development, off elsewhere. |
| `PORT` | Optional | Port to listen on. When it is set, the service listens on all interfaces. |

[`.env.example`](.env.example) shows them with example values, for use with a container. On your computer,
`appsettings.Development.json` has working defaults, and .NET does not read `.env` files.

The service refuses to start when a needed setting is missing or unsafe, and names the setting.
Never commit passwords, certificates or real reports. This repository is meant to be public.

## Structure

| Folder | Holds |
|---|---|
| `src/BugStencil.Domain` | Projects, reports, status rules, scoring. Uses no other library. |
| `src/BugStencil.Application` | One handler for each action, with its validation |
| `src/BugStencil.Infrastructure` | Database, accounts, screenshot storage, image checks |
| `src/BugStencil.Api` | Routes, security, error responses, logging, Scalar |
| `tests` | Five test projects. One of them checks the layer rules above. |
| `contracts/openapi.json` | The API description that the web app is built against |
| `contracts/score-cases.json` | Scoring examples that both the service and the web app must pass |

A test fails when the API no longer matches `contracts/openapi.json`. After an intended change, update the file:

```powershell
$env:UPDATE_CONTRACTS = "1"; dotnet test --project tests/BugStencil.Api.Tests; Remove-Item Env:UPDATE_CONTRACTS
```
