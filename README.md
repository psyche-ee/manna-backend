# ManNa backend

ASP.NET Core 10 API with EF Core and PostgreSQL. Access control is project-based; there are no global
account roles.

## Run

```powershell
dotnet restore
dotnet ef database update --project manna-backend
dotnet run --project manna-backend
```

The HTTP profile listens on `http://localhost:5196`.

Tests:

```powershell
dotnet test manna-backend.slnx
```

## Configuration

| Key | Purpose |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | PostgreSQL connection |
| `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience` | JWT validation and issuance |
| `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | Google OAuth credentials; Google sign-in stays disabled until both are set |
| `App:FrontendBaseUrl` | Base URL used to build account activation and invitation links |
| `Invitations:ExpiresDays` | Invitation lifetime, default `7` |
| `AccountActivation:ExpiresHours` | Password activation link lifetime, default `24` |
| `AccountActivation:ResendCooldownSeconds` | Minimum seconds between activation resend emails, default `60` |
| `PasswordReset:ExpiresHours` | Password reset link lifetime, default `1` |
| `PasswordReset:ResendCooldownSeconds` | Minimum seconds between password reset emails, default `60` |
| `Email:Provider` | `Mailjet` sends real email; leave empty to use the development outbox |
| `Email:FromEmail`, `Email:FromName` | Sender identity; the address must be a verified Mailjet sender |
| `Email:Mailjet:ApiKey`, `Email:Mailjet:SecretKey` | Mailjet API credentials |
| `Email:OutboxPath` | Development email outbox directory, relative to the content root by default |

`appsettings.Development.json` holds local development values and is not committed. Copy the example
once per machine and fill in your own credentials:

```powershell
Copy-Item manna-backend\appsettings.Development.example.json manna-backend\appsettings.Development.json
```

Use environment variables such as `ConnectionStrings__DefaultConnection` and `Jwt__Key` for deployed
environments.

## Account activation

Password registration is a two-step flow:

1. `POST /api/auth/register` creates an inactive user, stores a SHA-256 hash of a single-use activation
   token, and sends the raw token only inside the activation link.
2. The link opens `App:FrontendBaseUrl/activate?token=...`; `POST /api/auth/activate` consumes the token,
   activates the user, and returns the normal application JWT.

Tokens expire after `AccountActivation:ExpiresHours` and cannot be reused. Password login returns `403`
until activation, and `POST /api/auth/resend-activation` replaces the token and sends a new message. The
resend response is generic to avoid account discovery and is throttled by
`AccountActivation:ResendCooldownSeconds`. A verified Google email activates an existing inactive
password account.

`returnUrl` is optional on registration and resend requests. It is included in the activation link and
restricted to app-relative paths, which preserves an invitation flow across activation.

## Password changes and reset

| Endpoint | Purpose |
| --- | --- |
| `POST /api/auth/change-password` | Authenticated; verifies the current password, stores a new PBKDF2 hash, and sends a confirmation email |
| `POST /api/auth/forgot-password` | Anonymous; sends a single-use reset link and always returns a generic message |
| `POST /api/auth/reset-password` | Anonymous; consumes the reset token, updates the password, and sends a confirmation email |

`change-password` also works for accounts created through Google, which have no stored password: the
`currentPassword` field is optional and the request sets the first password. Any pending reset token is
cleared when a password changes.

Reset tokens are random, stored as SHA-256 hashes, expire after `PasswordReset:ExpiresHours` (default
`1`), and are consumed on first use. Requesting a new link replaces the previous token. The request
response never reveals whether an address has an account, and repeated requests are throttled by
`PasswordReset:ResendCooldownSeconds`. The reset link opens
`App:FrontendBaseUrl/reset-password?token=...`, and the confirmation email links back to the forgot
password page if the change was not made by the account owner.

## Google sign-in

Google OAuth is optional and stays disabled until both credentials are present:

```json
"Authentication": {
  "Google": {
    "ClientId": "",
    "ClientSecret": ""
  }
}
```

In deployed environments use `Authentication__Google__ClientId` and
`Authentication__Google__ClientSecret`.

To enable it:

1. In Google Cloud Console, configure the OAuth consent screen.
2. Create an OAuth client ID of type **Web application**.
3. Add the API callback as an authorized redirect URI. It must exactly match the address the API
   runs on:
   - HTTP profile: `http://localhost:5196/api/auth/google/callback`
   - HTTPS profile: `https://localhost:7181/api/auth/google/callback`
4. Put the client ID and secret in `appsettings.Development.json` (ignored by Git) or environment
   variables.

The API runs the authorization-code flow; the browser never needs the client secret:

| Endpoint | Purpose |
| --- | --- |
| `GET /api/auth/providers` | Reports `{ "google": true }` when credentials are configured; the frontend shows the Google button only then |
| `GET /api/auth/google/login?returnUrl=/dashboard` | Starts the challenge and returns `503` if Google is not configured |
| `GET /api/auth/google/callback` | Callback handled by the Google handler; registered as the redirect URI |
| `GET /api/auth/google/complete` | Internal step that turns the Google identity into an application JWT |
| `GET /api/auth/me` | Returns the signed-in user for a bearer token |

The email/password flow now requires activation for new password registrations. A Google sign-in links
to an existing account by email, creating the account on first use, and completes an existing inactive
password registration because Google has verified the address. Google accounts never receive a password,
so password login cannot be used for them. The API rejects the response when Google does not mark the
email as verified. On success the API redirects to `App:FrontendBaseUrl/auth/callback` with the JWT in the
URL fragment; the frontend exchanges it for the current user via `/api/auth/me` and removes it from the
address bar. `returnUrl` is restricted to app-relative paths.

## Project-based authorization

`ProjectAuthorizationService` resolves the authenticated user's active `ProjectMember` row for the
project that owns the requested resource. It throws `ForbiddenException` when the role is insufficient
and `NotFoundException` when the user is not an active member, avoiding project enumeration.

- `ProjectService` handles project creation, membership, role changes, removal, administration
  transfer, archiving, and activity.
- `InvitationService` generates cryptographically random tokens, stores only SHA-256 hashes, checks
  expiry and duplicate pending invitations, matches the invited email at acceptance, and joins the
  member transactionally.
- `TaskService` scopes tasks to the project, validates assignees against active members, records
  assignment history with `EndedAt`, and enforces the review workflow.
- `NotificationService` only reads and updates notifications owned by the current user.

The role model is exactly `Admin`, `Manager`, and `Member` (`Enums/ProjectRole.cs`). Invitations are
constrained to `Manager` or `Member`. The Admin role is changed only by
`POST /api/projects/{id}/transfer-administration`, which requires a replacement role for the previous
Admin. A project cannot remove its last Admin.

`TaskItemStatus` is `Pending`, `InProgress`, `ForReview`, `Blocked`, `Completed`, or `Cancelled`.
Task and assignment transitions live in `TaskStatusRules`. Members can update their own assignment
status and submit their work; the task reaches `ForReview` once all active assignments have been
submitted. Only Admins and Managers can approve a task.

## Data integrity

`Data/AppDbContext.cs` defines the constraints and indexes that back the rules:

- Unique `(ProjectId, UserId)` memberships with soft removal through `IsActive`/`RemovedAt`.
- Role and status check constraints.
- One pending invitation per `(ProjectId, Email)` through a filtered unique index.
- One active assignment per task/user through a filtered unique index on `(TaskItemId, UserId)` where
  `EndedAt IS NULL`.
- Restricted deletes preserve users and task history; project deletion is an archive operation.

## Migration

`Migrations/20261211104319_ProjectBasedRbac.cs` is customized and data-preserving:

- Archives legacy roles in `LegacyUserRoleArchive` before dropping `UserRoles` and `Roles`.
- Creates the project, membership, and invitation tables.
- Moves legacy tasks into a generated `Migrated Tasks` project and makes referenced users members.
- Normalizes legacy task/assignment statuses and closes duplicate active assignments.
- Keeps comments, notifications, activity logs, and task status history.

`Migrations/20261213132253_AddAccountActivation.cs` adds the activation timestamp, token hash, token
expiry, and last-send timestamp columns and a unique nullable index on the token hash.

`Migrations/20261213142215_AddPasswordReset.cs` adds the password reset token hash, token expiry,
last-send timestamp, and last password change timestamp, plus a unique nullable index on the reset
token hash.

Future migrations:

```powershell
dotnet ef migrations add <Name> --project manna-backend
dotnet ef database update --project manna-backend
```

## Email delivery

Account activation, invitation, password reset, and password changed emails are sent through the
Mailjet v3.1 Send API when `Email:Provider` is `Mailjet` and these values are all set:

```json
"Email": {
  "Provider": "Mailjet",
  "FromEmail": "you@your-verified-domain.com",
  "FromName": "ManNa",
  "Mailjet": {
    "ApiKey": "",
    "SecretKey": ""
  }
}
```

In deployed environments use `Email__Provider`, `Email__FromEmail`,
`Email__Mailjet__ApiKey`, and `Email__Mailjet__SecretKey`.

Mailjet requires **both** the API key and the secret key (sent as HTTP Basic credentials), and the
`FromEmail` address must be a verified sender or domain in your Mailjet account. Delivery fails with a
`401` otherwise. Keep these values in `appsettings.Development.json` (ignored by Git), user secrets, or
environment variables — never in the committed `appsettings.json`.

When the settings are incomplete the API logs a warning at startup and falls back to the development
outbox rather than reporting a delivery that did not happen. `DevelopmentFileEmailService` writes
activation, invitation, password reset, and password changed messages to `email-outbox` under the
content root and returns `Sent = false` with the file path, so local behavior stays honest.

All messages have purpose-built content: activation includes the confirmation link and expiry, an
invitation includes the project, role, inviter, expiry, and accept link, a password reset includes the
single-use link and expiry, and a password change notification includes the time and a recovery link.
Mailjet delivery logs the provider message ID, and provider or network failures return `Sent = false`
with a message the UI can show without claiming success.
