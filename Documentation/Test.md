# Tests

## What is an `.slnx` file?

An `.slnx` file is a .NET solution file in XML format. It groups related projects but does not contain their source code. It is a newer alternative to the older `.sln` format.

[SimpleAuctions.slnx](../SimpleAuctions.slnx) includes two projects:

- [SimpleAuctions.csproj](../SimpleAuctions.csproj): the API.
- [SimpleAuctions.Tests.csproj](../SimpleAuctions.Tests/SimpleAuctions.Tests.csproj): the test project, which references the API project.

The command `dotnet test SimpleAuctions.slnx` builds the projects and runs the tests in the solution.

For the team's proposed quality-assurance workflow, including test-driven development and regression tests, see the [test plan](TestPlan.md#shared-quality-assurance-and-development-workflow).

## Running the tests

You need the .NET 10 SDK and a working Docker installation. Start Docker, then run this command in Bash from the project root:

```bash
dotnet test SimpleAuctions.slnx
```

The integration tests use xUnit and Testcontainers. They start a separate MySQL 8.4 container; Docker may need to download the image the first time. The empty test database is created using [Database/car-auctions.sql](../Database/car-auctions.sql). The tests call the API through a test server and do not use your regular database.

The tests in the shared API test collection do not run in parallel with one another. Tests that use the database reset fixture clear the test data between runs. The database migration test uses its own container with a legacy schema. The test containers are removed when the tests finish under normal cleanup conditions.

### Running specific test classes

```bash
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~UserAuthenticationTests
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~AdminUserManagementTests
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~AuditLoggingTests
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~CsrfProtectionTests
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~DatabaseMigrationTests
```

These commands are useful when investigating a failure or working on a specific feature. Run the entire solution before considering the changes ready for review.

## Optional sample cars

[DatabaseTest.md](DatabaseTest.md) explains how to set up a test seller and load the sample data.

[Database/car-test-data.sql](../Database/car-test-data.sql) contains eleven sample auctions. It is not loaded by the automated tests. Run it only against a separate, isolated test database with the car-auction schema, never against a production database.

In your SQL client, connect to the test database and select an existing test user's ID. In the same SQL session, set the variable below, replacing `1` with that ID, then run `car-test-data.sql`:

```sql
SET @sample_seller_id = 1;
```

The script requires that user to exist and adds eleven rows each time it runs. The auctions end 30 days after the script is run. Each description includes model year, mileage, transmission and fuel; previously unspecified details are marked as examples. The supplied prices are stored as starting prices, and the Morris Minor has an example starting price. Buy Now prices remain empty.

### Optional sample images

The supplied [Ferrari image](../Database/sample-images/ferrari-812-superfast.png), [Mercedes image](../Database/sample-images/mercedes-benz-w128.png), [DeSoto image](../Database/sample-images/desoto-firesweep.jpg), [Buick image](../Database/sample-images/buick-special.jpg), [Pontiac image](../Database/sample-images/pontiac-streamliner.jpg), [Cadillac image](../Database/sample-images/cadillac-series-62.jpg), [Dodge image](../Database/sample-images/dodge.jpg), [Plymouth image](../Database/sample-images/plymouth-fury.jpg), [Chevrolet image](../Database/sample-images/chevrolet-impala-sport.jpg), [Ford Thunderbird image](../Database/sample-images/ford-thunderbird.jpg), and [Morris Minor image](../Database/sample-images/morris-minor.jpg) can be stored in MySQL with [car-test-image.sql](../Database/car-test-image.sql). After creating the sample auctions, run the following in the same SQL session connected to the isolated test database:

1. Find the appropriate auction ID in `auctions` and set `@sample_auction_id` to that ID.
2. Make the image available to the MySQL server and set `@sample_image_server_path` to its absolute server-side path.
3. Set `@sample_image_content_type` to `image/png` for the Ferrari or Mercedes, or `image/jpeg` for the other listed images.
4. Run `car-test-image.sql`.

Repeat these steps for each image. MySQL's `LOAD_FILE` requires the server to be able to read the file, the account to have the `FILE` privilege, and the path to meet the server's `secure_file_priv` restriction. A database in Docker cannot automatically see files on the host. A missing or unreadable file causes the insert to fail. The image script adds one row each time it runs.

## What the tests cover

The tests check behavior that is currently implemented:

1. **User creation and login:** The `POST /api/users` endpoint creates a user, an incorrect password is rejected, and the user can log in and log out. The creation response must not include the password hash.
2. **Creating and reading an auction:** An anonymous request is rejected, while a logged-in seller can create an auction. The auction can then be retrieved and appears in the list, with the expected name and no current price before the first bid.
3. **Invalid auction:** A blank name and an end time in the past each return `400 Bad Request`.
4. **Placing a bid:** A buyer places a bid that can be read back from bid history and appears as the auction's current price.
5. **Bid validation:** The current API enforces authentication, positive whole-krona bids, the starting price, a minimum raise of 1000 kr, and restrictions on bidding on one's own auction or an ended auction. See the bid tests and the [auction rules](AuctionRules.md) for the applicable rules.
6. **Car auction fields:** Model year, mileage, transmission, fuel type, description, color and prices are stored and returned by the API.
7. **Auction images:** The authenticated seller can upload an image; the public image list and download endpoint return its metadata and bytes. Anonymous uploads and unsupported content types are rejected.
8. **Buy Now persistence:** The repository can store and retrieve a purchase record. Purchase eligibility rules and a public REST endpoint are not covered by this persistence test.
9. **Test database reset:** Data in the car-auction, image, purchase, bid and user tables can be removed between tests.
10. **Auction discovery:** The API tests cover listing, filtering, sorting and retrieving the seller's own auctions.
11. **Authentication and security:** The security tests described below verify account protection, administrator operations, session management, audit logging, CSRF validation and database migration.

### Unit and integration test overview

| Test file | Main purpose |
| --- | --- |
| `BidRulesTests.cs` | Bid rules without a database |
| `UserRoleTests.cs` | Default user role |
| `TestDatabaseTests.cs` | Database reset and Buy Now persistence |
| `AuctionApiTests.cs` | Auction creation, car fields and images |
| `AuctionListingTests.cs` | Own auctions, filtering and sorting |
| `BidApiTests.cs` | Bid placement and validation |
| `UserAuthenticationTests.cs` | Registration, authentication, authorization, login protection, session rotation and account protection |
| `AdminUserManagementTests.cs` | Administrator operations and session revocation |
| `AuditLoggingTests.cs` | Security audit records in the database |
| `CsrfProtectionTests.cs` | CSRF token validation |
| `DatabaseMigrationTests.cs` | Automatic schema migration (security columns, `start_time`, `audit_logs`, locking) |

## Security integration tests

### Authentication and account protection

`UserAuthenticationTests.cs` covers authentication, authorization, rate limiting and account lockout. It also checks that a successful login issues a new session and that the previous session presented by the client can no longer be reused.

### Account protection regression tests

- `Registration_ShouldStoreHashedPassword` verifies that passwords are stored as hashes rather than plain text and that password verification accepts the correct password and rejects an incorrect password.
- `LoginAndProfile_ShouldNotExposeSensitiveData` verifies that registration, login and profile user objects contain only the user ID and email address.
- `BlockedUser_ShouldNotAccessOwnProfile` verifies that a blocked user cannot retrieve their own profile using a previously valid session.

Local verification on 10 December 2026: all 123 tests passed.

### Administrator management and session revocation

`AdminUserManagementTests.cs` covers listing, blocking and unblocking users, access restrictions, and invalidation of previous sessions. Unblocking an account must not restore an invalidated session. The user must authenticate again.

### Audit logging

`AuditLoggingTests.cs` verifies security events stored in the database. Audit records are inspected directly by the integration tests rather than through a public audit endpoint.

### CSRF protection

`CsrfProtectionTests.cs` verifies the logout endpoint with a missing, invalid or valid CSRF token. Rejected logout requests preserve a valid session, while a successful logout invalidates it.

`CsrfTokenHandler.cs` is a test helper that automatically obtains a token and includes it with unsafe requests. The shared `AuctionApiFixture` uses the handler by default. Explicit CSRF tests can disable automatic token handling using `fixture.CreateClient(false)`. The handler also preserves explicitly supplied CSRF headers, which allows tests to exercise specific security scenarios.

The Postman security collection additionally verifies registration and login with valid tokens, rejection of missing or invalid tokens on registration, and rejection of a valid logout token when its matching antiforgery cookie is missing.

### Automatic database migration

`DatabaseMigrationTests.cs` starts the API against a legacy database containing an existing user and verifies that:

- The eight required authentication and security columns are added to the `users` table.
- The `audit_logs` table is created.
- An old `auctions` table gets `start_time`, and the old auction keeps its data.
- Existing user data is preserved.
- Starting the API a second time does not attempt to add duplicate columns.
- Concurrent migrations finish without errors, and a migration waits for an existing lock.

This test uses a separate MySQL Testcontainer and does not upgrade the developer's local database.

See [Security.md](Security.md) for details about the security rules and current limitations.

## Code coverage

Code coverage measures how much of the application code is executed while the tests run. Line coverage shows which executable lines were reached, and branch coverage shows which decision paths were exercised.

High coverage does not guarantee that the application is free of bugs or that its security controls are complete. Meaningful assertions and negative test cases are still necessary.

### Collect coverage

Run this command from the project root with Docker running:

```bash
dotnet test SimpleAuctions.slnx --collect:"XPlat Code Coverage"
```

The Coverlet data collector produces a Cobertura XML report, normally located at:

```text
SimpleAuctions.Tests/TestResults/<run-id>/coverage.cobertura.xml
```

Use the path printed by the test run to locate the report. The run ID changes for each execution. The command assumes the test project has the `coverlet.collector` package installed.

To locate existing Cobertura reports in Git Bash:

```bash
find SimpleAuctions.Tests/TestResults -name 'coverage.cobertura.xml'
```

### Interpreting the results

Review line and branch coverage separately. Pay particular attention to security-sensitive paths, including unsuccessful authentication, denied authorization, blocked and revoked sessions, invalid CSRF requests and migration behavior.

### Historical code coverage results

These are historical local coverage results, not necessarily the current coverage. The results were recorded on 6 December 2026; the baseline was measured on 3 December 2026, before the mock tests were added. Both runs used the full xUnit suite with all tests passing (76 tests before, 80 after).

| Metric | Before (3 Dec) | After (6 Dec) | Change |
| --- | ---: | ---: | ---: |
| Line coverage | 92.53% (1499/1620) | 93.21% (1511/1621) | +0.68 pp |
| Branch coverage | 83.27% (488/586) | 83.78% (491/586) | +0.51 pp |
| `AdminEndpoints` line coverage | 72.18% | 79.47% | +7.29 pp |
| `AdminEndpoints` branch coverage | 56.8% (25/44) | 63.6% (28/44) | +3 branches |

Percentages are taken from the reported `line-rate` and `branch-rate` values. The abbreviation `pp` means percentage points. Branches inside the endpoint lambdas are reported by Coverlet as separate compiler-generated classes; the `AdminEndpoints` branch figures are the sum of those classes.

The 6 December results contained 110 uncovered lines and 95 uncovered branches. High coverage does not guarantee that the application is free of defects or security vulnerabilities.

### Latest recorded code coverage

Measured on 11 December 2026 with Coverlet, on the PR #55 branch. All 180 tests passed. This was before the web interface (PR #56) was merged.

| Metric | 10 Dec | 11 Dec |
| --- | ---: | ---: |
| Line coverage | 97.4% (1700/1745) | 100% (1775/1775) |
| Branch coverage, Coverlet | not recorded | 100% (624/624) |
| Branch coverage, ReportGenerator | 95.8% (391/408) | 100% (416/416) |

The 10 December figures come from ReportGenerator.

Use the Coverlet numbers in `coverage.cobertura.xml` (`branches-covered` and `branches-valid` on the second line). ReportGenerator leaves out the branches inside the endpoint lambdas, so its summary shows fewer branches. On 11 December it showed 100% while Coverlet counted 617 of 630; a code review of PR #55 found this.

To find the exact line of a branch that no test runs, collect the coverage in JSON format and look for `"Hits":0`:

```bash
dotnet test SimpleAuctions.slnx --collect:"XPlat Code Coverage;Format=json"
```

The report is available in [coverage/SummaryGithub.md](coverage/SummaryGithub.md) (readable on GitHub) and as an HTML report in [coverage/index.html](coverage/index.html) (open locally in a browser). To see current coverage, collect it again. The checked-in report was generated with ReportGenerator:

```bash
reportgenerator -reports:"<path to coverage.cobertura.xml>" -targetdir:Documentation/coverage -reporttypes:"Html;MarkdownSummaryGithub"
```

### Mocking

Most tests are integration tests that run against a real MySQL database in a Testcontainer. Some error paths cannot be reached that way, for example when the repository reports that a block or unblock did not update any row. To test those paths, `AdminEndpoints` depends on the `IUserRepository` interface instead of the concrete `UserRepository`, and [AdminEndpointsMockTests.cs](../SimpleAuctions.Tests/AdminEndpointsMockTests.cs) replaces it with a Moq mock through `CreateClientWithServices`. `GET /api/auth/login`, `GET /api/auth/admin` and `GET /api/users/{id}` use the interface too. [BlockedAdminTests.cs](../SimpleAuctions.Tests/BlockedAdminTests.cs) checks that a user who is blocked or deleted during a request gets `401`, and `MissingDataTests.MissingUserTest` checks that a deleted user gives `404`. The middleware normally stops such users first, so the mock is the only way to reach these checks.

| Test | Scenario | Expected result |
| --- | --- | --- |
| `BlockUser_ShouldReturnConflict_WhenRepositoryFailsToBlock` | Repository fails to block | `409 Conflict`, `BlockUserAsync` called once |
| `UnblockUser_ShouldReturnConflict_WhenRepositoryFailsToUnblock` | Repository fails to unblock | `409 Conflict`, `UnblockUserAsync` called once |
| `BlockUser_ShouldReturnForbidden_WhenTargetIsAdmin` | Admin tries to block another admin | `403 Forbidden`, `BlockUserAsync` never called |
| `BlockUser_ShouldReturnNotFound_WhenUserDoesNotExist` | Target user does not exist | `404 Not Found`, `BlockUserAsync` never called |

The tests still send real HTTP requests through the full middleware pipeline. Only the user repository used by the admin endpoints is mocked. The logged-in user is real, so authentication, session validation and CSRF protection are exercised as usual. `Verify` with `Times.Once` or `Times.Never` checks that the endpoint took the intended path, not only that it returned the expected status code.

## Postman and Newman tests

The Postman collections exercise the API over HTTP using a running application and a dedicated test database. They complement the xUnit tests and do not replace them.

| Collection | Purpose |
| --- | --- |
| `auction-api.postman_collection.json` | Automated API tests |
| `auction-security.postman_collection.json` | Automated security scenarios |
| `simple-auctions-exploratory.postman_collection.json` | Manual exploratory testing |

The main API collection automatically retrieves CSRF tokens before unsafe requests. The security collection tests CSRF validation explicitly and includes account protection and administrator scenarios.

Run the main collection in order. Run the security folders separately, allowing at least 61 seconds without login requests between runs because they share the IP-based login rate limit. Use a Newman script timeout of 90000 ms to accommodate the deliberate rate-limit pauses.

Full commands, test administrator setup and troubleshooting are documented in [postman/README.md](../postman/README.md).

### Local verification results

Recorded local Newman results are in [postman/README.md](../postman/README.md#local-verification-results). Newman assertions are individual checks and are not directly equivalent to xUnit test cases.

The updated exploratory collection still requires manual verification.

## Continuous integration

The project uses GitHub Actions to run the xUnit suite and the main and security Postman collections. The Postman job is skipped for documentation-only pull requests. See [CI.md](CI.md) for the pipeline and its results.

Local test results do not replace a successful CI run. Review the checks for each change; manual exploratory testing remains valuable alongside automated tests.

## Scope and limitations

The tests verify selected implemented behavior. They do not prove that every input, concurrent request or security scenario is handled correctly. In particular, test coverage must not be interpreted as a complete security assessment.

See [AuctionRules.md](AuctionRules.md) for the auction rules, [README.md](../README.md) for outstanding features, [Security.md](Security.md) for security limitations, and [postman/README.md](../postman/README.md) for HTTP test instructions.


