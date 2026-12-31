# API guide

Scalar shows every field and lets you send requests: run the service and open <https://localhost:7180/scalar>.
This page explains the rules behind the routes.

## Features

| Feature | How it works |
|---|---|
| Accounts | Register, sign in and sign out. A session lasts eight hours. Five failed sign-ins lock the account for 15 minutes. |
| Projects | Create, rename and list. You only see your own. |
| Reporting link | One private link per project. Creating a new one stops the old one at once. You can also disable it. |
| Client form | Works without an account. Accepts a report and one optional screenshot. |
| Safe retries | Sending the same submission twice gives the same receipt and creates one report. |
| Quality score | Calculated by the server from seven items. A score sent by the client is ignored. |
| Inbox | Filter by project, status and severity, in pages, with a count for each status |
| Status | Open, In progress, Resolved, Closed. Two people cannot overwrite each other's change. |
| Screenshots | Checked, turned upright and saved again without hidden data. Only the project owner can open them. |

## Routes

"Session" means the caller must be signed in.

| Route | Access | Success |
|---|---|---|
| `GET /api/session` | Anyone | 200: `user` or null, and `csrfToken` |
| `POST /api/auth/register` | Guest | 201: account. Does not sign in. |
| `POST /api/auth/login` | Guest | 200: account, and the session cookie |
| `POST /api/auth/logout` | Session | 204 |
| `GET /api/projects` | Session | 200: your projects, newest first |
| `POST /api/projects` | Session | 201: the project, without a link |
| `PATCH /api/projects/{id}` | Session | 200: the renamed project |
| `POST /api/projects/{id}/link` | Session | 200: the full link. It is shown only this once. |
| `DELETE /api/projects/{id}/link` | Session | 204, also when repeated |
| `GET /api/intake/{token}` | Link | 200: the project name only |
| `POST /api/intake/{token}` | Link | 201: `reference` and `score`. A retry returns 200. |
| `GET /api/reports` | Session | 200: `items`, `total`, `page`, `pageSize`, `counts` |
| `GET /api/reports/{id}` | Session | 200: the full report |
| `PATCH /api/reports/{id}/status` | Session | 200: the report with a new `version` |
| `GET /api/reports/{id}/image` | Session | 200: PNG or JPEG |

`GET /health` answers 200 while the process is running. It does not check the database.

## Security token for writes

Every POST, PATCH and DELETE needs the `X-CSRF-TOKEN` header, including the public form.

1. Call `GET /api/session` and keep the cookies.
2. Send the `csrfToken` value in the header.
3. Get a new token after signing in or out. The old one stops working.
4. On a 403 with the code `csrf_invalid`, get a new token and try once more.

Scalar does this for you.

## Sending a report

`POST /api/intake/{token}` takes `multipart/form-data` with two parts:

- `report`: JSON text, required
- `screenshot`: one PNG or JPEG, optional, up to 5 MiB and 12 megapixels

| Report field | Rule |
|---|---|
| `submissionId` | UUID. Keep it for a retry. Use a new one for a new or edited report. |
| `title` | 5 to 120 characters |
| `description` | 5 to 2,000 characters |
| `steps` | 1 to 20 steps of 2 to 300 characters. Blank steps are dropped. |
| `actual` | 5 to 1,500 characters |
| `expected` | Optional, 3 to 1,500 characters |
| `severity` | `Low`, `Medium`, `High`, `Critical` |
| `frequency` | `Unknown`, `Once`, `Sometimes`, `Always` |
| `pageUrl` | Optional. `https://…` or a path such as `/checkout`. Everything after `?` or `#` is removed. |
| `environment` | Optional: `browser`, `platform`, `width`, `height`, `confirmed`. When `confirmed` is true, all four details are needed. |

Text is trimmed before its length is checked.

## Status changes

Send the `version` from the last report response. Allowed moves:

- Open to In progress
- In progress to Resolved
- Resolved to Closed, or back to Open
- Closed back to Open

## Errors

Errors use `application/problem+json`:

```json
{
  "title": "Some answers need attention.",
  "status": 400,
  "code": "validation_failed",
  "traceId": "bc5ba2a6b678d98d3971ef7280e6edef",
  "errors": { "title": ["Title must have 5 to 120 characters."] },
  "errorCodes": { "title": ["length"] }
}
```

Choose the text you show from `code` and `errorCodes`, because those do not change. `traceId` finds the request in
the server log. Field names match the request, such as `environment.width` or `steps[1]`.

| Status | Codes |
|---|---|
| 400 | `validation_failed`, `malformed_request`, `screenshot_unreadable`, `screenshot_dimensions_too_large` |
| 401 | `authentication_required`, `invalid_credentials` |
| 403 | `csrf_invalid`, `forbidden` |
| 404 | `not_found`, `link_unavailable` |
| 405 | `method_not_allowed` |
| 409 | `registration_unavailable`, `already_signed_in`, `stale_version`, `invalid_transition` |
| 413 | `request_too_large`, `screenshot_too_large` |
| 415 | `unsupported_media_type`, `screenshot_type_unsupported` |
| 429 | `rate_limited`, with a `Retry-After` header |
| 500 | `unexpected_error` |
| 503 | `dependency_unavailable`. For a report, retry with the same `submissionId`. |

Field codes: `required`, `length`, `count`, `range`, `not_allowed`, `invalid_format`.

- Someone else's project or report gives 404, so the answer never reveals that it exists.
- `stale_version` and `invalid_transition` also return `currentStatus` and `currentVersion`.
