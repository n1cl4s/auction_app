# MalmoCodeLab Auction

This is an API for car auctions. It is built with C# and .NET 10 and saves everything in a MySQL database. We made it in the course **Test, integration, leverans** (MAI26MA), and we started from [WeeHorse/simple-auctions](https://github.com/WeeHorse/simple-auctions).

A seller puts up a car with a starting price and can also set a buy now price. Buyers place bids, and every new bid must be at least 1000 kr higher than the last one. When the time is up, the highest bid wins.

## Contents

- [What you need](#what-you-need)
- [Getting started](#getting-started)
- [Database migration](#database-migration)
- [Running the tests](#running-the-tests)
- [Test database and test data](#test-database-and-test-data)
- [Deployed API](#deployed-api)
- [Auction rules](#auction-rules)
- [Frontend features](#frontend-features)
- [Authentication and security](#authentication-and-security)
- [Endpoints](#endpoints)
- [Project folders](#project-folders)
- [Not done yet and risks](#not-done-yet-and-risks)
- [Team](#team)

More documentation (shared guides are in `Documentation/`; Postman-specific instructions are next to the collections):

| File | What it is about |
| --- | --- |
| [Documentation/LocalDemo.md](Documentation/LocalDemo.md) | Simple local setup and Postman demonstration |
| [Documentation/Design.md](Documentation/Design.md) | How the system is built |
| [Documentation/Frontend.md](Documentation/Frontend.md) | Frontend, UI/UX, setup and integration testing |
| [Documentation/Api.md](Documentation/Api.md) | All endpoints, filters, CSRF usage and request examples |
| [Documentation/AuctionRules.md](Documentation/AuctionRules.md) | Rules for auctions, bids, buy now and results |
| [Documentation/class-diagram.md](Documentation/class-diagram.md) | Class diagram |
| [Documentation/TestPlan.md](Documentation/TestPlan.md) | Test strategy, quality assurance and test-driven development |
| [Documentation/ManualTesting.md](Documentation/ManualTesting.md) | Manual and exploratory testing, observations and results |
| [Documentation/CI.md](Documentation/CI.md) | CI checks and how to review their results |
| [Documentation/DefinitionOfDone.md](Documentation/DefinitionOfDone.md) | Shared quality criteria for task completion and project delivery |
| [Documentation/Test.md](Documentation/Test.md) | The automated tests |
| [Documentation/DatabaseTest.md](Documentation/DatabaseTest.md) | Sample cars and images for the test database |
| [postman/README.md](postman/README.md) | Our Postman tests and how to run them |
| [Documentation/Security.md](Documentation/Security.md) | Authentication and security features |

## What you need

- .NET 10 SDK
- Docker (for the database and for the tests)
- MySQL 8.4, we run it in Docker
- Postman if you want to test the API by hand
- Node.js and npm if you want to run the Postman tests with Newman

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
- Adds the `start_time` column to an existing `auctions` table. Old auctions get the current UTC time, so they are active right away.
- Creates the `audit_logs` table if it does not exist.
- Preserves existing data and values in columns that already exist.
- Can be run repeatedly without adding duplicate columns or resetting existing values.

The database and the base tables must already exist. For a new installation, first run `Database/car-auctions.sql` as described above. The migration only covers the security columns, `auctions.start_time` and `audit_logs`. It does not create the car columns or the bid, image and buy now tables. The migration is tested in [Documentation/Test.md](Documentation/Test.md#automatic-database-migration).

## Running the tests

### xUnit tests

Start Docker and run this in the project folder:

```bash
dotnet test SimpleAuctions.slnx
```

The tests start their own MySQL container, so your normal database is not touched. Test list, filters for single test classes and code coverage are in [Documentation/Test.md](Documentation/Test.md).

### Postman tests

Start the API against a dedicated test database, then run the collections with Newman or in Postman. Instructions, administrator setup, rate-limit pauses and troubleshooting are in [postman/README.md](postman/README.md).

## Test database and test data

- For **the automated xUnit tests** you do not need to prepare anything. They create their own database.
- For **Postman tests**, use a dedicated test database. The administrator tests require a test administrator.
- When you **test by hand** you use your local database. If you want the eleven sample cars and their images, follow [DatabaseTest.md](Documentation/DatabaseTest.md). Only put test data in a database that is meant for testing.

## Deployed API

The API runs on Render: <https://auction-app-wdol.onrender.com>. Check that it answers at [/health](https://auction-app-wdol.onrender.com/health).

## Auction rules

The main rules:

- Sellers must be logged in. The starting price is at least 1000 kr in whole kronor, and the buy now price (optional) must be higher and also in whole kronor. An optional start time lets an auction start later; nobody can bid or buy before it has started.
- Every new bid must be at least 1000 kr higher than the highest bid. The first bid must be at least the starting price. You cannot bid on your own auction or after it has ended.
- Buy now ends the auction at once and the buyer wins. If two people buy at the same time, one gets `409 Conflict`.
- When the auction has ended, the highest bidder wins. If nobody has bid, there is no winner.
- All times are saved in UTC, for example `2030-01-01T12:00:00Z`.

All details are in [Documentation/AuctionRules.md](Documentation/AuctionRules.md).

## Frontend features

The responsive auction UI includes:

- **My Bids:** Shows auctions you have placed bids on, including your latest bid and your highest bid.
- **My Auctions:** Shows auctions you have created.
- **Buy Now:** The buy now price is displayed on auction cards and auction detail pages whenever a price has been set. The buy now button is only available when the purchase is allowed.
- **Create Auction:** Transmission and Fuel Type use dropdown lists instead of free-text fields.

Supported vehicle options:

| Field | Allowed values |
|---|---|
| Transmission | Manual, Automatic |
| Fuel Type | Petrol, Diesel, Electric, Hybrid, LPG, Other |

Both fields are optional. The API validates the submitted values and rejects unsupported options.

See [Documentation/Frontend.md](Documentation/Frontend.md) for frontend setup, integration and testing details.


## Authentication and security

- Passwords are hashed with ASP.NET Core Identity's password hasher and are never returned by the API.
- Login uses an HTTP-only session cookie with server-side validation and a 30-minute sliding expiration. A new session ID is created at login.
- Unsafe requests (POST, PUT, PATCH, DELETE) need a CSRF token. See [CSRF protection for API clients](Documentation/Api.md#csrf-protection-for-api-clients).
- Login is limited to five requests per IP address per minute (`429`). Five failed password attempts lock the account for 15 minutes.
- Administrators can list, block and unblock users. Security events are saved in `audit_logs`.
- Missing security columns and `start_time` are added automatically on startup. See [Database migration](#database-migration).

See [Documentation/Security.md](Documentation/Security.md) for implementation details and current limitations.

## Endpoints

| Method | Address | What it does | Login |
| --- | --- | --- | --- |
| GET | `/` | Checks that the API is running | No |
| POST | `/api/users` | Register a user | No |
| POST | `/api/auth/login` | Log in | No |
| GET | `/api/auctions` | List auctions, with filters and sorting | No |
| GET | `/api/auctions/{id}` | Show an auction with bids and result | No |
| POST | `/api/auctions` | Create an auction | Yes |
| POST | `/api/auctions/{id}/bids` | Place a bid | Yes |
| POST | `/api/auctions/{id}/buy-now` | Buy the auction at the buy now price | Yes |

See [Documentation/Api.md](Documentation/Api.md) for all endpoints, filters and sorting, CSRF usage and example request bodies.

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
| `Database/DatabaseMigrator.cs` | Automatic schema migration on startup (security columns, `start_time`, `audit_logs`) |
| `Database/legacy-simple-auctions.sql` | Old schema from the original simple-auctions project. Not used by the API |
| `SimpleAuctions.Tests/` | The xUnit tests |
| `postman/` | The Postman tests |
| `prototypes/auction-ui/` | Responsive frontend prototype and integration tests |
| `Documentation/` | Design, architecture and class diagram |

## Not done yet and risks

- **Admin** can list, block and unblock users. Cancelling an auction as an administrator is not implemented.
- **Login and scaling:** active session IDs and IP-based rate-limit counters are kept in application memory. A restart invalidates active sessions and resets rate-limit counters. Users must log in again. Account lockouts, administrator blocks and session versions remain in MySQL. Multiple API instances would need shared session storage and coordinated rate limiting.
- **Security:** session ID rotation, CSRF protection, rate limiting and account lockout are implemented and covered by local tests. Deployment behind a reverse proxy requires careful configuration of trusted forwarded headers. Audit retention and monitoring remain future improvements.
- **Testing and CI:** the updated automated Postman collections have passed locally in separate runs. The security collection is integrated into CI using Newman, with a 61-second pause before each folder to respect the login rate limit. The exploratory collection requires manual verification.
- **Database migration:** automatic authentication-related migrations require schema modification permissions. Concurrent migrations from multiple API instances are serialized using a database-specific MySQL advisory lock (GET_LOCK), with a 30-second acquisition timeout. The lock is released using RELEASE_LOCK in a finally block on the same connection. A separate migration account is a future improvement.
- **Mac:** AirPlay also uses port 5000. If you get `403 Forbidden` with an empty response and the header `Server: AirTunes`, turn off AirPlay Receiver in System Settings.

## Team

| Name | GitHub | What they did |
| --- | --- | --- |
| Alice Ahlquist | Chocolatesand14 | Admin role, login security (rate limiting, account lockout, sessions, CSRF), audit log, security tests and the web interface |
| Christoffer Nilsson | Mr-Christoffer | Own auctions, filtering and sorting, mock tests and the code coverage report |
| hadi | hadibahaulddin | CI pipeline, Postman tests, test plan, class diagram and README |
| Niclas Carlzon | n1cl4s | Bidding rules, buy now, start price, start time, status filter, my bids and deploy to Render |
| Sofia Uhrbom | sofiauhrbom73 | Database, car data and images, integration tests, manual testing, design documentation and code formatting rules |
