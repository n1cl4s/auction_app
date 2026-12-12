# Test plan

This is the test plan for the MalmoCodeLab Auction API. It describes what we test, why, how, and what we found. We update it when we add features or find new problems.

Last updated: 12 December 2026.

## 1. What we test

The API for an English (rising) car auction with buy now. The main parts are:

- Users: register, log in, log out, sessions
- Auctions: create, start time, list, filter (also by status), sort, view, own auctions, auctions I have bid on
- Bids: the bid rules (see [Auction rules](AuctionRules.md))
- Buy now
- Admin: block and unblock users
- Security: access control, CSRF, login limits, audit log
- Web interface (PR #56): pages under `/app` that use the API. A web interface is not required by the assignment

## 2. Risks we prioritize

We test the parts where a bug would hurt the most first.

| Priority | Risk | Why it matters | How we test it |
| --- | --- | --- | --- |
| High | Wrong bid is accepted (too low, negative, own auction, after end time) | Wrong winner and wrong price | Unit tests on `BidRules`, API tests, Postman boundary tests |
| High | User can do things without logging in, or as another user | Security | API tests (401/403), Postman, security collection |
| High | Buy now and bids at the same time | Two winners or a crash | API tests for buy now, concurrent buy test, concurrent bid test |
| Medium | Wrong data in the database | Lost or wrong auctions and bids | Integration tests against a real test database |
| Medium | Wrong status or winner shown | Users see wrong result | API tests on `GET /api/auctions/{id}` |
| Medium | Filter and sort give wrong list | Users cannot find auctions | API tests and Postman |
| Low | Images | Not part of the core rules | API tests for upload and list |
| Low | Web interface (PR #56) | Not required, the API is the product | xUnit tests that pages load, private files are hidden and login works in production mode |

## 3. Test levels and methods

| Level | Tool | What it covers | Why |
| --- | --- | --- | --- |
| Unit tests | xUnit | `BidRules` and other rules, without a database | Fast, tests the rules on their own |
| Integration tests | xUnit + Testcontainers (MySQL 8.4) | Repositories and SQL against a real database | Checks that the code and the database work together |
| API tests | xUnit + `WebApplicationFactory` | Endpoints, status codes, responses, sessions | Tests the API the way a client uses it |
| API tests | Postman / Newman | The whole API from the outside, with boundaries | Same tests can run by hand and in CI |
| Security tests | Postman security collection | CSRF, login limits, blocked users, sessions | Checks the security rules from the outside |
| Exploratory testing | Manual requests, Postman (manual) | Trying things and looking for surprises. Test scripts, results and automation candidates are in [ManualTesting.md](ManualTesting.md) | Finds problems we did not think of |
| Static analysis | CodeQL in CI | Security problems in the C# code | Finds issues without running the code |
| Dependency check | `dotnet list package --vulnerable` in CI | Known vulnerabilities in packages | Stops the pipeline on High/Critical |

### Test techniques

- **Boundary values:** we test on both sides of each limit, for example starting price 999 / 1000 kr, first bid just below / exactly the starting price, raise 999 / 1000 kr.
- **Equivalence classes:** valid input, invalid input (negative, decimals, empty, missing) and not allowed (own auction, not logged in).
- **Negative tests:** every rule has a test that checks the request is rejected with the right status code.

### Shared quality assurance and development workflow

This is a proposed workflow for the whole team. Use issues and pull requests to record who worked on each change; separate copies of the test plan for each member are not needed.

1. **Explore and document:** understand the existing endpoint and its rules before changing it. Record manual observations, deviations and limitations in [ManualTesting.md](ManualTesting.md) or the relevant issue.
2. **Plan small changes:** prioritize work by risk and value. Split a feature into small functional tasks with expected behavior and acceptance criteria; record the priority and ownership in the issue or board.
3. **Develop new functionality test-first:** use the TDD cycle below, choosing unit, integration or API tests according to the behavior and risk.
4. **Review and verify:** check the PR against its acceptance criteria, examine the assertions and relevant edge cases, and review the CI results. Run manual or exploratory checks when human judgement or a complete flow is useful. Coverage can show untested code but does not prove correctness.
5. **Record evidence:** link the issue and tests in the PR, state which checks ran and their results, and note unresolved risks. Update the test plan or other documentation when behavior or coverage changes.

For a bug fix, add a regression test that demonstrates the reported failure and verifies the fix. For test commands see [Test.md](Test.md); for CI checks and artifacts see [CI.md](CI.md).

### Test-driven development (TDD) for new functionality

For each small behavior:

1. **Red:** write a focused test from the acceptance criteria. Run it and confirm it fails for the expected missing behavior, not because of a broken test or environment.
2. **Green:** make the smallest implementation change that satisfies the test, then run it again and confirm it passes.
3. **Refactor:** improve the code or test without changing behavior, and rerun the relevant tests.

Repeat for the next behavior and run the relevant broader tests before review. Record the test and red/green results in the PR or issue when TDD was actually used. A test written after implementation is still useful, but should not be described as proof of test-first development.

### Automated tests today

| Test file | Level | Tests |
| --- | --- | --- |
| `BidRulesTests.cs` | Unit | 9 |
| `UserRoleTests.cs` | Unit | 2 |
| `BadRequestExceptionHandlerTests.cs` | Unit | 1 |
| `MissingDatabaseTests.cs` | Unit | 2 |
| `BrokenLoginTests.cs` | Unit (login session and middleware) | 3 |
| `AdminEndpointsMockTests.cs` | API (Moq) | 4 |
| `BlockedAdminTests.cs` | API (Moq) | 1 |
| `MissingDataTests.cs` | API (one test with Moq) | 4 |
| `TestDatabaseTests.cs` | Integration | 2 |
| `DatabaseMigrationTests.cs` | Integration | 4 |
| `MigrationLockTests.cs` | Integration | 2 |
| `AuditLoggingTests.cs` | Integration / API | 8 |
| `UserAuthenticationTests.cs` | API | 15 |
| `LoginSecurityTests.cs` | API | 3 |
| `LoginLimitTests.cs` | API | 1 |
| `AdminUserManagementTests.cs` | API | 9 |
| `CsrfProtectionTests.cs` | API | 2 |
| `AuctionApiTests.cs` | API | 18 |
| `DeletedAuctionImageTests.cs` | API | 1 |
| `AuctionListingTests.cs` | API | 12 |
| `AuctionResultTests.cs` | API | 3 |
| `BidApiTests.cs` | API | 15 |
| `BidHistoryTests.cs` | API | 3 |
| `BuyNowApiTests.cs` | API | 12 |
| **Total xUnit** | | **136 tests, 180 test runs** |

Some tests run more than once with different values (`[Theory]`), so `dotnet test` shows 180.

PR #56 (web interface) adds two test files. With them the total is 153 tests and 220 test runs.

| Test file | Level | Tests |
| --- | --- | --- |
| `FrontendEndpointTests.cs` | API | 12 |
| `FrontendSecurityTests.cs` | API (security) | 5 |

Plus the Postman collections in [postman/](../postman/README.md). Numbers are for `dev` on the date above.

## 4. Test data and test environment

| Environment | Database | Test data |
| --- | --- | --- |
| xUnit tests | Own MySQL 8.4 container from Testcontainers | Empty database from `car-auctions.sql`, cleared before each test |
| Postman, local | Local MySQL in Docker (`simple_car_auctions`) | New users are created on every run (`seller-<time>@example.test`) |
| CI | MySQL service container in GitHub Actions | Same as above, thrown away after the job |
| Manual testing | Local database | Optional sample cars from `car-test-data.sql` |

All users and data are made up. We use `@example.test` emails, which can never be real addresses.

## 5. CI

Pull requests to `dev` run the pipeline in [CI.md](CI.md): build, dependency gate, xUnit tests and CodeQL. Postman tests (main and security collections) also run, except for documentation-only PRs. CI makes a code coverage report (HTML and a short summary on the job page). A PR should not be merged if any required check fails.

## 6. Results

| Date | What | Result |
| --- | --- | --- |
| 1 Dec | Postman collection, locally against `dev` | 70/70 passed |
| 1 Dec | First CI runs on PR #14 | All green |
| 2 Dec | CI on `dev` after PR #14 was merged | All green |
| 2 Dec | CI on PR #19, first run | Red: MySQL not ready (see section 7) |
| 2 Dec | CI on PR #19 after the fix | All green |
| 2 Dec | Intentional error in PR #20 (minimum raise changed from 1000 to 500) | Red as expected: 2 failed, 58 passed (`MinRaiseTest`, `LowRaiseApiTest`) |
| 2 Dec | CI on PR #18 after `DatabaseMigrator.cs` was added | All green |
| 2 Dec | CI on PR #22, security collection added to CI | All green |
| 2 Dec | Postman collection with new folder "07 Buy now", locally against `dev` | Red: 86 passed, 10 failed (all buy now requests gave `500`, see section 7) |
| 2 Dec | Same run after the fix | 96/96 passed |
| 2 Dec | `dotnet test` locally on `dev` after PR #23 | 76/76 passed |
| 2 Dec | CI on PR #23 (buy now tests and fix) | All green |
| 7 Dec | Manual and exploratory run against a separate manual database (see [ManualTesting.md](ManualTesting.md)) | 62 cases: 59 as expected, 2 deviations in the code (D-1, D-2), 1 error in the test script (T-1) |
| 7 Dec | `dotnet test` locally after the JSON-conversion fix | 90/90 passed. The new test failed (`500`) before the fix; it did not cover the database-range value in D-2. |
| 7 Dec | `dotnet test` locally after merging `dev` (mocks and coverage) | 94/94 passed |
| 8 Dec | Exploratory Postman requests run with Newman against the manual-testing feature branch | 31/32 assertions passed; `99999999999` still returned 500. See [ManualTesting.md](ManualTesting.md#9-exploratory-collection-verification-8-december-2026). |
| 8 Dec | Bid API and rule tests after the database-range fix | 24/24 passed, including `BidAmountsMustFitDatabaseRange`, which returned 500 before the fix. |
| 8 Dec | Code coverage before and after PR #31 (tests for parts no test had run) | Lines 92% to 96%, branches 89.6% to 91% |
| 8 Dec | PR #31: the code was broken on purpose for each new test | Every new test turned red, then green again when the code was restored |
| 9 Dec | `dotnet test` locally on `dev` after PR #29 to #34 | 117/117 passed |
| 10 Dec | Code coverage on the PR #49 branch | Lines 97.4%, branches 95.8% in ReportGenerator, all tests passed. See [Test.md](Test.md#historical-code-coverage-results) |
| 11 Dec | CI on PR #54 (buy now fixes) | All green |
| 11 Dec | Code coverage with Coverlet on the PR #55 branch, after tests for all code no test had run | 180/180 passed. Lines 1775 of 1775, branches 624 of 624 (100%). See [Test.md](Test.md#code-coverage) |

## 7. Problems found and what we did

| Problem | Found by | Where was the error | What we did |
| --- | --- | --- | --- |
| API got "Access denied" to MySQL | Manual testing | Environment (database user had an old password) | Set the password with `ALTER USER`, added note in README |
| Requests got `403` with empty body | Manual testing in Postman | Environment (macOS AirPlay used port 5000) | Turned off AirPlay Receiver, added note in README |
| README said "no starting price" and "two decimals" | Review | Documentation out of date | Rewrote README to match the code |
| Buy now: two buyers at the same time gave `500` | Code review of PR #15 | Code | Fixed to return `409`, test added |
| Buy now: auction still showed as ongoing | Code review of PR #15 | Code | Fixed so the buyer is the winner, test added |
| Buy now possible when bids were higher | Code review of PR #15 | Missing rule | Rule added, test added |
| CI warnings about old action versions | CI log | Pipeline | Updated action versions, 4 warnings to 0 |
| Test name says "two decimal places" but rule is whole kronor. The test also sent 12.345 kr, which is below the starting price, so the whole kronor rule was never checked | Review | Test | Fixed in PR #24: renamed to `BidRequiresLoginAndWholeKronor` and the bid changed to 1000.5 kr, so only the whole kronor rule can reject it |
| CI failed: "Lost connection to MySQL" before any test ran | CI log on PR #19 | Environment (MySQL reported healthy before it accepted TCP connections) | Added a "Wait for MySQL" step in CI |
| Build failed in CI but worked locally: `SimpleAuctions.Database` not found | CI log on PR #18 | Environment (`.gitignore` ignored `Database/DatabaseMigrator.cs`, so it was never committed) | File committed, `.gitignore` updated |
| Two people fixed the same CI problem at the same time | Merge conflict in `ci.yml` on PR #18 | Process | Kept one "Wait for MySQL" step. Lesson: tell the group before changing shared files |
| API did not start locally: "ALTER command denied" | Manual testing after `git pull` | Environment (the local database user could not change tables, and the new `DatabaseMigrator` needs that) | Gave the user all rights on `simple_car_auctions` |
| Buy now always gave `500` on `dev` | New Postman tests (folder "07 Buy now") | Code (PR #15 read the logged in user with `context.Session`, but PR #18 had removed sessions and added `AuthenticationSession`. Both PRs were green on their own, and the problem only showed after both were merged) | One line fixed in `BuyNowEndpoints.cs` (PR #23). Lesson: update the branch with the latest `dev` and run all tests before merging |
| Bid with text (`"abc"`) gave `500` instead of `400` (D-1) | Manual and exploratory testing, 7 Dec | JSON conversion failed before the endpoint ran | Fixed with `BadRequestExceptionHandler`. Regression test `BidApiTests.MalformedBidAmountReturnsBadRequest` covers text and a number outside the .NET `decimal` range. |
| Bid `99999999999` gave `500` instead of `400` (D-2) | Manual testing, 7 Dec; confirmed by Newman, 8 Dec | The value exceeds the MySQL `bids.amount` column's range | Fixed with a maximum bid check. `BidApiTests.BidAmountsMustFitDatabaseRange` checks rejection, persistence and the valid boundary. |
| Auction without starting price accepted any bid, because a missing price was read as 0 kr | Review | Code | PR #29: the bid is rejected with `400`. Test `BidWithoutStartPriceTest` also checks that no bid was saved |
| Two normal bids at the same moment were not locked against each other (listed as a risk in section 8) | Test plan review | Code | PR #27: only one bid is accepted when bids come at the same time, test added |
| Blocking a user twice: the test stayed green when the check in `AdminEndpoints` was removed, because the SQL also stopped it | Intentional error in PR #31 | Test (too weak) | The test now also checks the error message `already blocked` |
| Request without CSRF header seemed to give `201` (T-1) | Manual testing, 7 Dec | Test (error in the test script). Curl gives `400` as required | Script corrected in the notes, no code change |
| Wrong status in the filter, like `?status=closd`, was ignored and gave `200` with all auctions | Code coverage, 10 Dec (a line no test had run) | Code (missing validation) | PR #45: unknown status gives `400`. `InvalidStatusFilterTest` failed before the fix |
| `GET /api/auth/csrf` gave `500` on Render, so nobody could register, log in, bid or buy there. All tests were green and `/health` gave `200` | Code coverage, 10 Dec (the production settings in `Program.cs` were never tested), then a request to Render | Environment. Probable cause: the CSRF cookie requires HTTPS, but Render forwards requests to the app as HTTP (the Render log was not checked) | Set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` in Render. The endpoint now gives `200`. `CsrfCookie_IsOnlySecureInProduction` (PR #49) tests the cookie in production mode, but it would not find a wrong setting in Render |
| Buy now price with decimals, like 8000.50, was accepted | Comparing the code with our rules, 10 Dec | Code (missing rule) | PR #54: it gives `400`. `BuyNowPriceMustBeWholeKronorTest` failed before the fix |
| `startTime` was `null` in the response when an auction was created. The right time was saved in the database | Found by Sofia, 10 Dec | Code | Fixed in PR #53. `StartTimeIsInResponseTest` (PR #54) failed without the fix |
| The test for two buyers at the same time could be green by luck. A first new version put one purchase straight into the database instead of using the API | Code review of PR #54 | Test (too weak) | `ConcurrentBuyNowTest` now sends two real requests and holds both until they are ready to be saved |
| Auctions bought with buy now were still listed as active | Found by a group member, 11 Dec | Code (the list only checked the end time) | PR #54: they are listed as closed. Test `BoughtAuctionIsClosedTest` |
| 135 tests failed at once | `dotnet test` locally, 10 Dec | Environment (Docker did not respond, and the tests run their database in Docker) | Docker was restarted, no code change |
| Four tests in `BidRulesTests` were green for the wrong reason. They bid 0, 100 or 100.50 kr, which the 1000 kr rule always rejects, so they passed even without the rule they were named after | Going through all tests, 11 Dec | Test (too weak) | Bids changed to 1000 and 1000.50 kr, and `ZeroBidTest` checks the error message. With the end time rule removed on purpose, `LateBidTest` turned red |
| The PR #55 text said 100% branch coverage, but Coverlet counted 617 of 630 | Code review of PR #55 | Tool (ReportGenerator leaves out branches inside the endpoint lambdas) | Tests for the missing branches, and three small code changes that removed branches no request could reach. Coverlet now counts 624 of 624 |

### Intentional error (mutation check)

To check that our tests really protect the rules, we changed the minimum raise in `Rules/BidRules.cs` from 1000 to 500 on purpose (PR #20, closed without merge).

- CI turned red.
- Two tests caught it on two levels: `BidRulesTests.MinRaiseTest` (unit) and `BidApiTests.LowRaiseApiTest` (API, expected `400`, got `201`).
- All other 58 tests passed, so the failure pointed straight at the changed rule.

More intentional errors and bugs are listed in [TestLog-Niclas.md](TestLog-Niclas.md).

### Example: code, tests and documentation that did not match

Our rule is that all prices are in whole kronor. On 10 December we compared the rule with the code and saw that bids and starting prices followed it, but the buy now price did not. No test covered it.

| What | What we changed |
| --- | --- |
| Test | `BuyNowPriceMustBeWholeKronorTest`, written first and red before the fix |
| Code | `AuctionEndpoints.cs` rejects a buy now price with decimals |
| Documentation | Missed at first. The review of PR #54 pointed it out, and then [AuctionRules.md](AuctionRules.md) and the README were updated |

### How we checked code and tests made with AI

We used AI for suggestions. We did not trust a suggestion just because the test was green:

- New tests had to be red before the fix.
- We broke the code on purpose to see that the test turned red (see above).
- Another group member reviewed the pull request.

One example is the first new version of the test for two buyers at the same time. It was green, but the review of PR #54 showed that it skipped the API for one of the buyers. The test was rewritten.

## 8. Not covered and remaining risks

- **Mocking:** the admin endpoints, `GET /api/auth/login`, `GET /api/auth/admin` and `GET /api/users/{id}` use `IUserRepository`, so tests can replace it with a mock (see [Test.md](Test.md#mocking)). The other endpoints are tested against the real database.
- **Code coverage:** all lines and branches run in the tests. This shows that no code is untested, not that every test checks the right thing. The `BidRulesTests` problem in section 7 is an example.
- **Deploy:** the API runs on Render, see [CI.md](CI.md#deployment). The deploy job only checks that the health endpoint answers. The other tests do not run against the cloud environment.
- **Load and performance:** not tested.
- **Web interface (PR #56):** public HTTPS, complete browser workflows, the login limit behind the Render proxy and real mobile devices are not verified yet (from the PR description). A review found that "My bids" showed the user's own auctions instead of the auctions they bid on; Alice was asked to fix it. The coverage numbers in [Test.md](Test.md#current-code-coverage) were measured before the web interface was added.
- **Branches not up to date before merge:** GitHub does not require a branch to have the latest `dev` before merging. This is how the buy now bug got into `dev`. Possible fix: turn on "Require branches to be up to date before merging" in the ruleset.
- **Exploratory collection:** TM-01 to TM-08 were run with Newman on 8 December using a temporary copy with role switches, a wait, and assertions. This does not replace a human exploratory run in Postman. D-2 was fixed afterwards and verified with an API regression test; the collection has not been rerun since the fix.

## 9. Requirement coverage

Status of the assignment requirements on 9 December 2026.

| Requirement | Status | Evidence |
| --- | --- | --- |
| Manual testing with equivalence classes and boundary values, valid and invalid requests | Done | [ManualTesting.md](ManualTesting.md) sections 2 and 3. 62 requests run against the API. |
| Document observations and deviations | Done | [ManualTesting.md](ManualTesting.md) section 5: D-1 and D-2 (`500` on a text or huge bid amount), T-1 (error in the test script) |
| Test scripts with preconditions, test data, steps and expected results | Done | [ManualTesting.md](ManualTesting.md) section 4 (tables 4.1 to 4.5), with the Postman cases TM-01 to TM-08 mapped in |
| Record actual results | Done | Actual and Result columns in [ManualTesting.md](ManualTesting.md) section 4. 59 as expected, 2 deviations, 1 test error. Also in section 6 above. |
| What manual testing adds, and which cases to automate at which level | Done | [ManualTesting.md](ManualTesting.md) sections 6 and 7 |
| Unit tests of rules and validation, with mocks or other test doubles | Done | Rules are covered by `BidRulesTests`. `AdminEndpointsMockTests` uses a Moq-mocked repository (see section 8). |
| Integration tests with a real, separate, resettable test database | Done | Testcontainers MySQL 8.4, `ResetDatabaseAsync`, `TestDatabaseTests` |
| API tests: calls, status codes, responses, data effects, login, logout, allowed and denied access | Done | `BidApiTests`, `BuyNowApiTests`, `UserAuthenticationTests`, `AdminUserManagementTests`, `CsrfProtectionTests`, `AuctionResultTests`, `BidHistoryTests`. 180/180 passed locally on 11 December. |
| Use the manual scripts as the basis for automation | Done | `MalformedBidAmountReturnsBadRequest` covers D-1 and an out-of-range JSON number. Other cases are mapped in [ManualTesting.md](ManualTesting.md) section 7 (some are still candidates). |
| Analyze failed tests: code, test, data or environment, related to the requirements | Done | Section 7, column "Where was the error" |
| Verify fixes with regression tests | Done | `MalformedBidAmountReturnsBadRequest` protects the JSON-conversion fix; `BidAmountsMustFitDatabaseRange` covers D-2 and the database boundary. |
| Check with an intentional fault that a test detects it | Done | Mutation check in section 7 (PR #20): `MinRaiseTest` and `LowRaiseApiTest` caught it. In PR #31 every new test was checked the same way |
| Test plan: what and risks, manual vs automated and why, data and environment, results and limitations | Done | Sections 1 to 8 |
