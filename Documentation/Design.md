# Auction API design

![Application and integration test architecture](architecture.svg)

The MalmoCodeLab Auction API is built with C# and ASP.NET Core (.NET 10), using MySqlConnector and SQL repositories rather than Entity Framework's `DbContext`.

Postman is one possible API client; it is not part of the application.

The application provides car auctions, bidding, image management, authentication, administrator operations and security auditing.

## Architecture

The application separates HTTP request handling, security, business rules and database access.

```text
Client (Postman or another API client)
    |
    v
ASP.NET Core API
    |
    +-- Rate limiting
    +-- Cookie authentication
    +-- Session security middleware
    +-- Authorization
    +-- CSRF protection middleware
    |
    v
REST endpoints
    |
    +-- Authentication session management
    +-- Business rules
    |
    v
SQL repositories
    |
    v
MySQL database
```

### Application components

| Component | Responsibility |
| --- | --- |
| Client | Sends HTTP requests, manages cookies and CSRF tokens, and reads API responses. |
| [Program.cs](../Program.cs) | Configures dependencies, authentication, authorization, rate limiting, antiforgery, middleware and endpoints. |
| [Endpoints](../Endpoints) | Handle HTTP requests, input validation, access checks and responses. |
| [Repositories](../Repositories) | Read and write data using parameterized SQL and MySqlConnector. |
| [Rules](../Rules) | Contain bid validation that can be tested independently of MySQL. |
| [Models](../Models) | Represent application and database entities. |
| [DTOs](../DTOs) | Represent API request and response data without exposing sensitive stored information. |
| [Security](../Security) | Manages authentication sessions, session ID rotation and session invalidation. |
| [Middleware](../Middleware) | Validates authenticated sessions and CSRF tokens. |
| [Database](../Database) | Contains schema scripts, migration logic and optional sample data. |
| MySQL | Stores users, auctions, bids, images, purchase records and security audit events. |

## Application startup

During startup, `Program.cs` configures the application's services and HTTP request pipeline.

The startup process includes:

1. Configure the database connection and repositories.
2. Configure password hashing.
3. Configure cookie authentication and authorization.
4. Configure server-side session storage.
5. Configure antiforgery protection.
6. Configure login rate limiting.
7. Apply missing authentication and security schema changes.
8. Configure middleware and REST endpoints.
9. Start accepting HTTP requests.

The database migration runs before the API starts accepting requests.

If the migration fails, the application cannot complete its normal startup.

## Request pipeline

The security-related middleware is executed in the following order:

```text
Incoming HTTP request
    |
    v
Exception handling
    |
    v
Routing
    |
    v
Rate limiting
    |
    v
Authentication
    |
    v
SessionSecurityMiddleware
    |
    v
Authorization
    |
    v
CsrfProtectionMiddleware
    |
    v
REST endpoint
```

Each security layer has a separate responsibility.

| Security layer | Responsibility |
| --- | --- |
| Rate limiting | Restricts the number of login requests from the same IP address. |
| Authentication | Validates the authentication cookie and establishes the user identity. |
| Session security | Checks the user, session ID, blocking status and session version. |
| Authorization | Applies configured authorization policies. |
| CSRF protection | Validates antiforgery tokens for unsafe HTTP requests. |
| REST endpoints | Apply endpoint-specific access checks, input validation and business rules. |

A request can be rejected before reaching its endpoint.

The response depends on which validation or security check fails first.

## Authentication and session management

Authentication uses ASP.NET Core Cookie Authentication together with server-side session validation.

Passwords are hashed using `PasswordHasher<User>` before being stored in MySQL.

The `AuthenticationSession` component manages authenticated sessions.

A successful login:

1. Validates the user's credentials and account status.
2. Invalidates the previous session presented by the client, if one exists.
3. Generates a new unique session ID.
4. Stores the active session ID in server-side memory.
5. Issues the authentication cookie.

The authentication cookie is named `SimpleAuctions.Session`.

It uses HttpOnly, SameSite Strict and a secure cookie policy outside Development.

Sessions use a 30-minute sliding expiration.

### Session revocation

`SessionSecurityMiddleware` validates authenticated requests against the current database record and server-side session storage.

A session is rejected when:

- The user no longer exists.
- The user is blocked.
- The session version does not match the database.
- The session ID is no longer active.
- Required identity information is missing or invalid.

Blocking an account increments its session version.

Unblocking an account does not restore previously revoked sessions.

Logging out invalidates the current session ID.

Session ID rotation prevents the previous session presented during login from being reused.

## CSRF protection

The application uses ASP.NET Core Antiforgery together with `CsrfProtectionMiddleware`.

Unsafe HTTP methods, including POST, PUT, PATCH and DELETE, require a valid CSRF token and its corresponding cookie.

```text
Client
    |
    +-- GET /api/auth/csrf
    |
    v
API generates token and antiforgery cookie
    |
    v
Client receives token and cookie
    |
    +-- POST / PATCH / DELETE
        X-CSRF-TOKEN header
        SimpleAuctions.Csrf cookie
        Authentication cookie when required
    |
    v
CSRF validation
    |
    +-- Valid   -> Continue to endpoint
    +-- Invalid -> 400 Bad Request
```

A new token should be obtained after the authentication context changes.

CSRF validation does not replace authentication, authorization or business-rule validation.

## Login protection

The application uses two separate login protection mechanisms.

| Mechanism | Responsibility |
| --- | --- |
| Rate limiting | Allows five login requests per IP address in a one-minute fixed window. |
| Account lockout | Locks an account for 15 minutes after five failed password attempts. |

Rate-limit counters are stored in application memory.

Account lockout information is stored in MySQL and survives application restarts.

Requests rejected by rate limiting do not reach password validation and therefore do not increment the failed-password counter.

## Administrator management

Administrators can:

- Access administrator-only endpoints.
- List registered users without exposing password hashes.
- Block regular users with a reason.
- Unblock previously blocked users.

Administrator permissions are checked against the current user record in MySQL.

Blocking a user invalidates existing authenticated sessions by incrementing the account's session version.

Blocking, unblocking and account lockout updates are stored together with their corresponding audit events in database transactions.

Administrator privileges are assigned through the database by an authorized operator. There is no public endpoint for promoting users.

## Example: placing a bid

1. The buyer obtains a CSRF token and logs in.
2. The API issues an authentication cookie.
3. The buyer obtains a new CSRF token for the authenticated session.
4. The client sends `POST /api/auctions/{id}/bids` with the bid amount, authentication cookie, CSRF token and matching antiforgery cookie.
5. The security middleware validates the request.
6. The endpoint identifies the authenticated buyer.
7. The repository checks the auction and applies the relevant bid rules.
8. A valid bid is stored in MySQL.
9. The API returns the appropriate HTTP response.

### Bid rules

- The buyer must be authenticated.
- Sellers cannot bid on their own auctions.
- Bids cannot be placed before the auction has started or after it has ended.
- Bids cannot be placed when the auction has been bought with buy now.
- Bid amounts must be positive and in whole kronor.
- The first bid must be at least the starting price.
- Each subsequent bid must be at least 1000 kr higher than the highest existing bid.

Possible responses include:

| Status | Meaning |
| --- | --- |
| `201 Created` | Bid successfully created. |
| `400 Bad Request` | Invalid bid, invalid request data or failed CSRF validation. |
| `401 Unauthorized` | Missing or invalid authentication. |
| `403 Forbidden` | The seller attempts to bid on their own auction. |
| `404 Not Found` | The auction does not exist. |

If several bids come at the same time, `BidRepository` locks the auction row with `SELECT ... FOR UPDATE`, so the bids are checked one at a time.

## Database

The current application uses the [car-auction schema](../Database/car-auctions.sql).

| Table | Responsibility |
| --- | --- |
| `users` | User accounts, password hashes, administrator privileges, failed login attempts, lockout information, blocking information and session versions. |
| `auctions` | Auction details, seller, car information, starting price, optional Buy Now price, start time and end time. |
| `bids` | Bid amount, buyer, auction and creation time. |
| `auction_images` | Auction image data and metadata. |
| `buy_now_purchases` | Stored Buy Now purchase records. |
| `audit_logs` | Authentication and security events. |

The old [legacy schema](../Database/legacy-simple-auctions.sql) from the original simple-auctions project is kept for reference only. The API does not use it.

The current API exposes structured car-auction fields and supports image uploads and public image retrieval.

Buy Now is available through `POST /api/auctions/{id}/buy-now`. Purchases are stored in `buy_now_purchases`. Bids and Buy Now are rejected before the auction's `start_time`. See [AuctionRules.md](AuctionRules.md) for the rules.

### Database relationships

```text
users
  |
  +-- 1:N auctions (seller)
  |
  +-- 1:N bids (buyer)

auctions
  |
  +-- 1:N bids
  |
  +-- 1:N auction_images
  |
  +-- buy_now_purchases

audit_logs
  |
  +-- Historical actor and target user IDs
```

Audit records retain historical user IDs without foreign-key constraints to the users table.

## Automatic database migration

`Database/DatabaseMigrator.cs` checks the existing authentication and security schema during application startup.

It adds missing columns to the `users` table:

- `is_admin`
- `failed_login_attempts`
- `lockout_end`
- `is_blocked`
- `blocked_at`
- `blocked_by`
- `block_reason`
- `session_version`

It also adds the `start_time` column to an existing `auctions` table. Old auctions get the current UTC time, so they are active right away.

The migration also creates the `audit_logs` table if it does not exist.

Existing data and existing column values are preserved.

The migration is designed to be idempotent and can run repeatedly without creating duplicate columns.

The database and base application schema must already exist.

The database account requires the schema permissions necessary to perform migration operations.

See [DatabaseTest.md](DatabaseTest.md) and [README.md](../README.md) for database configuration.

## Audit logging

Security events are recorded in the `audit_logs` table.

| Event | Description |
| --- | --- |
| `LOGIN_SUCCEEDED` | Successful authentication. |
| `LOGIN_FAILED` | Login rejected by authentication logic. |
| `ACCOUNT_LOCKED` | Failed password attempts reach the lockout threshold. |
| `USER_BLOCKED` | Administrator blocks an account. |
| `USER_UNBLOCKED` | Administrator unblocks an account. |
| `SESSION_REVOKED` | An invalid authenticated session associated with a user is rejected. |
| `LOGOUT` | Authenticated user logs out. |

Audit records include UTC timestamps and optional actor and target user IDs.

Passwords, password hashes, authentication cookies and CSRF tokens must not be stored in audit records.

There is currently no public API endpoint for reading or deleting audit records.

## Testing

The application uses several complementary testing approaches.

```text
xUnit test project
    |
    +-- Unit tests
    |       -> Business rules and models
    |
    +-- Integration tests
    |       -> ASP.NET Core test server
    |       -> SQL repositories
    |       -> Isolated MySQL Testcontainer
    |
    +-- Database migration tests
            -> Separate legacy-schema Testcontainer

Postman / Newman
    |
    -> Running API
    -> Dedicated MySQL test database
```

### Unit and integration testing

The [test project](../SimpleAuctions.Tests) uses xUnit and an ASP.NET Core test server.

Testcontainers starts isolated MySQL 8.4 containers.

The tests cover:

- Authentication and authorization.
- Session ID rotation and session revocation.
- CSRF token validation.
- Login rate limiting and account lockout.
- Administrator management.
- Security audit records.
- Automatic database migration.
- Auction creation, listing, filtering and sorting.
- Bid rules and auction image operations.
- Database persistence and reset behavior.

`CsrfTokenHandler` automatically obtains and attaches valid CSRF tokens to unsafe requests in integration tests.

Dedicated CSRF tests can disable automatic token handling to verify missing and invalid tokens.

The migration tests use a separate legacy database to verify schema upgrades and preservation of existing data.

The optional sample data is not loaded automatically.

### Postman testing

Three Postman collections are available:

| Collection | Purpose |
| --- | --- |
| Main API collection | Automated API and business-rule testing. |
| Security collection | Automated authentication and security testing. |
| Exploratory collection | Manual testing of application behavior and boundary values. |

The automated collections have been verified locally.

The updated exploratory collection still requires manual verification.

The main API collection automatically handles CSRF tokens. The security collection explicitly verifies valid and invalid security requests.

See [postman/README.md](../postman/README.md) for execution instructions.

### Code coverage

Code coverage can be collected through Coverlet:

```bash
dotnet test SimpleAuctions.slnx --collect:"XPlat Code Coverage"
```

The generated Cobertura report can be used to identify application code that is not exercised by the automated tests.

Code coverage measures test execution, not the overall correctness or security of the application.

See [Test.md](Test.md) for running the tests and [DatabaseTest.md](DatabaseTest.md) for sample database setup.

## Current limitations and future improvements

- Active session IDs and rate-limit counters are stored in application memory.
- Multiple application instances would require shared session storage and coordinated rate limiting.
- Database migrations currently use the application database connection.
- Concurrent schema migrations are coordinated between application instances using a database-specific MySQL advisory lock (GET_LOCK). Regression tests verify concurrent execution and lock waiting behavior.
- Reverse proxy deployments require trusted forwarded-header configuration.
- Audit retention, monitoring and dedicated audit access policies remain future improvements.
- Administrator cancellation of auctions is not implemented.
- The security collection is integrated into CI using Newman, with a 61-second pause before each folder to respect the login rate limit.
- The API does not currently have documented PUT or auction-delete endpoints.

## Related documentation

- [Project README](../README.md)
- [Authentication and security](Security.md)
- [Class diagram](class-diagram.md)
- [Test documentation](Test.md)
- [Database testing](DatabaseTest.md)
- [Postman tests](../postman/README.md)
