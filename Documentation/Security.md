# Authentication and security

This document describes the security features of the MalmoCodeLab Auction API. For general setup and API usage, see the [README](../README.md).

## Authentication and authorization

- Users register through `POST /api/users`. New accounts are regular users by default.
- Passwords are stored as hashes using ASP.NET Core's `PasswordHasher<User>`, not as plain text.
- Successful login creates a server-side session. The session contains the user ID and the current session version.
- The `SimpleAuctions.Session` cookie is HTTP-only, uses `SameSite=Strict`, and requires HTTPS outside Development. The session idle timeout is 30 minutes.
- Logging out clears the session and removes the session cookie.
- Administrator access is checked against the current user record in the database, rather than a role stored in the session.
- Login and user responses do not return password hashes.

## Login protection

Two separate mechanisms protect the login endpoint:

| Mechanism | Rule | Response |
| --- | --- | --- |
| Rate limiting | Five POST login requests per IP address in a one-minute fixed window | `429 Too Many Requests` when the limit is exceeded |
| Account lockout | Five failed password attempts on the same account trigger a 15-minute lockout | `401 Unauthorized` while the account is locked |

Rate limiting also counts successful and invalid login requests that reach the policy. Account lockout is stored in the database using `failed_login_attempts` and `lockout_end`. A successful login resets the failed-attempt counter. After the lockout expires, the account can be used again unless it has been blocked by an administrator.

Unknown users, incorrect passwords, locked accounts and blocked accounts receive a generic unauthorized response. The reason is not returned to the caller.

The account lockout update and its audit event are written in one database transaction.

## Administrator management

Administrators can list registered users and block or unblock regular accounts. The user list excludes password hashes and includes blocking information.

| Method | Endpoint | Success |
| --- | --- | --- |
| GET | `/api/auth/admin` | `200 OK` |
| GET | `/api/admin/users` | `200 OK` |
| PATCH | `/api/admin/users/{id}/block` | `204 No Content` |
| PATCH | `/api/admin/users/{id}/unblock` | `204 No Content` |

Example request body for blocking a user:

```json
{
  "reason": "Violation of auction rules."
}
```

A block requires a non-empty reason of at most 500 characters. Administrators cannot block themselves or other administrators. Missing authentication returns `401`; insufficient privileges return `403`. A missing target returns `404`, invalid input returns `400`, and an incompatible account state (already blocked or not blocked) returns `409`.

A block stores the administrator ID, reason and UTC timestamp. Unblocking clears that information but does not remove a separate temporary login lockout. Both operations record their audit event in the same transaction as the account update.

Administrator privileges are assigned through the database by an authorized operator; there is no public endpoint for promoting users. Use a disposable administrator account for testing.

## Session revocation

`SessionSecurityMiddleware` runs after session middleware and checks authenticated sessions against the database on each request. It rejects a deleted user, a blocked user or a session whose version differs from the current `session_version` in the user record.

Blocking an account increments its session version. If the account is later unblocked, its previous sessions remain invalid. A rejected session is cleared, its cookie is removed, an audit event is recorded, and the request is denied with `401 Unauthorized` under normal database operation. The user must log in again to create a valid session.

This mechanism checks access at request time; it does not cancel requests that have already passed the check.

## Audit logging

Security events are stored in the `audit_logs` table. Each record contains an event type, optional actor and target user IDs, optional details, and a UTC creation timestamp.

| Event | When it is recorded | Actor / target |
| --- | --- | --- |
| `LOGIN_SUCCEEDED` | Successful authentication | Authenticated user / none |
| `LOGIN_FAILED` | Login rejected by authentication logic | None / known user, if available |
| `ACCOUNT_LOCKED` | Failed password attempts reach the lockout threshold | None / locked user |
| `USER_BLOCKED` | Administrator blocks an account | Administrator / blocked user |
| `USER_UNBLOCKED` | Administrator unblocks an account | Administrator / unblocked user |
| `SESSION_REVOKED` | A request presents an invalid authenticated session | None / affected user |
| `LOGOUT` | Authenticated user logs out | Authenticated user / none |

Passwords, password hashes and session cookies are not written to the audit table. Invalid login input rejected with `400` and rate-limited requests rejected with `429` are not currently recorded as `LOGIN_FAILED`. An anonymous logout does not create an audit event.

Audit records do not have foreign keys to the users table, so they can retain historical user IDs. There is no API endpoint for reading or deleting audit records.

## Database changes

A new database created with [`Database/car-auctions.sql`](../Database/car-auctions.sql) already includes the required schema.

For an existing database, back it up and apply only missing migrations, in order:

1. `Database/migrations/001-add-user-security.sql` — failed attempts, lockout and administrator blocking fields.
2. `Database/migrations/002-add-session-version.sql` — session versioning.
3. `Database/migrations/003-add-audit-logs.sql` — audit table and indexes.

Do not reapply migrations that have already been applied. Do not use the destructive database reset script to upgrade a database containing data you need to keep.

## Testing

The security integration tests are in `UserAuthenticationTests.cs`, `AdminUserManagementTests.cs` and `AuditLoggingTests.cs` under `SimpleAuctions.Tests/`. They cover authentication, authorization, rate limiting, account lockout, administrator operations, session invalidation and audit database records. Docker must be running; the xUnit fixture uses an isolated MySQL container.

```bash
dotnet test SimpleAuctions.slnx
```

The Postman collections also test the HTTP behavior against a running API. Use a separate test database and see the [README](../README.md) for Newman commands and test administrator setup. Run the security folders separately, allowing the login rate-limit window to reset between runs. The scripts use a 61-second pause where required; Newman needs an appropriate script timeout (`--timeout-script 90000`).

Local verification of the three Newman runs:

| Collection / folder | Requests | Assertions passed | Failures |
| --- | ---: | ---: | ---: |
| Main API collection | 61 | 77 | 0 |
| Rate limiting and account lockout | 8 | 8 | 0 |
| Admin management and session revocation | 16 | 24 | 0 |
| **Total** | **85** | **109** | **0** |

The database audit records are verified by xUnit rather than through a Postman audit endpoint. The separate security collection has been verified locally but is not yet integrated into CI. The CI Newman command also needs to allow for the rate-limit pause in the main collection.

## Current limitations

- Sessions and IP-based rate-limit counters are kept in memory. A restart resets these counters and invalidates stored sessions; account lockouts and administrator blocks remain in MySQL.
- Dedicated CSRF protection is not implemented. Strict SameSite cookies help mitigate CSRF but do not replace a complete CSRF defense.
- The rate limit uses the connection IP address. Deployment behind a reverse proxy requires careful configuration of trusted forwarded headers.
- An audit database write failure can produce `500 Internal Server Error`, rather than the normal authentication or logout response. Blocking, unblocking and account lockout audit writes are transactional.
- Audit retention, log access policies and monitoring are not implemented as separate application features.
