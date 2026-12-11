# Run and demonstrate the auction API

This guide uses a **local test database**. It does not change the deployed API.

## Before you start

Install Docker Desktop, .NET 10 SDK, Git Bash and Postman. Open Git Bash in the project folder. Keep Docker Desktop running throughout the demo.

## 1. Start the database and API

The first time, create the local configuration file:

```bash
if [ ! -f .env.manual ]; then cp .env.manual.example .env.manual; fi
```

Open `.env.manual` in VS Code and replace both placeholders with your own **test-only** passwords. Use letters and numbers without spaces or special characters for this demo. Do not commit this file.

Start the separate MySQL database:

```bash
docker compose --env-file .env.manual -f compose.manual.yaml -p auction-manual up -d --wait
```

Start the API in the same terminal:

```bash
set -a; source .env.manual; set +a
export ConnectionStrings__AuctionDatabase="Server=127.0.0.1;Port=${MANUAL_MYSQL_PORT:-3308};Database=simple_car_auctions;User ID=auctionuser;Password=${MANUAL_MYSQL_PASSWORD};"
export ASPNETCORE_ENVIRONMENT=Development
dotnet run --no-launch-profile --urls http://localhost:5055
```

Leave this terminal open. Open [http://localhost:5055/health](http://localhost:5055/health) in a browser: an HTTP 200 response means the API is ready.

If you already created the database, keep its existing passwords in `.env.manual`; editing the file does not change passwords in an existing database.

## 2. Create a seller and add sample cars

In Postman, keep cookies enabled and use `localhost:5055` for every request. To send a POST request:

1. Send **GET** `http://localhost:5055/api/auth/csrf`.
2. Copy the `token` value from the response, without the quotation marks. Postman keeps the matching cookie.
3. On the POST request, add a header named `X-CSRF-TOKEN` with that value. Under **Body**, select **raw** and **JSON**.

Create a seller with **POST** `http://localhost:5055/api/users`:

```json
{
  "email": "seller-demo@example.test",
  "password": "DemoTest123!"
}
```

Expect **201 Created**. Write down the `id` in the response: this is the seller ID. If the email already exists, use a different test email.

Open a **second Git Bash terminal** in the project folder. Replace `SELLER_ID` with the ID from Postman:

```bash
bash scripts/seed-manual-auctions.sh SELLER_ID
```

Type `y` to confirm. The script adds 11 sample auctions and images. Each run adds another copy; the auctions end 30 days after they are added.

## 3. Show the auctions in Postman

Send **GET** `http://localhost:5055/api/auctions?status=active`.

Expect **200 OK** and a list of cars. Pick one and note its `id` and `startingPrice`. The newly added **Dodge** has a starting price of **78000** kr.

## 4. Log in as a buyer and place a bid

The seller cannot bid on their own auction, so create a different user. Repeat the CSRF steps above, then send **POST** `http://localhost:5055/api/users`:

```json
{
  "email": "buyer-demo@example.test",
  "password": "DemoTest123!"
}
```

Expect **201 Created**. Use a new email if this one already exists.

Get a fresh CSRF token and send **POST** `http://localhost:5055/api/auth/login` with the same buyer email and password as the JSON body. Expect **200 OK**; Postman keeps the login cookie.

Get **another fresh CSRF token** after login. Send **POST** `http://localhost:5055/api/auctions/ID/bids`, replacing `ID` with the selected auction ID. Add the token as the `X-CSRF-TOKEN` header and use this JSON body for a newly seeded Dodge with no bids:

```json
{ "amount": 78000 }
```

Expect **201 Created**. For another car, the first bid must be at least its starting price. If there is already a bid, use at least **1000 kr more** than the highest bid. Bids must be whole kronor.

## 5. Show the result

Send **GET** `http://localhost:5055/api/auctions/ID`, using the same ID. The response shows the `currentPrice` and `bids`. You can also send **GET** `http://localhost:5055/api/auctions/ID/bids`.

While the auction is still running, `winnerId` is `null`. The winner is shown after the auction ends.

## 6. Show how the tests run

In the second Git Bash terminal, run:

```bash
dotnet test SimpleAuctions.slnx
```

The unit, integration and API tests run in the terminal. Show the final **Passed / Failed** summary. Integration tests use their own temporary MySQL containers, not the manual database.

To demonstrate the larger local workflow, install Node.js and Newman (`npm install -g newman`), then run:

```bash
bash scripts/local-workflow.sh
```

It also runs the Postman collections, so it takes several minutes, including rate-limit waits. It starts and stops its own temporary API and database; it does not deploy to Render or run GitHub's CodeQL job. See [CI.md](CI.md#run-the-workflow-locally) for prerequisites and results.

## When finished

Press **Ctrl+C** in the API terminal. In the other terminal, stop the manual database:

```bash
docker compose --env-file .env.manual -f compose.manual.yaml -p auction-manual down
```

This keeps the manual database volume and its data for next time.

If a request returns **400**, check the CSRF token and cookie. **401** means the buyer is not logged in; **403** can mean the buyer is the seller. If login returns **429**, wait one minute before trying again.
