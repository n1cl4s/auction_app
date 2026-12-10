# Test database and sample sellers

The automated tests use fresh, isolated MySQL containers and create their own data. The optional [sample car script](../Database/car-test-data.sql) is for a separate test database and is not run automatically.

## Test database isolation

The project uses different database environments for different types of testing.

| Environment | Purpose |
| --- | --- |
| xUnit and Testcontainers | Automated unit and integration testing |
| Dedicated Postman database | Automated API and security testing |
| Local development database | Development and manual exploratory testing |

The integration tests create their own MySQL containers. They do not require a manually configured test database and do not modify the regular development database.

Postman and exploratory tests should use a separate database because they create users, auctions, bids and security audit records.

Never run destructive reset scripts or disposable security tests against a production database.

## Set up the database in Docker

From the repository root in Git Bash, pass the name of an existing, running MySQL container:

```bash
bash Database/setup-docker.sh CONTAINER_NAME
```

The script prompts for the container's MySQL root password and runs `car-auctions.sql`. It creates `simple_car_auctions` and its tables if they do not already exist. It does not reset data, migrate existing tables, create the API's MySQL account, or change the automated test pipeline. Use only a local, isolated test container. The password is passed to the MySQL process through an environment variable; container administrators can inspect it while the command runs.

After creating a seller through the API, optionally run the script with that seller's ID:

```bash
bash Database/setup-docker.sh CONTAINER_NAME SELLER_ID
```

The script checks that the seller exists and asks for confirmation before adding the eleven sample auctions. Each confirmed run adds another copy. Images are not included. See the root [README](../README.md) for configuring the API database account and connection.

## Database permissions

The API should use a dedicated database account rather than the MySQL root account.

The account requires normal data access permissions and the schema permissions needed by the automatic security migration.

Example configuration:

```sql
GRANT SELECT, INSERT, UPDATE, DELETE
ON simple_car_auctions.*
TO 'auctionuser'@'%';

GRANT CREATE, ALTER
ON simple_car_auctions.*
TO 'auctionuser'@'%';
```

The database account must already exist before applying these grants.

Additional privileges may be required for specific database objects or schema changes.

Keep permissions restricted to the intended application database.

Database passwords and connection strings containing credentials must not be committed to source control.

See the [README](../README.md) for database setup and connection configuration.

## Automatic database migration

The API runs `Database/DatabaseMigrator.cs` during startup, before accepting requests.

The migration checks the existing `users` table and adds missing authentication and security columns.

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

It also adds the `start_time` column to an existing `auctions` table. Old auctions get the current UTC time as start time, so they are active right away.

The migration also creates the `audit_logs` table if it does not already exist.

Existing user records and existing column values are preserved.

The migration is designed to be idempotent and can run repeatedly without adding duplicate columns.

Concurrent migrations are serialized using a database-specific MySQL advisory lock (`GET_LOCK`). Application instances wait up to 30 seconds to acquire the lock before applying schema changes. The lock is released using `RELEASE_LOCK` in a `finally` block on the same database connection.

Regression tests verify that eight concurrent migrations complete successfully and that a migration waits while another connection holds the advisory lock.

The database and base application schema must already exist. The migration does not replace the initial database creation script.

Always back up existing data before applying schema changes.

Do not run the destructive reset script to upgrade an existing database.

### Migration verification

`SimpleAuctions.Tests/DatabaseMigrationTests.cs` verifies automatic migration using a separate MySQL container with a legacy user schema.

The test verifies:

- Missing security columns are added.
- Existing user data is preserved.
- The audit log table is created.
- Repeated application startup succeeds without duplicate columns.
- An old `auctions` table gets `start_time`, and the old auction keeps its data.

Run the migration test separately:

```bash
dotnet test SimpleAuctions.slnx --filter FullyQualifiedName~DatabaseMigrationTests
```

## Create test users

Register test users through `POST /api/users`.

The registration endpoint automatically hashes passwords before storing them in the database.

Unsafe API requests require CSRF protection.

Before registration:

1. Request a token through `GET /api/auth/csrf`.
2. Preserve the returned `SimpleAuctions.Csrf` cookie.
3. Include the request token in the `X-CSRF-TOKEN` header.
4. Send the registration request with the corresponding cookie.

Example registration body:

```json
{
  "email": "seller@example.test",
  "password": "ExampleTestPassword123!"
}
```

Use disposable test credentials and never reuse production passwords.

The main Postman collection handles CSRF tokens automatically.

## Create a test administrator

Register a dedicated test user through the API before assigning administrator privileges.

Connect to the intended test database and run:

```sql
UPDATE users
SET is_admin = TRUE
WHERE email = 'admin-postman@example.test';
```

Verify the account:

```sql
SELECT id,
       email,
       is_admin,
       is_blocked,
       failed_login_attempts,
       lockout_end
FROM users
WHERE email = 'admin-postman@example.test';
```

The account must have administrator privileges and must not be blocked or temporarily locked.

Administrator privileges are assigned by an authorized database operator. There is no public API endpoint for promoting users.

Use this account only for testing.

See [postman/README.md](../postman/README.md) for instructions on running the administrator security tests.

## Load the sample cars

1. Create a test database using [car-auctions.sql](../Database/car-auctions.sql), separate from any production database.
2. Connect the API to that test database and create a test user with `POST /api/users`, including a valid CSRF token and cookie. Note the user ID in the response.
3. Connect your SQL client to the same test database. Set the following variable in the SQL session, replacing `1` with the actual test user ID:

   ```sql
   SET @sample_seller_id = 1;
   ```

4. Run `car-test-data.sql` in that same SQL session. The variable is used only by the SQL script; it assigns that user as seller for the sample auctions.

Use a separate test user as the buyer when testing bids. Different sellers are useful for testing multiple-user scenarios, but one seller is enough for the sample data.

For auctions created through the API, the seller is taken from the authenticated session, not from `@sample_seller_id`.

The API accepts and returns structured model year, mileage in kilometers, transmission, fuel type, description, color, starting price and Buy Now price.

The sample descriptions retain their original Swedish mil values, converted to kilometers in the `mileage_km` column.

Auction images can be uploaded by the seller and read publicly through the API.

Buy Now persistence is available in the repository; the REST endpoint awaits the separate auction-rules implementation.

See [Test.md](Test.md) for image import instructions and how to run the automated tests.

## Troubleshooting

| Problem | Possible cause | Solution |
| --- | --- | --- |
| MySQL access denied | Incorrect database credentials | Verify the database username and password |
| ALTER command denied | Missing migration permissions | Grant the required ALTER permission to the intended database account |
| CREATE command denied | Missing migration permissions | Grant the required CREATE permission |
| API cannot connect | Incorrect database host, port or container configuration | Verify the connection string and Docker port mapping |
| Registration returns 400 | Invalid input or missing CSRF protection | Verify the request body, token and matching cookie |
| Administrator login returns 401 | Incorrect credentials, blocked account or temporary lockout | Verify the test administrator account |
| Login returns 429 | Login rate limit exceeded | Allow at least 61 seconds without login requests |

## Related documentation

- [Project README](../README.md)
- [Test documentation](Test.md)
- [Authentication and security](Security.md)
- [Postman tests](../postman/README.md)
