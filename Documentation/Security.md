
# Authentication and security

This document describes the security features of the MalmoCodeLab Auction API. For general setup and API usage, see the [README](../README.md).

## Authentication and authorization

- Users register through `POST /api/users`. New accounts are regular users by default.
- Passwords are stored as hashes using ASP.NET Core's `PasswordHasher<User>`, not as plain text.
- Authentication uses ASP.NET Core Cookie Authentication together with server-side session validation.
- Successful login creates a new session ID, associated with the authenticated user and the current session version.
- Active session IDs are stored in server-side memory.
- The `SimpleAuctions.Session` cookie is HTTP-only, uses `SameSite=Strict`, and requires HTTPS outside Development.
- Sessions use a 30-minute sliding expiration.
- Logging out revokes the current session and removes the authentication cookie.
- Administrator access is checked against the current user record in the database, rather than a role stored in the session.
- Login and user responses do not return password hashes.
- Users can only access their own account profile.
- Registration, login and profile user objects expose only the user ID and email address.
- Blocked users cannot access their own profile using a previously authenticated session.

## Session ID rotation

Session ID rotation is implemented in `Security/AuthenticationSession.cs`.

Each successful login generates a new session ID and invalidates the previous session presented by the client, if one exists.

This prevents a previously issued authentication cookie from remaining valid after the corresponding session has been replaced.

The authentication process:

1. Validates the user's credentials.
2. Revokes the previous session presented by the client.
3. Generates a new unique session ID.
4. Associates the session with the authenticated user in server-side memory.
5. Issues a new authentication cookie.

Previously revoked session IDs cannot be reused.

Session rotation applies to the current client session. It does not automatically revoke every other active session belonging to the same user.

## CSRF protection

Cross-Site Request Forgery (CSRF) protection is implemented using ASP.NET Core Antiforgery and `CsrfProtectionMiddleware`.

CSRF protection applies to unsafe HTTP methods, including registration, login, logout, auction creation, bidding and administrator operations.

The safe HTTP methods GET, HEAD, OPTIONS and TRACE are excluded from CSRF validation.

### Configuration

| Setting | Value |
| --- | --- |
| Token endpoint | `GET /api/auth/csrf` |
| Request header | `X-CSRF-TOKEN` |
| Cookie name | `SimpleAuctions.Csrf` |
| HttpOnly | Enabled |
| SameSite | Strict |
| Secure cookie | Required outside Development |
| Response caching | `no-store` |

### Request flow

1. Send `GET /api/auth/csrf`.
2. Store the CSRF cookie returned by the API.
3. Read the request token from the JSON response.
4. Include the token in the `X-CSRF-TOKEN` header of the next unsafe request.
5. Include the corresponding CSRF cookie and authentication cookie, when authenticated.

Example token response:

```json
{
  "token": "<request-token>"
}
```

Example request header:

```http
X-CSRF-TOKEN: <request-token>
```

The CSRF request token must match the corresponding antiforgery cookie and authentication context.

Clients should obtain a new token after authentication changes, such as login or logout.

### Validation

| Request condition | Result |
| --- | --- |
| Missing CSRF token | `400 Bad Request` |
| Invalid CSRF token | `400 Bad Request` |
| Missing matching CSRF cookie | `400 Bad Request` |
| Valid token and matching cookie | Request continues |

A valid CSRF token does not replace authentication or authorization. The requested operation must still satisfy all applicable security and business rules.

Rejected CSRF requests do not execute the requested operation. For example, an invalid logout request does not invalidate an otherwise valid authenticated session.

CSRF tokens and cookies should not be written to application logs or committed to source control.

## Login protection

Two separate mechanisms protect the login endpoint:

| Mechanism | Rule | Response |
| --- | --- | --- |
| Rate limiting | Five POST login requests per IP address in a one-minute fixed window | `429 Too Many Requests` when the limit is exceeded |
| Account lockout | Five failed password attempts on the same account trigger a 15-minute lockout | `401 Unauthorized` while the account is locked |

Rate limiting also counts successful and invalid login requests that reach the policy.

Requests rejected by rate limiting do not reach the password validation logic and therefore do not increment the account's failed-login counter.

Account lockout is stored in the database using `failed_login_attempts` and `lockout_end`.

A successful login resets the failed-attempt counter. After the lockout expires, the account can be used again unless it has been blocked by an administrator.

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

A block requires a non-empty reason of at most 500 characters.

Administrators cannot block themselves or other administrators.

Missing authentication returns `401`; insufficient privileges return `403`. A missing target returns `404`, invalid input returns `400`, and an incompatible account state (already blocked or not blocked) returns `409`.

Requests that fail CSRF validation are rejected with `400 Bad Request` before the administrator operation is executed.

A block stores the administrator ID, reason and UTC timestamp.

Unblocking clears that information but does not remove a separate temporary login lockout.

Both operations record their audit event in the same transaction as the account update.

Administrator privileges are assigned through the database by an authorized operator; there is no public endpoint for promoting users.

Use a disposable administrator account and a separate database for testing.

## Session revocation

`SessionSecurityMiddleware` runs after authentication middleware and validates authenticated sessions against the database and server-side session storage on each request.

A session is rejected when:

- The associated user no longer exists.
- The user has been blocked by an administrator.
- The session version differs from the current `session_version` in the user record.
- The session ID is no longer active in server-side storage.
- The authenticated session contains invalid or missing required identity information.

Blocking an account increments its session version.

If the account is later unblocked, its previous sessions remain invalid.

Logging out also revokes the current session ID.

A rejected session is cleared, its cookie is removed, and the request is denied with `401 Unauthorized` under normal database operation. Revoked sessions associated with an identified user are recorded in the audit log.

The user must log in again to create a valid session.

This mechanism checks access at request time; it does not cancel requests that have already passed the check.

## Audit logging

Security events are stored in the `audit_logs` table.

Each record contains an event type, optional actor and target user IDs, optional details, and a UTC creation timestamp.

| Event | When it is recorded | Actor / target |
| --- | --- | --- |
| `LOGIN_SUCCEEDED` | Successful authentication | Authenticated user / none |
| `LOGIN_FAILED` | Login rejected by authentication logic | None / known user, if available |
| `ACCOUNT_LOCKED` | Failed password attempts reach the lockout threshold | None / locked user |
| `USER_BLOCKED` | Administrator blocks an account | Administrator / blocked user |
| `USER_UNBLOCKED` | Administrator unblocks an account | Administrator / unblocked user |
| `SESSION_REVOKED` | A request presents an invalid authenticated session associated with a user | None / affected user |
| `LOGOUT` | Authenticated user logs out | Authenticated user / none |

Passwords, password hashes, session cookies and CSRF tokens must not be written to the audit table.

Invalid login input rejected with `400` and rate-limited requests rejected with `429` are not currently recorded as `LOGIN_FAILED`.

CSRF validation failures are not currently recorded as dedicated audit events.

An anonymous logout does not create an audit event.

Audit records do not have foreign keys to the users table, so they can retain historical user IDs.

There is no API endpoint for reading or deleting audit records.

## Database changes

A new database created with [`Database/car-auctions.sql`](../Database/car-auctions.sql) already includes the required security schema.

### Automatic database migration

`Database/DatabaseMigrator.cs` automatically checks the authentication and security schema during application startup.

The migration checks for missing columns in the existing `users` table:

| Column | Purpose |
| --- | --- |
| `is_admin` | Administrator privileges |
| `failed_login_attempts` | Failed password attempt counter |
| `lockout_end` | Temporary account lockout |
| `is_blocked` | Administrator blocking status |
| `blocked_at` | UTC blocking timestamp |
| `blocked_by` | Responsible administrator |
| `block_reason` | Reason for blocking |
| `session_version` | Session invalidation |

The migration also creates the `audit_logs` table if it does not already exist.

Existing user records are preserved.

The migration is designed to be idempotent, meaning that restarting the application does not attempt to add columns that already exist.

To prevent race conditions during concurrent application startup, migrations are serialized using a database-specific MySQL advisory lock. The lock protects the complete migration operation, including column existence checks, schema changes and audit table creation.

If the lock cannot be acquired within 30 seconds, application startup fails rather than continuing with an unprotected migration. The lock is released in a `finally` block.

The configured database must already exist and contain the required base application schema.

The database account requires the necessary permissions, including `ALTER` and `CREATE`, when automatic schema changes are needed.

Always back up existing databases before applying schema changes.

### SQL migration scripts

The original SQL migration scripts are retained for reference and controlled manual database upgrades:

1. `Database/migrations/001-add-user-security.sql` — failed attempts, lockout and administrator blocking fields.
2. `Database/migrations/002-add-session-version.sql` — session versioning.
3. `Database/migrations/003-add-audit-logs.sql` — audit table and indexes.

Do not reapply migrations that have already been applied automatically or manually.

Do not use the destructive database reset script to upgrade a database containing data you need to keep.

## Testing

### xUnit integration tests

Security-related integration tests are located under `SimpleAuctions.Tests/`.

| Test file | Coverage |
| --- | --- |
| `UserAuthenticationTests.cs` | Authentication, authorization, login protection, session rotation, password hashing, sensitive response data and blocked user profile protection |
| `AdminUserManagementTests.cs` | Administrator operations, blocking and session revocation |
| `AuditLoggingTests.cs` | Security audit database records |
| `CsrfProtectionTests.cs` | Missing, invalid and valid CSRF tokens |
| `DatabaseMigrationTests.cs` | Automatic schema upgrades, existing data preservation, repeated application startup, concurrent migrations and advisory lock waiting |

`CsrfTokenHandler.cs` automatically obtains and attaches CSRF tokens to unsafe requests in integration tests.

Tests that explicitly verify missing or invalid CSRF tokens can disable automatic token handling.

Docker must be running because the xUnit fixture uses an isolated MySQL container.

Run the test suite:

```bash
dotnet test SimpleAuctions.slnx
```

### Postman and Newman

The Postman collections test HTTP behavior against a running API.

Use a separate test database and a disposable administrator account.

The main API collection automatically obtains CSRF tokens for unsafe requests.

The security collection explicitly tests CSRF validation, rate limiting, account lockout, administrator operations and session revocation.

See the [Postman README](../postman/README.md) for collection usage and configuration.

### Test execution order

Rate limiting is shared across login requests from the same IP address.

Running collections immediately after one another may cause login requests to receive `429 Too Many Requests` earlier than expected.

Allow at least 61 seconds without login requests between security test folders.

The account lockout test also includes a 61-second pause to verify that the account remains locked after the rate-limit window has reset.

Newman requires an appropriate script timeout:

```bash
--timeout-script 90000
```

Do not disable security mechanisms merely to make integration tests pass.

### Local verification results

The following results represent the latest successful local Newman runs.

| Collection / folder | HTTP requests | Assertions passed | Failures |
| --- | ---: | ---: | ---: |
| Main API collection | 101 | 77 | 0 |
| CSRF protection | 15 | 27 | 0 |
| Rate limiting and account lockout | 16 | 24 | 0 |
| Admin management and session revocation | 25 | 42 | 0 |
| **Total** | **157** | **170** | **0** |

The HTTP request counts include requests used to obtain CSRF tokens.

The security collection was verified in separate folder runs with the required rate-limit pauses.

The database audit records are verified by xUnit rather than through a Postman audit endpoint.

The exploratory Postman collection has also been updated for CSRF protection and the current auction model. It is intended for manual testing and requires separate manual verification.

### Continuous integration

The security collection has been verified locally.

CI integration must account for CSRF token handling, test administrator setup, rate-limit pauses and appropriate Newman script timeouts.

Local test results do not replace verification of the GitHub Actions workflow.

## Current limitations

- Active session IDs and IP-based rate-limit counters are kept in application memory.
- Restarting the application resets the rate-limit counters and invalidates active sessions.
- Account lockouts, administrator blocks, session versions and audit records remain stored in MySQL.
- Multiple application instances would require shared session storage and a coordinated rate-limiting strategy.
- The rate limit uses the connection IP address. Deployment behind a reverse proxy requires careful configuration of trusted forwarded headers.
- An audit database write failure can produce `500 Internal Server Error`, rather than the normal authentication or logout response.
- Blocking, unblocking and account lockout audit writes are transactional.
- Audit retention, log access policies and monitoring are not implemented as separate application features.
- CSRF validation failures and rate-limited requests are not currently stored as dedicated security audit events.
- The application database account requires additional schema permissions when automatic migrations are necessary.
