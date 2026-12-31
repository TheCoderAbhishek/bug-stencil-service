# From the ZIP file to GitHub

Use this on the computer where you want to continue the work. The ZIP holds the source, documents, tests and the demo
video. It has no Git history, no build output and no secrets.

## 1. Restore

```powershell
Expand-Archive bug-stencil-service.zip -DestinationPath C:\code
cd C:\code\bug-stencil-service
```

If you also have `bug-stencil-web.zip`, extract it to the same place, so both folders are side by side.

## 2. Configure and run

Follow [setup.md](setup.md). Run the tests once before you publish:

```powershell
dotnet test
```

## 3. Make the first commit

Git writes your name and email address into every commit, and a public repository shows them. GitHub offers a private address
under **Settings → Emails**, such as `12345+name@users.noreply.github.com`.

```powershell
git init -b main
git config user.name "Your Name"
git config user.email "your-private-address@users.noreply.github.com"
git add .
git status
```

Read the list before you commit. It must not contain `.env`, `.pfx`, `.pem`, `.key`, `.localdata`, `bin` or `obj`.
`.gitignore` leaves them out.

```powershell
git commit -m "Add the BugStencil service"
```

## 4. Push

**With the GitHub website:** create a repository named `bug-stencil-service` at <https://github.com/new>. Leave "Add a README",
".gitignore" and "license" off, because the folder already has what it needs. Then, with your account name:

```powershell
git remote add origin https://github.com/YOUR_ACCOUNT/bug-stencil-service.git
git push -u origin main
```

**With the GitHub command line** (`winget install GitHub.cli`), these two commands do the same:

```powershell
gh auth login
gh repo create bug-stencil-service --public --source . --push
```

Use `--private` to keep it to yourself first. You can make it public later.

## 5. After the push

- Open the repository page and check that the README, its links and the video work.
- Under **Settings → Security and quality → Advanced Security**, check that secret scanning and push protection are on.
- There is no licence file. Others can then read the code but have no right to reuse it. Add one if you want to allow it.
- If you ever commit a secret, change that secret. Deleting the file is not enough, because the history keeps it.

## Work on another computer later

```powershell
git clone https://github.com/YOUR_ACCOUNT/bug-stencil-service.git
```

Then follow [setup.md](setup.md) again. Settings, certificates and the local database are not in Git, so each computer makes
its own.
