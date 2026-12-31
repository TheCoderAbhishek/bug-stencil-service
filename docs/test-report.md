# Test report

Date: 31 December 2026. Computer: Windows 11, .NET SDK 10.0.405, SQL Server 2022 in Docker.

## Automated tests

254 tests, all passing. `dotnet test` takes about 25 seconds.

| Project | Tests | Covers |
|---|---|---|
| Domain | 68 | Scores, band edges, status moves, page addresses, link tokens |
| Application | 68 | Every length and range limit, optional answers, filters |
| Infrastructure | 27 | Image checks, all eight photo orientations, hidden data removal, both screenshot stores |
| Architecture | 7 | Layer rules, and that every route states who may call it |
| API | 84 | The whole service against a real SQL Server with the real migration |

The API tests include these cases:

- Another developer gets 404 for every project, report, image and status change.
- A replaced or disabled link stops working for both opening and sending.
- Eight simultaneous copies of one submission create one report and one image.
- A database failure after the upload removes the image, and a retry then works.
- When the database saves a report but its reply is lost, the image is kept and the retry returns the receipt.
- Eight simultaneous status changes save once. The other seven get 409.
- Link tokens and report text never appear in the logs.
- A session ends after eight hours, even when it is in use.

Also checked: no build warnings, no formatting differences, and no known vulnerable packages.

## Checked by hand in Scalar

All 15 routes were called from the Scalar page in a browser, against LocalDB.

| Check | Result |
|---|---|
| Register, register again, sign in, sign out, sign out again | 201, 409, 200, 204, 401 |
| Create, rename and list projects | 201, 200, 200 |
| Create, open and disable a link, then use it again | 200, 200, 204, 404 |
| Send a report, then send it again | 201, 200 with the same receipt |
| Send PNG and JPEG screenshots | 201 and 201 |
| Send HTML named `.png`, a file over 5 MiB, a request over 6 MiB | 415, 413, 413 |
| Send invalid answers | 400 with six named fields |
| List reports, open one, view its screenshot | 200, 200, 200 with the image shown |
| Change status with an old version, then the current one | 409, 200 |
| Wrong security token, unknown route, wrong method | 403, 404, 405 |

The image files and the last row were sent by script from the Scalar page, not through its form.

## Checked in a container

The image was built as [deployment.md](deployment.md) describes, with the web app inside. It ran in production mode beside
SQL Server 2022 in Docker, behind a small HTTPS proxy.

| Check | Result |
|---|---|
| Start without settings | Refuses, and names the missing setting |
| User inside the container | Not root |
| Tables created by command and by script | Both work |
| Database login that can only read and write rows | Enough for everything below |
| Cookie keys in the database | Encrypted with the certificate |
| Register, sign in, project, link, report, status change, disable link | All work |
| Inbox page in Chrome | Shows the report, no errors in the console |
| Report with a screenshot, without access to a bucket | 503 `dependency_unavailable`, as intended. No report is saved. |

## Bugs found and fixed

1. A wrong content type on the form route gave 404. It now gives 415.
2. The web page address `/r/{token}` was missing its "do not store" header, so a browser could have kept it.
3. Log lines could go to the wrong application when several ran in one process.
4. After an unclear database save, the image check looked for any copy of the submission. It now looks for the exact image.
5. The logging package brought in a version of `System.Text.Json` with known vulnerabilities. It was replaced.
6. Scalar offered buttons that send the API description to outside services. They are turned off.

## Known limits

- **Google Cloud Storage was not tested for real.** Its code ran against a stand-in. Test it with a real bucket before release.
- **No password reset or email check.** Both are outside the approved scope.
- **Only sending a report has a rate limit.** It allows 10 requests a minute for each link, counted separately by each
  running copy of the service. Registering, signing in and opening links have none, so add shared limits before open public use.
- **Failed sign-ins can lock someone out.** Anyone who knows an email address can trigger the 15-minute lock.
- **Register reveals whether an email is used**, because it must refuse duplicates.
- **A failed image removal needs a person.** The log then says "may be left without a report".
- **No load test was done.**
- `/health` does not check the database or storage.
