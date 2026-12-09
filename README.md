# MalmoCodeLab Auction

This is an API for car auctions. It is built with C# and .NET 10 and saves everything in a MySQL database. We made it in the course **Test, integration, leverans** (MAI26MA), and we started from [WeeHorse/simple-auctions](https://github.com/WeeHorse/simple-auctions).

A seller puts up a car with a starting price and can also set a buy now price. Buyers place bids, and every new bid must be at least 1000 kr higher than the last one. When the time is up, the highest bid wins.

## Contents

- [What you need](#what-you-need)
- [Start the API and web UI together](#start-the-api-and-web-ui-together)
- [Getting started](#getting-started)
- [Database migration](#database-migration)
- [Running the tests](#running-the-tests)
- [Test database and test data](#test-database-and-test-data)
- [Deployed API](#deployed-api)
- [Auction rules](#auction-rules)
- [Authentication and security](#authentication-and-security)
- [Endpoints](#endpoints)
- [Project folders](#project-folders)
- [Not done yet and risks](#not-done-yet-and-risks)
- [Team](#team)

More documents:

| File | What it is about |
| --- | --- |
| [Documentation/Design.md](Documentation/Design.md) | How the system is built |
| [Documentation/class-diagram.md](Documentation/class-diagram.md) | Class diagram |
| [Documentation/TestPlan.md](Documentation/TestPlan.md) | Test strategy, quality assurance and test-driven development |
| [Documentation/ManualTesting.md](Documentation/ManualTesting.md) | Manual and exploratory testing, observations and results |
| [Documentation/CI.md](Documentation/CI.md) | CI checks and how to review their results |
| [Test.md](Documentation/Test.md) | The automated tests |
| [DatabaseTest.md](Documentation/DatabaseTest.md) | Sample cars and images for the test database |
| [postman/README.md](postman/README.md) | Our Postman tests and how to run them |
| [web/README.md](web/README.md) | Run the local web frontend |
| [Documentation/Security.md](Documentation/Security.md) | Authentication and security features |

## What you need

- .NET 10 SDK
- Docker (for the database and for the tests)
- MySQL 8.4, we run it in Docker
- Postman if you want to test the API by hand
- Node.js 20 or later for the web frontend; npm is also needed for the Postman tests with Newman

## Start the API and web UI together

For local development, install the .NET 10 SDK, Node.js 20 or later, Docker with Compose, and Git Bash on Windows. Start Docker, then run from the project root:

```bash
bash scripts/run-local.sh
```

The script builds the API, starts a dedicated MySQL database, and starts the API at `http://127.0.0.1:5000` and the web UI at `http://127.0.0.1:5173`. Open the web address in your browser. The first run creates a dedicated sample seller and eleven sample auctions with images, ending after 30 days; register your own account to use the app. The sample seller's randomly generated password is not retained.

Press Ctrl+C to stop the API, web server and database container. Database data remains in the `auction-local-mysql-data` Docker volume and is reused on later runs; sample auctions are not duplicated. The script creates `.env.auction-local` for local database credentials. It is Git-ignored: keep it private and retain it with the volume, or the database cannot be reopened using the generated credentials. Do not use this setup for production.

The default database port is `3309`. If a port is already in use, set `AUCTION_DB_PORT`, `AUCTION_API_PORT` or `AUCTION_WEB_PORT` before running the script. The script checks required tools and reports startup errors. Automated tests use separate test databases.

## Getting started

### 1. Clone the repo

```bash
git clone https://github.com/n1cl4s/auction_app.git
cd auction_app
```

### 2. Start MySQL in Docker

Skip this if you already have a MySQL container running.

```bash
docker run -d --name auction-mysql -e MYSQL_ROOT_PASSWORD=your-root-password -p 3306:3306 mysql:8.4
```

### 3. Create the database

The script `Database/car-auctions.sql` creates the database `simple_car_auctions` and all tables.

```bash
docker cp Database/car-auctions.sql auction-mysql:/tmp/car-auctions.sql
docker exec -it auction-mysql mysql -uroot -p -e "source /tmp/car-auctions.sql"
```

If you want to start over with an empty database, run `Database/reset-car-auctions.sql` first. **It deletes all data in the database.**

If you already have a database created before the authentication and security changes, the API now applies the required security schema updates automatically on startup. Back up existing data first and make sure the API database user has the permissions described below. See [Database migration](#database-migration).

### 4. Create a user for the API

The API should not log in as root, so we create its own user:

```sql
CREATE USER 'auctionuser'@'%' IDENTIFIED BY 'your-password';
GRANT SELECT, INSERT, UPDATE, DELETE ON simple_car_auctions.* TO 'auctionuser'@'%';
GRANT CREATE, ALTER ON simple_car_auctions.* TO 'auctionuser'@'%';
```

Write `'%'` and not `'localhost'` when MySQL runs in Docker. Otherwise the API is not let in.

The current startup migration requires `CREATE` and `ALTER` permissions in addition to the normal data access permissions. These grants are scoped to the application database. For an existing API user, run the additional grant as a database administrator before starting the updated API:

```sql
GRANT CREATE, ALTER ON simple_car_auctions.* TO 'auctionuser'@'%';
```

For production, schema changes should ideally be applied separately using a dedicated migration account so the runtime API account can have fewer privileges. The current implementation uses the same connection for migrations and normal API access. See the [MySQL privilege documentation](https://dev.mysql.com/doc/refman/8.4/en/privileges-provided.html).

If the user already exists and you need to change its password, use:

```sql
ALTER USER 'auctionuser'@'%' IDENTIFIED BY 'your-password';
```

### 5. Connect the API to the database and start it

Use .NET user-secrets to keep the local connection string outside the repository. User-secrets are intended for development and are not an encrypted secret store. Replace the example password with your own local database password; never commit real credentials.

```bash
dotnet user-secrets set "ConnectionStrings:AuctionDatabase" "Server=127.0.0.1;Port=3306;Database=simple_car_auctions;User ID=auctionuser;Password=your-password;"
dotnet run
```

If the database uses a different host port, such as `3307` for a dedicated Postman test container, adjust the port in the connection string. A connection string provided through the environment variable `ConnectionStrings__AuctionDatabase` takes precedence over user-secrets. Keep the terminal in which the API is running open while testing.

Now the API runs on `http://localhost:5000`. Check that it answers:

```bash
curl http://localhost:5000/
```

### 6. Make someone admin (if you need it)

There is no endpoint for this. First register a user through `POST /api/users` with a valid CSRF token and its matching cookie (see [Authentication and security](#authentication-and-security)). An authorized database operator can then assign administrator privileges:

For local tests, use a disposable account in the dedicated test database.

```sql
UPDATE simple_car_auctions.users SET is_admin = TRUE WHERE email = 'admin@example.test';
```

## Database migration

`Database/DatabaseMigrator.cs` runs automatically when the API starts, before it accepts requests.

- Checks the existing `users` table and adds missing authentication and security columns: `is_admin`, `failed_login_attempts`, `lockout_end`, `is_blocked`, `blocked_at`, `blocked_by`, `block_reason` and `session_version`.
- Creates the `audit_logs` table if it does not exist.
- Preserves existing user data and values in columns that already exist.
- Can be run repeatedly without adding duplicate columns or resetting existing values.

The database and the base `users` table must already exist. For a new installation, first run `Database/car-auctions.sql` as described above. The migration only covers the authentication and security schema, not changes to the auction, bid or image tables.

The previous manual SQL migration scripts are no longer required for these security updates. Do not apply them again after the automatic migration has added the columns.

The migration is verified by `DatabaseMigrationTests.cs` using a separate MySQL 8.4 Testcontainer. The test starts the API twice against a legacy database and checks the eight security columns, preservation of an existing user and creation of the audit log table.

## Running the tests

### xUnit tests

Start Docker and run this in the project folder:

```bash
dotnet test SimpleAuctions.slnx
```

The tests start their own MySQL container with an empty database, so your normal database is not touched. The shared API test database is emptied between tests that use the reset fixture. The migration test uses a separate container with a legacy schema. The test containers are removed when the tests are done. You can read more in [Test.md](Documentation/Test.md).

| Test file | Type of test | What it tests |
| --- | --- | --- |
| `BidRulesTests.cs` | Unit test | The bid rules, without a database |
| `UserRoleTests.cs` | Unit test | If a user is admin |
| `TestDatabaseTests.cs` | Integration test | The reset script and buy now against the test database |
| `UserAuthenticationTests.cs` | API test | Register, log in and out, admin, rate limiting, account lockout and session ID rotation |
| `AdminUserManagementTests.cs` | API test | List, block and unblock users, and revoke old sessions |
| `AuditLoggingTests.cs` | Integration test | Security events recorded in the database |
| `CsrfProtectionTests.cs` | API test | Missing, invalid and valid CSRF tokens |
| `DatabaseMigrationTests.cs` | Integration test | Automatic security schema migration, preservation of existing user data and repeated startup |
| `AuctionApiTests.cs` | API test | Create auctions, car fields and images |
| `AuctionListingTests.cs` | API test | My auctions, filters and sorting |
| `BidApiTests.cs` | API test | Place bids, bid on own auction, minimum raise, starting price and auctions you have bid on |
| `BuyNowApiTests.cs` | API test | Buy now, its error cases and the winner after a purchase |

To run only the database migration test:

```bash
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~DatabaseMigrationTests
```

The migration test and the full xUnit test suite passed after the automatic migration was added. The authentication integration tests also cover session ID rotation. `CsrfTokenHandler.cs` obtains CSRF tokens automatically for unsafe requests in integration tests; explicit CSRF validation tests can disable this behavior.

To run only the CSRF tests:

```bash
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~CsrfProtectionTests
```

To collect code coverage (using the test project's Coverlet collector):

```bash
dotnet test SimpleAuctions.slnx --collect:"XPlat Code Coverage"
```

The coverage report is written under the test project's `TestResults/` directory. See [Test.md](Documentation/Test.md) for test documentation.

### Postman tests

Start the API against a dedicated test database and keep it running in a separate terminal. Run the following commands from the repository root in Git Bash:

```bash
sleep 61 && npx --yes newman run postman/auction-api.postman_collection.json \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

Run the main API collection from top to bottom. It automatically obtains CSRF tokens before unsafe requests and includes a 61-second pause for the login rate limit.

The separate security collection tests CSRF protection, rate limiting, account lockout, administrator management and session revocation.

Run the security folders separately. Allow at least 61 seconds without login requests before each run to avoid interference from previous tests.

**CSRF protection:**

```bash
sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "CSRF protection" \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

**Rate limiting and account lockout:**

```bash
sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "Rate limiting and account lockout" \
  --env-var baseUrl=http://localhost:5000 \
  --timeout-script 90000
```

**Admin management and session revocation:**

First register and promote a disposable test administrator as described above. Supply the administrator's API account email and password through the `adminEmail` and `adminPassword` variables. Replace the example email with your test account's email.

```bash
read -s -p "Admin password: " ADMIN_PASSWORD
echo

sleep 61 && npx --yes newman run postman/auction-security.postman_collection.json \
  --folder "Admin management and session revocation" \
  --env-var baseUrl=http://localhost:5000 \
  --env-var adminEmail=admin@example.test \
  --env-var "adminPassword=$ADMIN_PASSWORD" \
  --timeout-script 90000 --bail

unset ADMIN_PASSWORD
```

Use disposable test credentials only. The password is not displayed while typing, but the expanded command-line argument may be visible to local process inspection. Do not commit credentials to Git.

The script timeout of 90 seconds allows the deliberate pauses in the collections to complete.

#### Local verification results

| Collection / folder | HTTP requests | Assertions passed | Failures |
| --- | ---: | ---: | ---: |
| Main API collection | 101 | 77 | 0 |
| CSRF protection | 15 | 27 | 0 |
| Rate limiting and account lockout | 16 | 24 | 0 |
| Admin management and session revocation | 25 | 42 | 0 |
| **Security subtotal** | **56** | **93** | **0** |
| **Total** | **157** | **170** | **0** |

These results are from separate successful local runs and include the requests used to obtain CSRF tokens. The security collection also runs in CI, with a 61 second pause before each folder because of the login rate limit.

You can also import the collections in Postman and choose **Run collection** for the main API collection. Run the security folders separately as described above.

The exploratory collection is intended for manual testing. It has been updated for the current auction model and CSRF protection, but still requires manual verification.

See [postman/README.md](postman/README.md) for detailed test instructions, administrator setup and troubleshooting.

## Test database and test data

- For **the automated xUnit tests** you do not need to prepare anything. They create their own database.
- For **Postman tests**, use a dedicated test database. The administrator tests require a test administrator.
- When you **test by hand** you use your local database. If you want the eleven sample cars and their images, follow [DatabaseTest.md](Documentation/DatabaseTest.md). Only put test data in a database that is meant for testing.

## Deployed API

> **TODO:** Add the address when the API is deployed.

## Auction rules

The rules are in the code in [AuctionEndpoints.cs](Endpoints/AuctionEndpoints.cs), [BidRules.cs](Rules/BidRules.cs) and [BuyNowEndpoints.cs](Endpoints/BuyNowEndpoints.cs).

**Create an auction**

- You must be logged in, and you become the seller.
- The auction must have a name (1–200 characters) and an end time in the future.
- The starting price must be at least 1000 kr and in whole kronor.
- The buy now price is not needed, but if there is one it must be higher than the starting price.
- The auction starts right away.

**Place a bid**

- You must be logged in.
- You cannot bid on your own auction.
- You cannot bid when the auction has ended.
- A bid placed exactly at the end time is too late.
- Two bids of the same amount are not allowed, because a new bid must be 1000 kr higher. The first one saved wins.
- If several people bid at the same time, the bids are checked one at a time. Only one of the same amount is accepted, the others get `400`.
- The bid must be in whole kronor and more than 0.
- The maximum bid is 9,999,999,999 kr, the largest whole-kronor value that fits the bid database column.
- The first bid must be at least as big as the starting price.
- Every new bid must be at least 1000 kr higher than the highest bid.
- You cannot bid when the auction has been bought with buy now.

**Buy now**

- You must be logged in.
- You cannot buy your own auction.
- The auction must have a buy now price.
- You cannot buy when the auction has ended.
- Buy now closes when the highest bid is the same as or higher than the buy now price.
- An auction can only be bought once. If two people buy at the same time, one gets the car and the other gets `409 Conflict`.

**Result**

- An auction is ongoing until its end time, or until someone buys it with buy now.
- The highest bid is the current price. When the auction has ended, the highest bidder wins.
- If the auction was bought with buy now, the buyer wins.
- If nobody has bid, there is no winner.
- If there is only one bid, that bidder wins.

All times are saved in UTC. Send `endTime` like this: `2030-01-01T12:00:00Z`.

## Authentication and security

- Missing authentication and security columns are added automatically on startup without deleting existing user data. See [Database migration](#database-migration).
- Passwords are hashed using ASP.NET Core Identity's password hasher. Passwords and password hashes are not returned by the authentication or administrator endpoints.
- Authentication uses ASP.NET Core Cookie Authentication and server-side session validation. The `SimpleAuctions.Session` cookie is HTTP-only, uses SameSite Strict and requires HTTPS outside Development. Sessions have a 30-minute sliding expiration.
- Successful login generates a new session ID and revokes the previous session presented by the client, if one exists. Logout also revokes the current session ID.
- CSRF protection uses ASP.NET Core Antiforgery. Unsafe requests, including registration, login and logout, require an `X-CSRF-TOKEN` header and the matching `SimpleAuctions.Csrf` cookie.
- Login is limited to five requests per IP address per minute. Further requests return `429 Too Many Requests`.
- Five failed password attempts lock an account for 15 minutes. A successful login resets the failed attempt counter when access is allowed.
- Administrators can list users, block regular users with a reason and unblock them. Unauthenticated requests return `401`; regular users attempting administrator actions receive `403`.
- Blocking an account invalidates its existing sessions. Unblocking does not restore old sessions; the user must log in again.
- Security events are stored in `audit_logs` with UTC timestamps: `LOGIN_SUCCEEDED`, `LOGIN_FAILED`, `ACCOUNT_LOCKED`, `USER_BLOCKED`, `USER_UNBLOCKED`, `SESSION_REVOKED` and `LOGOUT`. Audit records do not store passwords or session cookies.

### CSRF protection for API clients

Before sending an unsafe HTTP request (for example POST, PUT, PATCH or DELETE):

1. Send `GET /api/auth/csrf`.
2. Keep the `SimpleAuctions.Csrf` cookie returned by the API.
3. Read the `token` value from the JSON response.
4. Send that value in the `X-CSRF-TOKEN` header and include the matching cookie in the next request.
5. Include the authentication cookie when authentication is required.

Obtain a fresh token after login or logout, as the token must match the current authentication context. Missing or invalid tokens and missing matching cookies are rejected with `400 Bad Request` when the request reaches CSRF validation. A valid CSRF token does not replace authentication or authorization.

The main Postman collection handles token retrieval automatically.

See [Documentation/Security.md](Documentation/Security.md) for implementation details and current limitations.

## Endpoints

| Method | Address | What it does | Login |
| --- | --- | --- | --- |
| GET | `/` | Checks that the API is running | No |
| GET | `/api/auth/csrf` | Obtain a CSRF request token and matching cookie | No |
| POST | `/api/users` | Register a user | No |
| GET | `/api/users/{id}` | Show your own user | Yes |
| POST | `/api/auth/login` | Log in | No |
| GET | `/api/auth/login` | Show who is logged in | Yes |
| DELETE | `/api/auth/login` | Log out | No |
| GET | `/api/auth/admin` | Check if you are admin | Admin |
| GET | `/api/admin/users` | List registered users | Admin |
| PATCH | `/api/admin/users/{id}/block` | Block a user with a reason | Admin |
| PATCH | `/api/admin/users/{id}/unblock` | Unblock a user | Admin |
| GET | `/api/auctions` | List auctions, with filters and sorting | No |
| GET | `/api/auctions/mine` | List your own auctions | Yes |
| GET | `/api/auctions/bidded` | List auctions you have bid on | Yes |
| GET | `/api/auctions/{id}` | Show an auction with bids and result | No |
| POST | `/api/auctions` | Create an auction | Yes |
| GET | `/api/auctions/{id}/bids` | List bids, highest first | No |
| POST | `/api/auctions/{id}/bids` | Place a bid | Yes |
| POST | `/api/auctions/{id}/buy-now` | Buy the auction at the buy now price | Yes |
| GET | `/api/auctions/{id}/images` | List images | No |
| GET | `/api/auctions/{id}/images/{imageId}` | Get one image | No |
| POST | `/api/auctions/{id}/images` | Upload an image (PNG or JPEG, max 5 MB) | Seller |

Unsafe HTTP methods require CSRF validation even when the Login column says No. See [CSRF protection for API clients](#csrf-protection-for-api-clients).

### Filters and sorting

You can add these to the address of `GET /api/auctions`:

| Parameter | Example | What it does |
| --- | --- | --- |
| `search` | `?search=volvo` | Searches in name and car model |
| `transmission` | `?transmission=manual` | Gearbox |
| `fuelType` | `?fuelType=petrol` | Fuel |
| `maxPrice` | `?maxPrice=500000` | Only auctions where the price is at most this |
| `active` | `?active=true` | `true` = ongoing, `false` = ended |
| `sort` | `?sort=price` | Sort by `endtime`, `price`, `name`, `year` or `mileage` |
| `order` | `?order=desc` | `asc` = ascending (default), `desc` = descending |

### Examples

The examples below show request bodies. Obtain a CSRF token and include the required cookies and header before sending these requests. The credentials shown are examples only.

Register or log in:

```json
{ "email": "seller@example.test", "password": "DemoPassword123!" }
```

Block a user (administrator only):

```json
{ "reason": "Violation of auction rules." }
```

Create an auction:

```json
{
  "name": "Volvo PV444",
  "endTime": "2030-01-01T12:00:00Z",
  "carModel": "Volvo PV444",
  "modelYear": 1955,
  "mileageKm": 120000,
  "transmission": "manual",
  "fuelType": "petrol",
  "description": "Original condition.",
  "color": "black",
  "startingPrice": 100000,
  "buyNowPrice": 250000
}
```

Place a bid:

```json
{ "amount": 101000 }
```

Examples of how to upload images are in [AuctionImages.http](AuctionImages.http). Include a valid CSRF token and matching cookie when uploading images; older HTTP examples may need to be adapted.

## Project folders

| Folder or file | What is in it |
| --- | --- |
| `Program.cs` | Starts the API and connects everything |
| `Endpoints/` | Receives the requests and sends back responses |
| `Repositories/` | SQL queries against the database |
| `Middleware/` | Validates authenticated sessions and CSRF tokens |
| `Security/` | Cookie authentication, session ID rotation and session revocation |
| `Rules/BidRules.cs` | The bid rules, which can be tested without a database |
| `Models/` | User, auction, bid, buy now and images |
| `DTOs/` | Request and response data; passwords are accepted for authentication but are not returned |
| `Database/` | SQL scripts, test data and sample images |
| `Database/DatabaseMigrator.cs` | Automatic authentication and security schema migration on startup |
| `Database/migrations/` | Previous manual security schema migration scripts (if retained) |
| `SimpleAuctions.Tests/` | The xUnit tests |
| `postman/` | The Postman tests |
| `Documentation/` | Design, architecture and class diagram |

## Not done yet and risks

- **Admin** can list, block and unblock users. Cancelling an auction as an administrator is not implemented.
- **Login and scaling:** active session IDs and IP-based rate-limit counters are kept in application memory. A restart invalidates active sessions and resets rate-limit counters. Users must log in again. Account lockouts, administrator blocks and session versions remain in MySQL. Multiple API instances would need shared session storage and coordinated rate limiting.
- **Security:** session ID rotation, CSRF protection, rate limiting and account lockout are implemented and covered by local tests. Deployment behind a reverse proxy requires careful configuration of trusted forwarded headers. Audit retention and monitoring remain future improvements.
- **Testing and CI:** the updated automated Postman collections have passed locally in separate runs. The security collection still needs CI integration, and the exploratory collection requires manual verification.
- **Database migration:** automatic authentication-related migrations require schema modification permissions. Concurrent migrations from multiple API instances are not coordinated; start one instance at a time when upgrading the database. A separate migration account is a future improvement.
- **Mac:** AirPlay also uses port 5000. If you get `403 Forbidden` with an empty response and the header `Server: AirTunes`, turn off AirPlay Receiver in System Settings.

## Team

> **TODO:** Write who did what.

| Name | GitHub | What they did |
| --- | --- | --- |
| | | |
