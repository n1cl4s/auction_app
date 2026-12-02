# MalmoCodeLab Auction

This is an API for car auctions. It is built with C# and .NET 10 and saves everything in a MySQL database. We made it in the course **Test, integration, leverans** (MAI26MA), and we started from [WeeHorse/simple-auctions](https://github.com/WeeHorse/simple-auctions).

A seller puts up a car with a starting price and can also set a buy now price. Buyers place bids, and every new bid must be at least 1000 kr higher than the last one. When the time is up, the highest bid wins.

## Contents

- [What you need](#what-you-need)
- [Getting started](#getting-started)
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
| [Test.md](Test.md) | The automated tests |
| [DatabaseTest.md](DatabaseTest.md) | Sample cars and images for the test database |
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

For an existing database created before the security changes, apply the missing scripts in `Database/migrations/` in order:

- `001-add-user-security.sql`
- `002-add-session-version.sql`
- `003-add-audit-logs.sql`

Back up existing data first. A fresh database created with `car-auctions.sql` already includes these changes; do not run the migrations again.

### 4. Create a user for the API

The API should not log in as root, so we create its own user:

```sql
CREATE USER 'auctionuser'@'%' IDENTIFIED BY 'your-password';
GRANT SELECT, INSERT, UPDATE, DELETE ON simple_car_auctions.* TO 'auctionuser'@'%';
```

Write `'%'` and not `'localhost'` when MySQL runs in Docker. Otherwise the API is not let in.

If the user already exists, change the password with:

```sql
ALTER USER 'auctionuser'@'%' IDENTIFIED BY 'your-password';
```

### 5. Connect the API to the database and start it

The password is saved with user-secrets, so it never ends up on GitHub.

```bash
dotnet user-secrets set "ConnectionStrings:AuctionDatabase" "Server=127.0.0.1;Port=3306;Database=simple_car_auctions;User ID=auctionuser;Password=your-password;"
dotnet run
```

Now the API runs on `http://localhost:5000`. Check that it answers:

```bash
curl http://localhost:5000/
```

### 6. Make someone admin (if you need it)

There is no endpoint for this. First register a user, then run this in the database:

```sql
UPDATE simple_car_auctions.users SET is_admin = TRUE WHERE email = 'admin@example.test';
```

## Running the tests

### xUnit tests

Start Docker and run this in the project folder:

```bash
dotnet test SimpleAuctions.slnx
```

The tests start their own MySQL container with an empty database, so your normal database is not touched. The database is emptied before every test, and the container is removed when the tests are done. You can read more in [Test.md](Test.md).

| Test file | Type of test | What it tests |
| --- | --- | --- |
| `BidRulesTests.cs` | Unit test | The bid rules, without a database |
| `UserRoleTests.cs` | Unit test | If a user is admin |
| `TestDatabaseTests.cs` | Integration test | The reset script and buy now against the test database |
| `UserAuthenticationTests.cs` | API test | Register, log in and out, admin, rate limiting and account lockout |
| `AdminUserManagementTests.cs` | API test | List, block and unblock users, and revoke old sessions |
| `AuditLoggingTests.cs` | Integration test | Security events recorded in the database |
| `AuctionApiTests.cs` | API test | Create auctions, car fields and images |
| `AuctionListingTests.cs` | API test | My auctions, filters and sorting |
| `BidApiTests.cs` | API test | Place bids, bid on own auction, minimum raise and starting price |
| `BuyNowApiTests.cs` | API test | Buy now, its error cases and the winner after a purchase |

### Postman tests

Start the API against a dedicated test database and run:

```bash
npx --yes newman run postman/auction-api.postman_collection.json --env-var baseUrl=http://localhost:5000 --timeout-script 90000
```

The main collection includes a 61-second pause for the login rate limit. The separate security collection tests account protection and administrator actions. Run its folders separately, with at least 61 seconds since the last login request before each run:

```bash
npx --yes newman run postman/auction-security.postman_collection.json --folder "Rate limiting and account lockout" --env-var baseUrl=http://localhost:5000 --timeout-script 90000
```

For the administrator folder, first register and promote a dedicated test administrator as described above. Supply its credentials through the `adminEmail` and `adminPassword` variables:

```bash
npx --yes newman run postman/auction-security.postman_collection.json --folder "Admin management and session revocation" --env-var baseUrl=http://localhost:5000 --env-var adminEmail=admin@example.test --env-var adminPassword='your-test-password' --timeout-script 90000
```

Local verification: 85 requests and 109 assertions passed across three Newman runs (0 failures). The security collection is not yet integrated into CI.

You can also import the file in Postman and choose **Run collection**. See [postman/README.md](postman/README.md).

## Test database and test data

- For **the automated xUnit tests** you do not need to prepare anything. They create their own database.
- For **Postman tests**, use a dedicated test database. The administrator tests require a test administrator.
- When you **test by hand** you use your local database. If you want the eleven sample cars and their images, follow [DatabaseTest.md](DatabaseTest.md). Only put test data in a database that is meant for testing.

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
- The bid must be in whole kronor and more than 0.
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

All times are saved in UTC. Send `endTime` like this: `2030-01-01T12:00:00Z`.

## Authentication and security

- Passwords are hashed using ASP.NET Core Identity's password hasher. Passwords and password hashes are not returned by the authentication or administrator endpoints.
- Authentication uses an HTTP-only session cookie with SameSite Strict and a secure cookie policy outside Development. Sessions have a 30-minute idle timeout.
- Login is limited to five requests per IP address per minute. Further requests return `429 Too Many Requests`.
- Five failed password attempts lock an account for 15 minutes. A successful login resets the failed attempt counter when access is allowed.
- Administrators can list users, block regular users with a reason and unblock them. Unauthenticated requests return `401`; regular users attempting administrator actions receive `403`.
- Blocking an account invalidates its existing sessions. Unblocking does not restore old sessions; the user must log in again.
- Security events are stored in `audit_logs` with UTC timestamps: `LOGIN_SUCCEEDED`, `LOGIN_FAILED`, `ACCOUNT_LOCKED`, `USER_BLOCKED`, `USER_UNBLOCKED`, `SESSION_REVOKED` and `LOGOUT`. Audit records do not store passwords or session cookies.

## Endpoints

| Method | Address | What it does | Login |
| --- | --- | --- | --- |
| GET | `/` | Checks that the API is running | No |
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
| GET | `/api/auctions/{id}` | Show an auction with bids and result | No |
| POST | `/api/auctions` | Create an auction | Yes |
| GET | `/api/auctions/{id}/bids` | List bids, highest first | No |
| POST | `/api/auctions/{id}/bids` | Place a bid | Yes |
| POST | `/api/auctions/{id}/buy-now` | Buy the auction at the buy now price | Yes |
| GET | `/api/auctions/{id}/images` | List images | No |
| GET | `/api/auctions/{id}/images/{imageId}` | Get one image | No |
| POST | `/api/auctions/{id}/images` | Upload an image (PNG or JPEG, max 5 MB) | Seller |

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

Examples of how to upload images are in [AuctionImages.http](AuctionImages.http).

## Project folders

| Folder or file | What is in it |
| --- | --- |
| `Program.cs` | Starts the API and connects everything |
| `Endpoints/` | Receives the requests and sends back responses |
| `Repositories/` | SQL queries against the database |
| `Middleware/` | Checks whether authenticated sessions are still valid |
| `Rules/BidRules.cs` | The bid rules, which can be tested without a database |
| `Models/` | User, auction, bid, buy now and images |
| `DTOs/` | What is sent in and out, never passwords |
| `Database/` | SQL scripts, test data and sample images |
| `Database/migrations/` | Security schema updates for existing databases |
| `SimpleAuctions.Tests/` | The xUnit tests |
| `postman/` | The Postman tests |
| `Documentation/` | Design, architecture and class diagram |

## Not done yet and risks

- **Buy now** is saved in the database, but there is no endpoint to buy yet.
- **Admin** can list, block and unblock users. Cancelling an auction as an administrator is not implemented.
- **Bids at the same time:** if two people bid at exactly the same time, both bids can be accepted.
- **Login:** sessions are kept in memory and disappear when the API restarts. Because of that you can get the error `CryptographicException: The payload was invalid` in the log after a restart. It is harmless, you just need to log in again.
- **Security:** login rate limiting and account lockout are implemented. SameSite cookies help mitigate CSRF, but dedicated CSRF protection is not implemented.
- **Mac:** AirPlay also uses port 5000. If you get `403 Forbidden` with an empty response and the header `Server: AirTunes`, turn off AirPlay Receiver in System Settings.

## Team

> **TODO:** Write who did what.

| Name | GitHub | What they did |
| --- | --- | --- |
| | | |
