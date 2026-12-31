# Deployment

The service and the web app are deployed together, as one container behind one HTTPS address. This page describes that
container, then an example for Google Cloud Run. Any host that runs containers and ends HTTPS in front of them works.

```mermaid
flowchart LR
  B[Browser] -- HTTPS --> P[Hosting proxy]
  P -- HTTP, port 8080 --> C[One container: web app and API]
  C --> D[(SQL Server)]
  C --> S[(Private bucket: screenshots)]
```

## What you need

| Item | Notes |
|---|---|
| SQL Server 2022 or a compatible service | An empty database |
| Private Google Cloud Storage bucket | No public access. The service is the only reader and writer. |
| Certificate file | Encrypts the cookie keys kept in the database. Step 3 makes one. |
| HTTPS address | Decide it first. Reporting links contain it. |
| Both repositories side by side | `bug-stencil-service` and `bug-stencil-web` |

## 1. Build the web app

In `bug-stencil-web`:

```powershell
npm ci
npm run build
```

## 2. Build the container

In `bug-stencil-service`. The .NET SDK builds the image, so there is no Dockerfile. Docker must be running.

```powershell
dotnet publish src/BugStencil.Api -c Release -t:PublishContainer --os linux --arch x64 -p:WebAppDist=../bug-stencil-web/dist -p:ContainerImageTag=1.0.0
```

This makes the local image `bug-stencil:1.0.0`. It runs as a normal user, not as root, and listens on port 8080. Building
stops with an error when `WebAppDist` is empty. Without `WebAppDist` you get the API alone.

To send the image straight to a registry you are signed in to, add its address:
`-p:ContainerRegistry=<registry host> -p:ContainerRepository=<path>/bug-stencil`.

**Without containers:** the same command without `-t:PublishContainer` and with `-o publish` makes a folder. Run
`dotnet BugStencil.Api.dll` in it on a computer with the ASP.NET Core 10 runtime.

## 3. Make the key certificate

Sign-in cookies are protected by keys kept in the database. This certificate encrypts them, so a copy of the database is not
enough to forge a session.

```powershell
$cert = New-SelfSignedCertificate -Subject "CN=BugStencil keys" -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(3)
Export-PfxCertificate -Cert $cert -FilePath keys.pfx -Password (Read-Host "Password for the file" -AsSecureString)
Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)"
```

Store `keys.pfx` and its password in your secret store, then delete the file. Git ignores `*.pfx`, but it should not stay in
the folder. If the certificate is lost, everyone is signed out and nothing else happens.

To replace it later, set `Keys__CertificatePath` to the new file and `Keys__PreviousCertificatePaths__0` to the old one. Both
files must have the same password, or none. Remove the old one after a few months, once new keys are in use.

## 4. Create the tables

The service never changes the database structure by itself. Do this before the first start, and again when a release brings a
new migration. Choose one way.

Directly, from a computer that can reach the database:

```powershell
dotnet tool restore
dotnet ef database update --configuration Release -p src/BugStencil.Infrastructure -s src/BugStencil.Api --connection "<connection string of an administrator>"
```

Or as a script that a database administrator runs. It is safe to run again:

```powershell
dotnet ef migrations script --idempotent --configuration Release -p src/BugStencil.Infrastructure -s src/BugStencil.Api -o migrate.sql
```

Then give the service its own login. It only needs to read and write rows:

```sql
CREATE LOGIN bugstencil_app WITH PASSWORD = '<password>';
CREATE USER bugstencil_app FOR LOGIN bugstencil_app;  -- run this in the BugStencil database
ALTER ROLE db_datareader ADD MEMBER bugstencil_app;
ALTER ROLE db_datawriter ADD MEMBER bugstencil_app;
```

## 5. Settings

[`.env.example`](../.env.example) shows all of them with example values. The [README](../README.md#settings) explains each.

| Setting | Secret |
|---|---|
| `ConnectionStrings__Default` | Yes |
| `App__Origin` | No |
| `Storage__Bucket` | No |
| `Keys__CertificatePath`, and the file it names | The file is |
| `Keys__CertificatePassword` | Yes |

- Do not set `ASPNETCORE_ENVIRONMENT` to `Development` on a server. The default is `Production`.
- Do not set `Storage__LocalPath`. The service refuses to start with it outside development.
- The service refuses to start when a setting is missing or unsafe, and names the setting in its log.
- The proxy in front must send `X-Forwarded-Proto: https`. Without it, sign-in fails, because the cookies need HTTPS. Never
  let the internet reach the container's port directly.

## 6. Example: Google Cloud Run

The commands were compared with Google's documentation in December 2026, but **not run on Google Cloud**. Replace the names in
capitals. The region is Mumbai.

```powershell
$project = "PROJECT_ID"
$region = "asia-south1"
$image = "$region-docker.pkg.dev/$project/bugstencil/bug-stencil:1.0.0"

gcloud config set project $project
gcloud services enable run.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com storage.googleapis.com

gcloud artifacts repositories create bugstencil --repository-format=docker --location=$region
gcloud auth configure-docker "$region-docker.pkg.dev"
docker tag bug-stencil:1.0.0 $image
docker push $image

gcloud storage buckets create gs://BUCKET_NAME --location=$region --uniform-bucket-level-access --public-access-prevention
gcloud iam service-accounts create bugstencil-run
$account = "bugstencil-run@$project.iam.gserviceaccount.com"
gcloud storage buckets add-iam-policy-binding gs://BUCKET_NAME --member="serviceAccount:$account" --role=roles/storage.objectUser
```

Create three secrets. Save the connection string in `db.txt` and the certificate's password in `password.txt`, **without a line
break at the end**, because it would become part of the value. Delete both files and `keys.pfx` afterwards.

```powershell
$files = @{ "bugstencil-db" = "db.txt"; "bugstencil-keys" = "keys.pfx"; "bugstencil-keys-password" = "password.txt" }
foreach ($name in $files.Keys) {
  gcloud secrets create $name --replication-policy=automatic
  gcloud secrets versions add $name --data-file=$($files[$name])
}
```

Then allow the service to read them, and deploy:

```powershell
foreach ($name in "bugstencil-db", "bugstencil-keys", "bugstencil-keys-password") {
  gcloud secrets add-iam-policy-binding $name --member="serviceAccount:$account" --role=roles/secretmanager.secretAccessor
}

gcloud run deploy bugstencil --image=$image --region=$region --service-account=$account --allow-unauthenticated `
  --network=NETWORK --subnet=SUBNET --vpc-egress=private-ranges-only --max-instances=2 `
  --set-env-vars="App__Origin=https://YOUR_ADDRESS,Storage__Bucket=BUCKET_NAME,Keys__CertificatePath=/secrets/keys.pfx" `
  --set-secrets="ConnectionStrings__Default=bugstencil-db:latest,Keys__CertificatePassword=bugstencil-keys-password:latest,/secrets/keys.pfx=bugstencil-keys:latest"
```

- `--allow-unauthenticated` is right here: clients have no Google account, and the app checks access itself.
- `--network` and `--subnet` reach a Cloud SQL for SQL Server instance over its private address. See
  [Google's guide](https://docs.cloud.google.com/sql/docs/sqlserver/connect-run). If the connection fails because the server's
  certificate is not trusted, add `TrustServerCertificate=true` to the connection string. Do that only on a private network.
- If you use the address that Cloud Run gives you, deploy once, read the address, then set `App__Origin` to it and deploy again.
- The limit of 10 reports a minute for each link is counted by each running copy. That is why the example allows only two.
- Cloud SQL costs money all the time it runs. Check the price first, and set a budget alert.

## 7. Check the result

1. `https://YOUR_ADDRESS/health` answers "Healthy". This shows that the process runs. It does not check the database.
2. Register, sign in, create a project and a link.
3. Open the link in a private window and send a report **with a screenshot**. This is the first real test of the bucket.
4. Open the report and check that the screenshot shows.
5. Disable the link and check that it stops working.

## Updates and going back

- **Update:** back up the database, apply new migrations, then deploy the new image.
- **Go back:** deploy the earlier image. Migrations are not undone, so read a migration before you apply it.
- **Logs:** one JSON object for each line, on standard output. The `traceId` in an error message finds its lines. Link
  addresses and report texts are never logged.
- **Backups:** back up the database and the bucket together. A report without its image file shows "could not be loaded".

## Before open public use

Read "Known limits" in the [test report](test-report.md). The most important ones: only sending reports has a rate limit, there
is no password reset, and the real bucket has not been tested.
