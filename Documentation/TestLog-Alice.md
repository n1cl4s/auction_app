# Test log - Alice

Test log by Alice Ahlquist for the web interface, login, access control and sessions. See the group's [test plan](TestPlan.md).

## 1. Bugs and improvements

### Build and test environment

| Problem | How we found it | Cause and fix | Result |
| --- | --- | --- | --- |
| The build worked locally but CI could not find `SimpleAuctions.Database`. | Build log in PR #18 | Git ignored `Database/DatabaseMigrator.cs`. I added the missing file and updated `.gitignore` in `0c8e502`. | CI passed after the fix on 2 December. |
| CI lost the connection to MySQL before any tests ran. | CI log in PR #19 | MySQL reported that it was healthy before it accepted TCP connections. I worked on the readiness check in `bc22e06`. The team kept one wait step when merging. | CI passed after the fix on 2 December. |

Both results are recorded in sections 6 and 7 of the [test plan](TestPlan.md). In the first case, building again on my computer would still have used the local file. Checking which files Git tracked explained why CI failed.

I also isolated the login rate limiter between integration tests (`b5729c6`). Otherwise, requests from one test could use up the next test's login attempts. For database startup, I added a MySQL advisory lock so only one instance can run migrations at a time (`8841228`).

### Web interface

A group member tried the interface in [PR #56](https://github.com/n1cl4s/auction_app/pull/56). I made the following changes after the review.

| Finding | Type | What I changed | Commit |
| --- | --- | --- | --- |
| My Bids showed auctions I had created instead of auctions I had bid on. | Routing and data | I fixed the route and added a summary of the user's bids. | `43c50a5`, `d7582d5` |
| The buyer could not see the buy now price. | Missing information | I added the price to the auction card and the details page. | `fef9aa3` |
| Users could type different names for the same fuel type or transmission. | Usability suggestion | I replaced both text fields with dropdown lists. | `f137739` |

My Bids showed why it helps to test the page with real examples. A page can return `200` and still show the wrong auctions. To catch this, I would use an account that has both created an auction and bid on someone else's auction.

### Manual browser testing after the changes

Use two accounts. Alice creates auction A. The second account creates auction B with a buy now price of 8,000 kr. Alice places a valid bid on B. Both auctions are active.

| Step | Expected result | Result after the change |
| --- | --- | --- |
| As Alice, open My Auctions and then My Bids. | My Auctions shows A. My Bids shows B with Alice's bid. | PASS |
| Find B in the gallery and open its details. | Both views show the same buy now price of 8,000 kr. | PASS |
| Open the auction form and select a transmission and fuel type. | Both fields offer a list and keep the selected values. | PASS |

## 2. Test cases and results

### Registration, login and access control

These cases come from the group's [manual testing log](ManualTesting.md), sections 4 and 5. On 7 December 2026 the team used a script to send requests to the local API with a separate MySQL database. The script checked HTTP status codes. The team checked unexpected responses by hand.

| Case | Steps | Expected | Actual |
| --- | --- | --- | --- |
| R-07 and R-08 | Register two new users with passwords of 128 and 129 characters respectively. | `201`, then `400` | `201`, then `400` |
| R-09 | Register a new user without a CSRF header. | `400` | First run `201`. Repeat with curl `400`. |
| A-14 | After a minute without login requests, send six wrong passwords from the same IP within one minute. | Five `401` responses, then `429` | `401`, `401`, `401`, `401`, `401`, `429` |
| A-09 and A-10 | Request the admin user list as a regular user and then without logging in. | `403`, then `401` | `403`, then `401` |
| A-11 and A-12 | Log out and check the login status with the old session. | `204`, then `401` | `204`, then `401` |

**R-09 was a test script error.** The first result suggested that registration worked without a CSRF token. Repeating the request with curl gave `400` and the message `Missing or invalid CSRF token.` The team recorded this as T-1. No application change was needed.

**A-14 checks the IP limit.** The sixth request stops at the rate limiter. To check the account lockout separately, wait 61 seconds after five failed attempts and try the correct password while the 15-minute lockout is still active. The expected response is `401`. This separates the two rules.

### My exploratory Postman cases

I expanded the collection on `test/expand-exploratory-postman` and documented it in `b90ab6a`. These are the areas I added and the questions I wanted to check. The results below come from separate runs.

| Area | Question | Commits |
| --- | --- | --- |
| Images | Does the uploaded image belong to the correct auction? | `c75c476`, `0ff13da` |
| Creation and search | Does the API reject invalid auction data? Do filters and sorting return the expected cars in the right order? | `8dcf803`, `caf2f06` |
| Bids and purchases | Does the bid history reflect accepted bids? What happens if a buyer tries to buy the same car twice? | `61352db`, `0c18f22` |
| Auction results | What changes when an auction ends? Who is shown as the winner? | `6a24606` |
| My Auctions and My Bids | Can a user tell the auctions they created apart from the ones they bid on? | `486222c` |
| Profiles and admin access | What can a regular user see or do compared with an administrator? | `86d3994` |

### Local Postman collections run with Newman

I added authorization checks (`4d8e882`), security requests for account protection and revoked sessions (`bac6101`), and CSRF handling in the collections (`57dcba3`).

The following results are from [Security.md](Security.md). The security folders ran separately with at least 61 seconds between login requests from different folders. The request counts include requests for CSRF tokens.

| Collection or folder | HTTP requests | Passed assertions | Failures |
| --- | ---: | ---: | ---: |
| Main API | 101 | 77 | 0 |
| CSRF protection | 15 | 27 | 0 |
| Rate limiting and account lockout | 16 | 24 | 0 |
| Admin management and session revocation | 25 | 42 | 0 |
| Total | 157 | 170 | 0 |

The group also ran a temporary copy of the exploratory collection on 8 December. This separate Newman run passed 31 of 32 assertions. A bid of `99999999999` returned `500` instead of `400`. The amount exceeded the database limit. The group verified the fix with `BidAmountsMustFitDatabaseRange`. The [test plan](TestPlan.md) records no later rerun of the full exploratory collection.

## 3. Automated checks

### Account protection tests I added

| Risk | Expected result | Regression test | Commit |
| --- | --- | --- | --- |
| A password could be stored as plain text. | The database stores a password hash. | `Registration_ShouldStoreHashedPassword` | `3e0270a` |
| Login or profile responses could expose sensitive data. | The response leaves out the password hash. | `LoginAndProfile_ShouldNotExposeSensitiveData` | `ab5742d` |
| A blocked user could still open their profile with an existing session. | The API denies access even if the user logged in before the block. | `BlockedUser_ShouldNotAccessOwnProfile` | `827b52b` |

### Other checks related to my changes

I added integration tests for login limits and lockout recovery (`9171646`, `61343b5`), admin actions (`f0296cc`, `99c07ae`, `90ea737`) and CSRF protection (`2e94ace`). My frontend tests cover page integration and security in production mode (`68cb115`, `5ee6393`).

I also added audit logging for login attempts, lockouts, blocking, unblocking, revoked sessions and logout. For example, the lockout and its audit entry are saved in one transaction (`f0e7433`). A login response alone cannot show whether the database contains exactly one audit entry. The xUnit test checks the database directly.

These are the existing xUnit checks I would use when testing changes in these areas. The table describes what they check. The recorded Newman results above cover a separate set of tests.

| Area | Expected behaviour | xUnit test |
| --- | --- | --- |
| Navigation | Links and filters work under `/app`. | `NavigationSupportsFrontendBasePath`, `GalleryFiltersUseFrontendRoute` |
| Private files | Visitors cannot download private files through the web interface. | `FrontendDoesNotExposePrivateFiles` |
| CSRF | Registration requires a token in production mode. Logout validates the token. | `ProductionFrontendRequiresCsrfForRegistration`, `Logout_ShouldValidateCsrfToken` |
| Login limit | The limit applies per IP address. | `LoginLimitIsPerAddressTest` |
| Account lockout | Five failed attempts lock the account. Login works after the lock expires. | `Login_ShouldLockAccount_AfterFiveFailedAttempts`, `Login_ShouldSucceed_AfterLockoutExpires` |
| Sessions | Logging in again invalidates the previous session. | `Login_ShouldRotateSessionAndInvalidatePreviousSession` |
| Admin access | An admin can block a user. A regular user cannot. | `Admin_ShouldBeAbleToBlockUser`, `RegularUser_ShouldNotBeAbleToBlockUsers` |
| Unblocking | An unblocked user cannot reuse an old session. | `UnblockedUser_ShouldNotBeAbleToReuseOldSession` |
| Audit log | One account lockout creates one audit record. | `AccountLockout_ShouldCreateAuditLogOnlyOnce` |

## 4. Remaining checks

- Open `/app` over public HTTPS on Render and complete a browser session from login to logout.
- Check the login limit behind the Render proxy using separate client addresses.
- Try the gallery, filters and auction form on a physical phone.

I would automate the My Bids example first. Checking which auction IDs appear on each page would catch the original problem even if both pages load successfully.

## 5. Intentional errors, 15 December 2026

I ran each xUnit test in a temporary copy of the project from `git archive HEAD`. Each test passed before the change, failed at the expected assertion after the change and passed again when I restored the original file. Each run selected one test. No tests were skipped.

### Changes to application code

I kept the tests unchanged in these two runs. Both tests caught the fault I introduced.

| Test | What I changed | Expected | Actual during the failed run |
| --- | --- | --- | --- |
| `NewUser_ShouldNotBeAdmin` | I changed the default value of `IsAdmin` from `false` to `true` in the user model. | `false` | `true` |
| `SuccessfulLogin_ShouldResetFailedLoginAttempts` | I changed the counter reset value from 0 to 1 after a successful login. | 0 failed attempts | 1 failed attempt |

### Change to test input

For `Login_ShouldLockAccount_AfterFiveFailedAttempts`, I reduced the number of wrong passwords from five to four and kept the expected response at `401`. The test used a fresh application instance with the same database to isolate the account lockout from the IP rate limit.

| Wrong passwords | Login with the correct password | Test result |
| --- | --- | --- |
| 5 before the change | `401 Unauthorized` | Passed |
| 4 after the change | `200 OK` | Failed as expected |
| 5 after restoring the test | `401 Unauthorized` | Passed |

This showed that the correct password still worked after four failed attempts. I would keep that case as a separate regression test with `200 OK` as the expected result.

### Changes to expected results

I changed only the expected value in each test. These runs show what the application returned and which assertion failed. They do not measure whether the tests would catch a change to the application code.

| Test | Temporary expectation | What I observed |
| --- | --- | --- |
| `SuccessfulLogin_ShouldCreateAuditLog` | 2 matching rows | The database contained 1 `LOGIN_SUCCEEDED` row for the user. |
| `Login_ShouldRotateSessionAndInvalidatePreviousSession` | `200 OK` for the old session | The old session returned `401 Unauthorized` after the second user logged in on the same client. |

In the restored session test, the first cookie worked before the second login. After the second login, the current profile belonged to the second user, the old cookie was rejected and the new cookie differed from the old one.
