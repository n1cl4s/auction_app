# Postman tests

| File | What it is for |
| --- | --- |
| `simple-auctions-utforskande.postman_collection.json` | Exploratory testing against the starter code (manual, no tests) |
| `auction-api.postman_collection.json` | Automated API tests against the current API (TASK-19) |

## Run in Postman

1. Start the API (`dotnet run`) so it answers on `http://localhost:5000`.
2. Import `auction-api.postman_collection.json` (File → Import).
3. Right-click the collection → **Run collection** → **Run**.

Always run the whole collection from top to bottom. The folders build on each other:
00 creates users, and 02 creates the auction that 03 and 04 use.

Every run creates new users (`seller-<time>@example.test` and so on),
so the collection can be run many times against the same database.

## Run from the terminal (Newman)

```bash
npx newman run postman/auction-api.postman_collection.json
```

Against another environment, for example the deployed API:

```bash
npx newman run postman/auction-api.postman_collection.json --env-var baseUrl=https://<address>
```

## What is tested

| Folder | Content |
| --- | --- |
| 00 Setup | Register users, same email twice (409), invalid email and empty password (400) |
| 01 Auth | Wrong password (401), login, who is logged in, own/other user (200/403), logout |
| 02 Auctions - create | Login needed (401), starting price at least 1000 kr in whole kronor, buy now higher than starting price, end time in the future |
| 03 Auctions - view, list, filter | View auction, 404, filters `active`, `maxPrice`, `search`, sorting, `/mine` |
| 04 Bids | Own auction (403), first bid at least starting price, raise at least 1000 kr, decimals, negative, 404, no login (401) |
| 05 Admin | `/api/auth/admin` without login (401) and as a normal user (403) |
| 06 Images | List images, 404 for unknown auction |

Boundaries are tested on both sides where a rule has a limit:
starting price 999/1000 kr, first bid 99 999/100 000 kr and raise 999/1000 kr.

## Not covered

- Positive admin test: needs a user with `is_admin = 1` in the database.
- Bid after end time and winner: needs an auction that has already ended.
  This is covered by the integration tests in `SimpleAuctions.Tests`.
- Uploading an image (binary body).
- Buy now: will be added when the buy now endpoint is merged.
