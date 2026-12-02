# Test database and sample sellers

The automated tests use a fresh, isolated MySQL container and create their own data. The optional [sample car script](../Database/car-test-data.sql) is for a separate test database and is not run automatically.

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

## Load the sample cars

1. Create a test database using [car-auctions.sql](../Database/car-auctions.sql), separate from any production database.
2. Connect the API to that test database and create a test user with `POST /api/users`. Note the user ID in the response.
3. Connect your SQL client to the same test database. Set the following variable in the SQL session, replacing `1` with the actual test user ID:

   ```sql
   SET @sample_seller_id = 1;
   ```

4. Run `car-test-data.sql` in that same SQL session. The variable is used only by the SQL script; it assigns that user as seller for the sample auctions.

Use a separate test user as the buyer when testing bids. Different sellers are useful for testing multiple-user scenarios, but one seller is enough for the sample data.

For auctions created through the API, the seller is taken from the logged-in session, not from `@sample_seller_id`. The API accepts and returns structured model year, mileage in kilometers, transmission, fuel type, description, color, starting price and Buy Now price. The sample descriptions retain their original Swedish mil values, converted to kilometers in the `mileage_km` column. Auction images can be uploaded by the seller and read publicly through the API. Buy Now persistence is available in the repository; the REST endpoint awaits the separate auction-rules implementation.

See [Test.md](Test.md) for image import instructions and how to run the automated tests.
