# Manual and exploratory testing

This document describes the manual and exploratory testing of the MalmoCodeLab Auction API: what we explored, the techniques we used, the test scripts, the actual results, and which cases we automate. The [test plan](TestPlan.md) links here.

Executed: 7 December 2026.

## 1. Environment and test data

| Item | Value |
| --- | --- |
| API | `dotnet run` with `ASPNETCORE_ENVIRONMENT=Development` on `http://localhost:5055` |
| Database | Separate MySQL 8.4 container from [compose.manual.yaml](../compose.manual.yaml) (project `auction-manual`, port 3308). It is not the Testcontainers database used by the automated tests. |
| Reset | `docker compose --env-file .env.manual -f compose.manual.yaml -p auction-manual down -v`, then `up -d --wait` |
| Sample data | `bash scripts/seed-manual-auctions.sh SELLER_ID` adds 11 auctions with images |
| Users | A new seller and buyer are registered for each run (`seller<time>@example.com`, `buyer<time>@example.com`, password `Manual-Test-123!`) |
| Tools | Requests sent to the API with a script, Postman collection `postman/simple-auctions-exploratory.postman_collection.json` (TM-01 to TM-08) as the basis for the cases |

Note: all cases in section 4 were sent against the running API and the actual HTTP status was recorded. Responses were checked for status code only; response bodies were checked by hand for the deviations in section 5.

## 2. Exploration

We explored the API in charters: a short goal, a time box, and notes on what we saw.

| Charter | Goal | Observations |
| --- | --- | --- |
| C1 Registration and login | Find out which emails and passwords are accepted, and what happens on repeated or wrong logins | Email is case-insensitive (`SELLER@...` is a duplicate). Password limit is 128 characters. The sixth login within a minute gets 429, also for correct credentials. |
| C2 Creating auctions | Find the limits for name, end time and prices | Name up to 200 characters. Starting price must be whole kronor and at least 1000. Two identical auctions are both accepted (no duplicate check). |
| C3 Bids | Find out which bids are accepted | First bid must be at least the starting price, each next bid at least 1000 kr above the highest. Decimals, zero, negative, own auction and after end time are rejected. **Text or a huge number as amount gives 500, not 400.** |
| C4 Buy now | Find out how buy now interacts with bids and ended auctions | Own auction 403, second purchase 409, bid after purchase 400. The buyer becomes the winner at once (`ended=true`, `winnerId` set). |
| C5 Access control | Find out what anonymous users and normal users can do | Anonymous users get 401, normal users get 403 on admin endpoints. After logout the old session is rejected (401). |

## 3. Test techniques

**Equivalence classes** (one value from each class is enough):

| Input | Valid classes | Invalid classes |
| --- | --- | --- |
| Email | Well-formed, new address | Malformed, already registered (also in other case) |
| Password | 1 to 128 characters | Empty, more than 128 characters |
| Auction name | 1 to 200 characters | Empty, more than 200 characters |
| End time | In the future | In the past |
| Starting price | Whole kronor, 1000 or more | Below 1000, with decimals, missing |
| Buy now price | Missing, or higher than the starting price | Equal to or lower than the starting price |
| Bid amount | Whole kronor up to 9,999,999,999, at least the start price (first bid) or highest + 1000 | Zero, negative, decimals, above the maximum, below start price, below highest + 1000, not a number, missing |
| Caller | Logged in as another user than the seller | Not logged in, the seller |

**Boundary values:**

| Input | Below | On the boundary | Above |
| --- | --- | --- | --- |
| Password length | 127 | 128 (accepted) | 129 (rejected) |
| Name length | 199 | 200 (accepted) | 201 (rejected) |
| Starting price | 999 (rejected) | 1000 (accepted) | 1000.5 (rejected) |
| First bid with start price 5000 | 4999 (rejected) | 5000 (accepted) | |
| Raise over highest bid | +999 (rejected) | +1000 (accepted) | |
| Bid time | Just before end (accepted) | | After end (rejected) |
| Logins per minute | 5 | | 6 (rejected with 429) |

## 4. Test scripts and actual results

Every script uses the same pattern. Unless noted, the preconditions are: the API runs against a freshly created manual database, the seller and the buyer are registered and logged in, and a valid CSRF token (`GET /api/auth/csrf`) is sent in `X-CSRF-TOKEN` on every non-GET request. The auction `A` is created by the seller with start price 5000, buy now price 50000 and an end time seven days ahead.

Result: **PASS** = actual equals expected, **DEVIATION** = actual differs from expected.

### 4.1 Registration and login

| ID | Precondition | Test data | Steps | Expected | Actual | Result |
| --- | --- | --- | --- | --- | --- | --- |
| R-01 | None | Valid email, password | `POST /api/users` | 201 | 201 | PASS |
| R-03 | R-01 done | Same email | `POST /api/users` | 409 | 409 | PASS |
| R-04 | R-01 done | Same email in upper case | `POST /api/users` | 409 | 409 | PASS |
| R-05 | None | `not-an-email` | `POST /api/users` | 400 | 400 | PASS |
| R-06 | None | Empty password | `POST /api/users` | 400 | 400 | PASS |
| R-07 | None | Password of 128 characters | `POST /api/users` | 201 | 201 | PASS |
| R-08 | None | Password of 129 characters | `POST /api/users` | 400 | 400 | PASS |
| R-09 | None | Valid user, no CSRF header | `POST /api/users` | 400 | 201 in the first run, 400 when repeated with curl | See section 5 (test error) |
| A-01 | R-01 done | Correct credentials | `POST /api/auth/login` | 200 | 200 | PASS |
| A-03 | R-01 done | Wrong password | `POST /api/auth/login` | 401 | 401 | PASS |
| A-04 | None | Unknown email | `POST /api/auth/login` | 401 | 401 | PASS |
| A-05 | None | Empty email and password | `POST /api/auth/login` | 400 | 400 | PASS |
| A-06 | Logged in | None | `GET /api/auth/login` | 200 | 200 | PASS |
| A-07 | Not logged in | None | `GET /api/auth/login` | 401 | 401 | PASS |
| A-11 | Logged in | None | `DELETE /api/auth/login` | 204 | 204 | PASS |
| A-12 | A-11 done | None | `GET /api/auth/login` with the old session | 401 | 401 | PASS |
| A-14 | No login in the last minute | Six wrong logins in a row | `POST /api/auth/login` x 6 | First five 401, sixth 429 | 401,401,401,401,401,429 | PASS |

### 4.2 Access control

| ID | Precondition | Steps | Expected | Actual | Result |
| --- | --- | --- | --- | --- | --- |
| A-08 | Logged in as normal user | `GET /api/auth/admin` | 403 | 403 | PASS |
| A-09 | Logged in as normal user | `GET /api/admin/users` | 403 | 403 | PASS |
| A-10 | Not logged in | `GET /api/admin/users` | 401 | 401 | PASS |
| U-03 | Not logged in | `POST /api/auctions` | 401 | 401 | PASS |
| B-13 | Not logged in | `POST /api/auctions/{A}/bids` | 401 | 401 | PASS |
| N-01 | Not logged in | `POST /api/auctions/{A}/buy-now` | 401 | 401 | PASS |
| A-13 | Logged out | `POST /api/auctions/{id}/bids` | 401 | 401 | PASS |

### 4.3 Auctions

| ID | Test data | Expected | Actual | Result |
| --- | --- | --- | --- | --- |
| U-01 | Valid auction | 201 | 201 | PASS |
| U-02 | Identical auction a second time (TM-01) | 201 (no duplicate rule) | 201 | PASS |
| U-04 | Empty name | 400 | 400 | PASS |
| U-05 | Name of 200 characters | 201 | 201 | PASS |
| U-06 | Name of 201 characters | 400 | 400 | PASS |
| U-07 | End time yesterday | 400 | 400 | PASS |
| U-08 | Starting price 999 | 400 | 400 | PASS |
| U-09 | Starting price 1000 | 201 | 201 | PASS |
| U-10 | Starting price 1000.5 | 400 | 400 | PASS |
| U-11 | Buy now price equal to starting price | 400 | 400 | PASS |
| U-12 | Starting price missing | 400 | 400 | PASS |
| U-13 | `GET /api/auctions/{A}` | 200 | 200 | PASS |
| U-14 | `GET /api/auctions/999999` | 404 | 404 | PASS |
| U-15 | `GET /api/auctions` | 200 | 200 | PASS |

All U cases use `POST /api/auctions` as the seller with an end time seven days ahead unless the data column says otherwise.

### 4.4 Bids

Precondition: logged in as the buyer, auction `A` has no bids (start price 5000). The cases run in this order, so the highest bid is 5000 after B-07 and 6000 after B-10.

| ID | Amount | Expected | Actual | Result |
| --- | --- | --- | --- | --- |
| B-01 | 4999 (below start price) | 400 | 400 | PASS |
| B-02 | 0 (TM-02) | 400 | 400 | PASS |
| B-03 | -100 (TM-03) | 400 | 400 | PASS |
| B-04 | 5000.5 (decimals) | 400 | 400 | PASS |
| B-05 | `"abc"` (text) | 400 | **500** | **DEVIATION** |
| B-06 | No `amount` field | 400 | 400 | PASS |
| B-07 | 5000 (equal to start price) | 201 | 201 | PASS |
| B-08 | 5000 again (TM-05, equal to highest) | 400 | 400 | PASS |
| B-09 | 5999 (raise 999) | 400 | 400 | PASS |
| B-10 | 6000 (raise 1000) | 201 | 201 | PASS |
| B-11 | 900 (TM-04, lower than highest) | 400 | 400 | PASS |
| B-12 | 20000 as the seller (TM-06) | 403 | 403 | PASS |
| B-14 | 5000 on auction 999999 | 404 | 404 | PASS |
| B-15 | 99999999999 | 400 | **500** | **DEVIATION** |
| B-16 | `GET /api/auctions/{A}/bids` | 200 | 200 | PASS |
| B-17 | Auction ending in 8 seconds, bid 5000 before the end | 201 | 201 | PASS |
| B-18 | Same auction, bid 7000 after the end (TM-07) | 400 | 400 | PASS |

After B-18 the auction shows `ended=true` and the buyer as `winnerId`.

### 4.5 Buy now

| ID | Precondition | Steps | Expected | Actual | Result |
| --- | --- | --- | --- | --- | --- |
| N-02 | Logged in as the seller | `POST /api/auctions/{A}/buy-now` | 403 | 403 | PASS |
| N-03 | Auction without buy now price, logged in as the buyer | `POST .../buy-now` | 400 | 400 | PASS |
| N-04 | Buyer, auction `A` with bids up to 6000 | `POST .../buy-now` | 201 | 201 | PASS |
| N-05 | N-04 done | `POST .../buy-now` again | 409 | 409 | PASS |
| N-06 | N-04 done | Bid 9000 on `A` | 400 | 400 | PASS |

After N-04 the auction shows `ended=true` and the buyer as `winnerId`.

## 5. Deviations and observations

| ID | Finding | Expected (requirement) | Cause | Status |
| --- | --- | --- | --- | --- |
| D-1 | `POST /api/auctions/{id}/bids` with `{"amount":"abc"}` returns **500** | Invalid input should give 400 with a message, like the other invalid bids | The `CreateBidDto` is read as `decimal`. The JSON conversion fails before the endpoint runs, and the exception handler turns it into 500. Found in `BadHttpRequestException: Failed to read parameter "CreateBidDto data"`. | Fixed: `BadRequestExceptionHandler` returns 400. Regression test `BidApiTests.MalformedBidAmountReturnsBadRequest` |
| D-2 | `POST /api/auctions/{id}/bids` with `99999999999` returned **500** | 400 with a message | Initially attributed to JSON conversion. The 8 December rerun found that this value fits .NET `decimal` but exceeds the MySQL `bids.amount` column's range; MySQL raises an out-of-range exception. | Fixed by validating the maximum bid before insertion. `BidApiTests.BidAmountsMustFitDatabaseRange` checks the limit and that invalid bids are not saved. |
| T-1 | R-09 first returned 201 | 400 | Error in the test script, not in the code. The same request with curl returns 400 `Missing or invalid CSRF token.`, and the code in `CsrfProtectionMiddleware` rejects requests without the header. The automated test `CsrfProtectionTests` covers the rule. | Closed (test error) |

Other observations (no deviation, but worth knowing):

- Two identical auctions can be created (TM-01). The requirements do not forbid it.
- The sixth login within a minute is rejected even with the correct password, because the rate limit applies per IP address and not per account.
- The seed script added 11 auctions with one image each, and every image belongs to the right auction (checked through `GET /api/auctions/{id}/images`).

## 6. What manual testing adds

- **Finding the unexpected.** D-1 and D-2 were found by sending input nobody had written a test for. At the time, the automated tests only sent valid JSON.
- **Seeing the whole flow.** Register, log in, create, bid, buy and log out in one session shows if the pieces fit, for example that `winnerId` is set after buy now.
- **Reading the messages.** A person judges if an error message is useful, which a status code check does not.
- **Finding the right tests.** The equivalence classes and boundaries in section 3 became the test data for the automated tests.

Limits of manual testing: it is slow, results depend on who runs it, and it does not give a safety net for later changes. That is why anything repeatable should be automated.

## 7. Which cases to automate

| Cases | Level | Why | Status |
| --- | --- | --- | --- |
| B-01 to B-04, B-07 to B-11, B-17, B-18 | Unit (`BidRules`) | Pure rules, fast, no database | Covered in `BidRulesTests` |
| R-05 to R-08 (email and password validation) | Unit or API | Validation is a few lines of logic. Test it without a database if the rules are moved out of the endpoint. Otherwise test through the API. | Candidate |
| B-05 and a number outside the .NET `decimal` range | API (`WebApplicationFactory`) | JSON conversion happens before the endpoint runs, so it has to be tested through HTTP | Covered in `BidApiTests.MalformedBidAmountReturnsBadRequest`. It failed with 500 before the fix and passes after. |
| B-06 and B-15 (missing amount and database-range overflow) | API with database | Check validation and the response without persisting an invalid bid | Missing amount returned 400 in the 8 December rerun. B-15 is covered by `BidApiTests.BidAmountsMustFitDatabaseRange`. |
| U-04 to U-12 (auction validation) | API | Needs the endpoint and validation together | Partly covered in `AuctionApiTests` |
| B-12, B-14, N-01 to N-06 | API with database | Needs real data effects (winner, sold status) and concurrency | Covered in `BidApiTests` and `BuyNowApiTests` |
| A-01 to A-14, access control | API | Sessions, cookies, CSRF and rate limit need the whole pipeline | Covered in `UserAuthenticationTests`, `AdminUserManagementTests`, `CsrfProtectionTests` |
| R-03, R-04 (duplicate email) | Integration | Relies on the unique index in the database | Candidate |
| Repeated end-to-end flow | Postman / Newman | Runs from the outside in CI | Covered by the Postman collections |
| Exploratory charters C1 to C5, usefulness of messages | Manual | Needs judgement | Stay manual |

## 8. Repeat the run

For a quicker local demo setup, run `AUCTION_API_URL=http://localhost:5055 bash scripts/seed-manual-demo.sh` from the repository root after starting the API with the manual database settings below. This matches the API port used in the instructions below. If the API is running on the frontend preview port 5001, run `bash scripts/seed-manual-demo.sh` without setting `AUCTION_API_URL`. The script starts the manual database, asks once for confirmation, creates a disposable seller, and adds 11 sample auctions with images. It prints the seller login details when finished. Each run creates new sample data.

All commands are for bash (Git Bash on Windows, macOS, Linux) and run from the repository root. Docker must be running.

1. Create the local credentials once. The file is git-ignored.
   ```bash
   cp .env.manual.example .env.manual   # then edit and set your own passwords
   ```
2. Start the manual database. Add `-p auction-manual` every time, the seed script depends on this name.
   ```bash
   docker compose --env-file .env.manual -f compose.manual.yaml -p auction-manual up -d --wait
   ```
3. Start the API in the first terminal. `Development` is needed, otherwise `/api/auth/csrf` gives 500 over plain HTTP.
   ```bash
   set -a; source .env.manual; set +a
   export ConnectionStrings__AuctionDatabase="Server=127.0.0.1;Port=${MANUAL_MYSQL_PORT:-3308};Database=simple_car_auctions;User=auctionuser;Password=${MANUAL_MYSQL_PASSWORD}"
   export ASPNETCORE_ENVIRONMENT=Development
   dotnet run --no-launch-profile --urls http://localhost:5055
   ```
4. Optional sample data. Register a user first and use the returned `id` as `SELLER_ID`:
   ```bash
   jar=$(mktemp)
   token=$(curl -s -c "$jar" http://localhost:5055/api/auth/csrf | sed 's/.*"token":"\([^"]*\)".*/\1/')
   curl -s -b "$jar" -H "X-CSRF-TOKEN: $token" -H "Content-Type: application/json" \
     -d '{"email":"manual-seller@example.com","password":"Manual-Test-123!"}' http://localhost:5055/api/users
   bash scripts/seed-manual-auctions.sh 1
   ```
5. Run the requests in section 4 (for example with `curl` as above, or import the Postman collection `simple-auctions-exploratory.postman_collection.json`). Wait 61 seconds between login series because of the login rate limit.
6. Write the actual result in the table and set PASS or DEVIATION.

Reset to a clean database:
```bash
docker compose --env-file .env.manual -f compose.manual.yaml -p auction-manual down -v
```

## 9. Exploratory collection verification, 8 December 2026

The exploratory Postman collection was run against this feature branch (`ef41d04`) with Newman and a disposable MySQL 8.4 database. This was an automated verification of the collection's requests, not a human Postman exploratory session.

The collection is designed for individual manual requests, not a straight-through Newman run. A temporary copy added seller/buyer logins, a wait until the short auction ended, and status assertions. The original collection was not changed. The run made 57 HTTP requests, including CSRF requests: **31 of 32 assertions passed**, with one failure.

| Case | Expected | Observed |
| --- | --- | --- |
| TM-01: duplicate auctions | Both accepted | Both returned 201; listing returned 200 |
| TM-02 and TM-03: zero and negative bids | Rejected | Both returned 400 |
| TM-04 and TM-05: valid first bid, then lower/equal bids | 201, then 400 and 400 | 201, 400, 400; auction showed current price 1000 |
| TM-06: seller bids on own auction | 403 | 403 |
| TM-07: bids before and after the end | 201 before, 400 after; buyer wins | 201, 400; auction showed `ended=true` and the buyer as winner |
| TM-08: anonymous bid | 401 | Logout returned 204; bid returned 401 |
| Boundary bids: decimals, text, missing amount | 400 | All four returned 400 |
| Boundary bid: `99999999999` | 400 | **500**; MySQL reported an out-of-range `amount` value. No extra bid was persisted. See D-2 above. |

The run checked HTTP statuses and the ended auction's winner. It did not assess the usefulness of response messages or replace a human exploratory session in Postman.

## 10. Browser and API exploration, 15 December 2026

**Scope:** `dev` at commit `d2f9fb1ad1fd3ce985fe46e98b322535052d24a8`. The integrated web interface and API ran locally in Development mode against a new, disposable MySQL 8.4 container. Two fictitious accounts and two auctions were created for this run. The temporary server and database were removed afterwards; the existing local database containers were not changed.

This was an assistant-operated exploratory session using browser interactions and a few direct API requests from the browser, not a human-conducted session or an automated regression suite. Results apply only to the cases below.

| Area and steps | Expected | Observed | Result |
| --- | --- | --- | --- |
| Open the gallery with an empty database. | Show an empty state without auction cards. | `0 of 0 auctions` and `No auctions match your filters.` | PASS |
| Register a seller and log in. | Registration succeeds and login opens the gallery. | Account created message appeared; login opened the gallery. | PASS |
| Submit an empty auction form. | Required fields prevent submission. | The name field received focus and the form stayed open. | PASS |
| Create a Volvo auction without an image, starting at 5,000 kr with a 12,000 kr buy-now price. | Show the created auction and its details. | Details showed the entered vehicle information and prices, `No image available`, and `This is your own auction.` My auctions showed the listing. | PASS |
| Create a Ford auction with a sample JPEG, starting at 7,000 kr with a 15,000 kr buy-now price. | Save the image and display it with the auction. | The details page displayed the selected image, and its image element loaded successfully. The gallery also displayed the image. | PASS |
| Filter by automatic transmission and diesel; search for Volvo; search for a nonexistent car. | Show only matching auctions, or an empty result message. | The combined filters showed only Ford; Volvo search showed only Volvo; the nonexistent search showed no matches. | PASS |
| Log out, open My auctions, then register and log in as a buyer. | Protect the private page and allow the second user to sign in. | My auctions redirected to the login page; buyer registration and login succeeded. | PASS |
| As buyer, bid 4,999 kr on the Volvo, then 5,000 kr. | Reject the bid below the starting price and accept the bid at the starting price. | 4,999 returned 400 with `First bid must be at least the start price.`; 5,000 was accepted and appeared in the bid history and My bids. | PASS |
| Bid 5,999 kr, then 6,000 kr on the same auction. | Reject an increase of 999 kr and accept an increase of 1,000 kr. | 5,999 returned 400 with an explanatory message; 6,000 was accepted and the history showed both accepted bids. | PASS |
| Buy the Ford using Buy now and confirm the dialog. | Record the purchase, close the auction and show the buyer as winner. | The page showed `Closed`, `This auction is closed.`, and `Winner: User #2`; bid and buy controls were no longer shown. | PASS |
| As a regular user, request the admin user list. | Deny access. | `GET /api/admin/users` returned 403. | PASS |
| Send bids with text `abc`, an amount of `99999999999`, and a valid amount without a CSRF header. | Reject all three without creating a bid. | Each returned 400; the bid history API still returned only the two accepted bids. | PASS |
| Log out and request login status and the admin user list. | Reject both requests. | Both returned 401. | PASS |

### Observations and limits

- On the initially empty database, the account page's request for auction 1's images returned 404; the account form remained usable. An auction created without an image displayed the intended fallback.
- Browser developer tools showed expected 401 and 403 responses during anonymous-session and regular-user admin checks. These responses alone are not test failures.
- This session did not exercise admin operations, auction expiry, all input boundaries, responsiveness across devices, or concurrent bid and buy-now requests. In particular, it does not resolve the concurrency concern from the earlier review of PR #62.
- No complete xUnit, Newman, or other automated test suite was run as part of this session.
