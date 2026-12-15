
# Postman tests

This directory contains automated API tests, security tests and exploratory tests for the MalmoCodeLab Auction API.

## Collections

| File | What it is for |
| --- | --- |
| `simple-auctions-exploratory.postman_collection.json` | Manual exploratory testing against the current auction model |
| `auction-api.postman_collection.json` | Automated API tests against the current API (TASK-19) |
| `auction-security.postman_collection.json` | Automated security tests for CSRF protection, rate limiting, account lockout, administrator management and session revocation |

## Prerequisites

- .NET SDK installed.
- Docker running.
- A configured MySQL test database.
- Node.js and npm installed when using Newman.
- A disposable administrator account for administrator security tests.

Always use a separate test database. The collections create users, auctions, bids and security audit records.

Do not run the security collections against a production database.

Start the API:

```bash
dotnet run
```

The default local API address is:

```text
http://localhost:5000
```

Keep the API running in a separate terminal while executing the Postman collections.

## CSRF protection

The API requires CSRF protection for unsafe HTTP methods, including POST, PUT, PATCH and DELETE.

The token is obtained through:

```http
GET /api/auth/csrf
```

The API returns a request token and a corresponding antiforgery cookie.

Subsequent unsafe requests must include:

- The `X-CSRF-TOKEN` request header.
- The corresponding `SimpleAuctions.Csrf` cookie.
- The `SimpleAuctions.Session` authentication cookie when authentication is required.

The main API collection automatically obtains CSRF tokens before unsafe requests.

The security collection explicitly retrieves tokens and tests both valid and invalid requests.

A new token should be obtained whenever the authentication context changes, such as after login or logout.

Missing or invalid CSRF tokens are rejected with `400 Bad Request`.

For more information, see [Authentication and security](../Documentation/Security.md).

## Run in Postman

1. Start the API using `dotnet run`.
2. Import the desired collection using File > Import.
3. Set the `baseUrl` variable if necessary.
4. Right-click the collection and select Run collection.
5. Start the collection run.

Always run the main API collection from top to bottom. The folders build on each other:

- Folder 00 creates the users.
- Folder 02 creates the auction used by folders 03 and 04.

Every main collection run creates new users using unique email addresses, such as `seller-<time>@example.test`.

The collection can therefore be executed multiple times against the same test database.

Keep Postman's cookie handling enabled for the main API collection.

Run the security folders separately according to the instructions below.

## Run from the terminal (Newman)

Run all commands from the repository root.

### Main API collection

```bash
npx --yes newman run postman/auction-api.postman_collection.json \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

The collection contains a deliberate pause to allow the login rate-limit window to reset.

The increased script timeout prevents Newman from terminating the pause prematurely.

To use another dedicated test environment, replace the `baseUrl` value with its API address.

## Security collection

The security collection contains three folders:

| Folder | Purpose |
| --- | --- |
| CSRF protection | Missing, invalid and valid CSRF tokens and cookies |
| Rate limiting and account lockout | Login request limits and temporary account lockout |
| Admin management and session revocation | Administrator access, blocking, unblocking and session invalidation |

### Important: rate-limit isolation

The API permits five login requests per IP address in a one-minute fixed window.

All collections running from the same IP address share this limit.

Allow at least 61 seconds without login requests before starting another test folder or collection.

Otherwise, previous login requests may cause an expected `401 Unauthorized` response to become `429 Too Many Requests`.

This can also prevent the account lockout test from reaching the required number of failed password attempts.

The commands below include the required pause.

Do not make additional login requests while the security tests are running.

### 1. CSRF protection

```bash
sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "CSRF protection" \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

Expected result:

- 15 HTTP requests.
- 27 assertions.
- 0 failures.

The folder verifies:

- CSRF token and cookie generation.
- Rejection of missing and invalid tokens.
- Rejection of a valid token without its corresponding cookie.
- Successful registration and login with valid tokens.
- Preservation of the session after a rejected logout.
- Successful logout and session invalidation.

### 2. Rate limiting and account lockout

```bash
sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "Rate limiting and account lockout" \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

Expected result:

- 16 HTTP requests.
- 24 assertions.
- 0 failures.

The folder verifies:

- Five failed login attempts return `401 Unauthorized`.
- The sixth login request returns `429 Too Many Requests`.
- The account remains locked after the rate-limit window has reset.
- The correct password is rejected while the account is locked.

The collection includes an additional 61-second pause before the final login attempt.

### 3. Admin management and session revocation

This folder requires an existing administrator account in the test database.

#### Create a test administrator

Register a disposable account through `POST /api/users` using a valid CSRF token and cookie.

The registration endpoint automatically hashes the password.

After registration, an authorized database operator can assign administrator privileges:

```sql
USE simple_car_auctions;

UPDATE users
SET is_admin = TRUE
WHERE email = 'admin-postman@example.test';
```

Verify the account:

```sql
SELECT id, email, is_admin, is_blocked
FROM users
WHERE email = 'admin-postman@example.test';
```

The account must have `is_admin = 1`, must not be blocked and must not be temporarily locked.

Administrator privileges must only be assigned in the intended test database.

#### Run the administrator tests

In Git Bash, enter the test administrator's API password:

```bash
read -s -p "Admin password: " ADMIN_PASSWORD
echo
```

Run the security folder:

```bash
sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "Admin management and session revocation" \
  --env-var baseUrl=http://localhost:5000 \
  --env-var adminEmail=admin-postman@example.test \
  --env-var "adminPassword=$ADMIN_PASSWORD" \
  --timeout-script 90000 --bail
```

Replace `adminEmail` with the email address of the administrator account created in your test database.

After the run, clear the shell variable:

```bash
unset ADMIN_PASSWORD
```

The `read -s` command prevents the password from being displayed while typing. The expanded Newman argument may still be visible to local process inspection, so only use disposable test credentials.

Never commit administrator passwords, database passwords, authentication cookies or CSRF tokens to Git.

Expected result:

- 25 HTTP requests.
- 42 assertions.
- 0 failures.

The folder verifies:

- Successful administrator authentication.
- Access to administrator endpoints.
- User listing without password data.
- Blocking and unblocking regular users.
- Correct blocking reason and administrator information.
- Rejection of blocked users.
- Invalidation of previously issued sessions.
- Successful authentication after unblocking.
- Rejection of previously logged-out sessions.

## Main API test coverage

| Folder | Content |
| --- | --- |
| 00 Setup | Register users, same email twice (409), invalid email and empty password (400) |
| 01 Auth | Wrong password (401), login, current user, own/other user (200/403), logout |
| 02 Auctions - create | Login needed (401), starting price at least 1000 kr in whole kronor, buy now higher than starting price, end time in the future |
| 03 Auctions - view, list, filter | View auction, 404, filters `active`, `maxPrice`, `search`, sorting, `/mine` |
| 04 Bids | Own auction (403), first bid at least starting price, raise at least 1000 kr, decimals, negative, 404, no login (401) |
| 05 Admin | `/api/auth/admin` without login (401) and as a normal user (403) |
| 06 Images | List images, 404 for unknown auction |
| 07 Buy now | No login (401), own auction (403), no buy now price (400), unknown auction (404), bid at buy now price closes buy now (400), buy now (201), buy again (409), bid after buy now (400), buyer is the winner |
| 08 Start time, status filter and my bids | My bids without login (401), start time after end time (400), auction that starts tomorrow (201), bid and buy now before start (400), auction that ends in a few seconds, filter by status upcoming / active / closed (closed auction is listed), my bids shows only auctions I bid on, each once |

Boundaries are tested on both sides where a rule has a limit:

- Starting price: 999 / 1000 kr.
- First bid: 99 999 / 100 000 kr.
- Minimum raise: 999 / 1000 kr.

Positive administrator scenarios are covered by the separate security collection.

## Exploratory testing

The `simple-auctions-exploratory.postman_collection.json` collection is intended for manual exploratory testing.

It has been updated to support the current auction model and CSRF protection.

The collection includes scenarios for:

- Creating and viewing auctions.
- Duplicate auction data.
- Invalid bids.
- Bidding on your own auction.
- Bidding after the auction has ended.
- Bidding without authentication.
- Boundary values and invalid input.

Run individual requests in Postman and inspect the response status, response body and resulting application state.

Switch between seller and buyer accounts as required by each scenario.

The most recently authenticated user is the active user in the shared cookie context.

Some requests are intentionally invalid and are expected to return HTTP error responses.

The exploratory collection should not be treated as an automated pass/fail test suite.

On 8 December, a temporary copy was run with Newman using explicit role switches,
a wait and status assertions. One large bid returned 500 instead of the expected
400. See [the recorded results](../Documentation/ManualTesting.md#9-exploratory-collection-verification-8-december-2026).
This automated run does not replace manual exploratory verification in Postman.

## Local verification results

The following table summarizes previously recorded successful local Newman runs. Counts can change as the collections are updated; run them again for current results.

| Collection / folder | HTTP requests | Assertions passed | Failures |
| --- | ---: | ---: | ---: |
| Main API collection | 101 | 77 | 0 |
| CSRF protection | 15 | 27 | 0 |
| Rate limiting and account lockout | 16 | 24 | 0 |
| Admin management and session revocation | 25 | 42 | 0 |
| **Security subtotal** | **56** | **93** | **0** |
| **Total** | **157** | **170** | **0** |

The HTTP request counts include requests used to obtain CSRF tokens.

These results represent separate successful local executions with the necessary rate-limit pauses.

### Security hardening verification - 10 December 2026

The main API collection, including the dedicated buy-now scenarios, and all three security folders were successfully executed locally using Newman against an isolated MySQL 8.4 test database.

- Main API collection: passed, including buy-now scenarios.
- CSRF protection: 27 assertions passed.
- Rate limiting and account lockout: 24 assertions passed.
- Admin management and session revocation: passed.
- xUnit test suite: 120 of 120 tests passed, including four database migration tests.

These results confirm local verification. Successful execution in GitHub Actions must be verified separately.

## Not covered by automated Postman tests

- Database audit records are verified by xUnit integration tests.
- Automatic database migration is verified by xUnit integration tests.
- Session ID rotation is verified by xUnit integration tests.
- Bid after end time and winner selection are covered by integration tests.
- Binary image uploads.

The exploratory collection includes additional manual scenarios.

## Troubleshooting

| Problem | Possible cause | Solution |
| --- | --- | --- |
| `ECONNREFUSED` | API is not running | Start the API and keep its terminal open |
| Database access denied | Incorrect database credentials | Verify the configured connection string and database account |
| Migration permission denied | Missing schema permissions | Verify the database user's required CREATE and ALTER permissions |
| Unexpected `400` | Missing or invalid CSRF token or cookie | Retrieve a new token and preserve the matching cookie |
| Unexpected `401` | Invalid credentials, expired session, blocked or locked account | Verify the account and authentication state |
| Unexpected `403` | Insufficient permissions | Verify the current user's role |
| Unexpected `429` | Previous login requests consumed the rate limit | Allow 61 seconds without login requests |
| Script timeout | Newman timeout is too short | Use `--timeout-script 90000` |

If administrator authentication fails, resolve that failure before continuing with administrator operations.

The `--bail` option prevents unnecessary follow-up failures.

## Continuous integration

The CI pipeline runs the main API collection and the three security folders with Newman. It creates a disposable test administrator and waits between security folders to respect the login rate limit. The Postman job is skipped for documentation-only pull requests.

See [CI pipeline](../Documentation/CI.md) for the checks and where to find their results. Local verification does not replace a successful CI pipeline run.

## Related documentation

- [Project README](../README.md)
- [Authentication and security](../Documentation/Security.md)
- [Database testing](../Documentation/DatabaseTest.md)
- [Test documentation](../Documentation/Test.md)
