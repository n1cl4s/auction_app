# Frontend and UI/UX

The auction application includes a browser-based frontend
prototype and a Postman Visualizer for displaying car auctions.

The frontend provides a graphical interface for the existing API
without replacing its business rules or database logic.

## Design

The interface uses a consistent visual design inspired by
traditional auction websites:

- Warm, neutral colors and serif headings.
- Car images and clearly structured auction cards.
- Consistent navigation, forms and buttons.
- Clear auction status and price information.
- Responsive layouts for desktop, tablet and mobile devices.
- Collapsible navigation and advanced filters on smaller screens.

## Architecture

The browser frontend uses HTML, CSS and JavaScript.

The application supports two frontend hosting modes:

- Integrated ASP.NET Core frontend for deployment.
- Python prototype for local development and regression testing.

The integrated frontend is served under `/app`.
The existing API endpoints remain unchanged.

The Python server serves the frontend and forwards supported
API requests to the existing ASP.NET Core API.

The frontend does not connect directly to MySQL.

The API remains responsible for authentication, authorization,
validation, auction rules and database operations.

### Request flow

Integrated frontend:

Browser -> ASP.NET Core frontend and API -> MySQL

Local prototype:

Browser -> Python frontend and API proxy -> ASP.NET Core API -> MySQL

The Postman Visualizer provides an additional way to display
auction data directly in Postman.

## Implemented functionality

| Feature | Description |
| --- | --- |
| Auction gallery | Displays cars, images, prices and auction status |
| Search | Searches auctions through the existing API |
| Filtering | Transmission, fuel type, maximum price and status |
| Sorting | Price, name, model year, mileage and end time |
| Auction details | Vehicle information, images, countdown and bid history |
| Registration | Creates an account through the API |
| Authentication | Login, logout and session-aware navigation |
| My profile | Displays the authenticated user's profile |
| My auctions | Displays auctions created by the current user |
| My bids | Displays auctions the current user has bid on |
| Create auction | Creates auctions with optional start and buy now prices |
| Image upload | Uploads supported PNG and JPEG images |
| Bidding | Submits bids through the existing API |
| Buy now | Submits direct purchase requests |
| Administration | Lists, blocks and unblocks users |
| Responsive layout | Adapts navigation, cards and forms to smaller screens |

## Security

The frontend uses the existing API security mechanisms:

- HTTP-only session cookies.
- CSRF tokens for state-changing requests.
- Server-side authentication and authorization.
- Account lockout and administrator blocking.
- API validation and auction rules.

The local API proxy also restricts supported routes, request
origins, content types and request body sizes.

Administrative navigation is only displayed when the API
confirms administrator access.

Hiding a button or navigation item is not considered an
authorization mechanism. Authorization remains enforced
by the API.

Passwords and database credentials must not be stored in
frontend source files or committed to the repository.

## Running locally

### Requirements

- .NET 10 SDK.
- Docker and MySQL 8.4.
- Python 3.
- Node.js for JavaScript syntax tests.
- A modern web browser.

Follow the database setup instructions in the
[project README](../README.md).

Use a dedicated local test database when testing registration,
auction creation, bidding, purchases or administration.

### Terminal 1: Start the API

Configure the database connection using .NET user-secrets
or an environment variable as described in the README.

Run:

    ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --urls http://localhost:5001

### Integrated frontend

After starting the API, open:

    http://localhost:5001/app

The integrated frontend does not require Python.

### Terminal 2: Start the optional Python prototype

From the repository root:

    python prototypes/auction-ui/server.py

Open:

    http://localhost:8080/

Keep both server terminals running while using the frontend
or executing integration tests.

### Terminal 3: Run frontend integration tests

    python -m unittest discover -s prototypes/auction-ui/tests -p "test_*.py" -v

Both servers and the test database must be available.
Alternatively, the [local workflow](CI.md#run-the-workflow-locally)
starts the prototype and a temporary API and database, then runs this suite
alongside the other automated tests.

## Automated testing

The frontend regression suite is located in:

`prototypes/auction-ui/tests/test_ui.py`

The suite uses Python unittest and the existing API.

| Test area | Result |
| --- | --- |
| Backend filtering and sorting (16 combinations) | PASS |
| Empty search results | PASS |
| Page availability | PASS |
| Anonymous access protection | PASS |
| Cross-origin request protection | PASS |
| CSRF protection | PASS |
| Unsupported API routes | PASS |
| HTML document structure | PASS |
| JavaScript syntax | PASS |
| Python syntax | PASS |

### Recorded test run

- Date: 2026-12-11.
- Environment: local development with dedicated MySQL test database.
- Test methods: 10.
- Passed: 10.
- Failed: 0.
- Execution time: 121.928 seconds.

All 10 test methods passed.

The filtering tests compare the auction IDs and ordering
displayed by the frontend against the existing API responses.

These tests verify integration consistency rather than
independently proving the correctness of every auction rule.

The existing xUnit and Postman tests remain responsible
for testing backend functionality and business rules.

## Manual functional testing

The frontend was also tested manually using a browser
and a dedicated local test database.

| Scenario | Recorded result |
| --- | --- |
| Account registration | PASS |
| Login and authenticated navigation | PASS |
| My profile | PASS |
| My auctions | PASS |
| Empty My bids view | PASS |
| Auction creation | PASS |
| Image upload | PASS |
| Bid submission | PASS |
| Direct purchase | PASS |
| Administrator navigation | PASS |
| Block user | PASS |
| Unblock user | PASS |

Database records were inspected to verify that auction
creation, image upload, bidding, direct purchase and
administrator actions produced the expected stored data.

### Example auction test

Prerequisites:

- Running API and frontend.
- Dedicated test database.
- Separate seller and buyer accounts.

Test data:

- Starting price: 25000 SEK.
- Bid: 26000 SEK.
- Buy now price: 65000 SEK.

Steps:

1. Log in as the seller.
2. Create an auction with an image and a buy now price.
3. Log in as the buyer.
4. Submit a valid bid.
5. Complete a direct purchase.
6. Inspect the auction response and database records.

Expected result:

- The auction and image are stored.
- The bid is recorded.
- The direct purchase is recorded.
- The auction ends and the buyer is identified as the winner.

Actual result:

- Auction creation, image upload and bidding succeeded.
- The purchase was recorded at 65000 SEK.
- The auction detail endpoint reported the auction as ended.
- The buyer was identified as the winner.
- The original bid remained in the bid history.

The observed differences in price and status information
are documented under Known limitations.

## Parity testing

The frontend was checked against the existing API,
documented auction rules and stored database records.

For example, the automated gallery tests compare the
frontend results with the API results for filtering and
sorting.

Manual database verification also checks that browser
actions produce the expected database changes.

This provides additional evidence beyond successful
HTTP responses alone.

## Postman Visualizer

The separate UI/UX Postman collection is located at:

`postman/auction-ui-ux.postman_collection.json`

The Visualizer source is located at:

`postman/visualizers/auction-gallery.js`

Import the collection into Postman, configure its base URL
to match the running API and execute Auction Gallery.

Open the Visualize tab to display the auction gallery.

The browser prototype provides the interactive user flows,
while the Postman Visualizer is intended for displaying
API data.

## Regression testing after dev integration

The frontend was updated to match the latest auction rules
after merging dev.

- Buy now prices must be entered in whole kronor.
- The maximum price filter uses whole kronor.
- Purchased auctions are excluded from active auctions.
- Purchased auctions are included in closed auctions.

Recorded regression results:

- Frontend integration tests: 10/10 passed after merging dev.
- Buy now status and duplicate ID checks: 6/6 passed.
- The selected maximum price was confirmed to match
  the URL parameter in the browser.

The previously identified auction status issue was resolved
by the backend changes in dev.

## Integrated frontend and Render deployment

The production frontend uses the existing ASP.NET Core application,
Dockerfile and Render deployment pipeline.

No separate Python service is required.

Planned public frontend URL:

    https://auction-app-wdol.onrender.com/app

The frontend and API use the same origin. Existing authentication,
authorization, CSRF protection and production cookie settings are retained.

### Automated verification

| Test area | Recorded result |
| --- | --- |
| Frontend endpoint and navigation tests | 25/25 PASS |
| Production frontend and security tests | 15/15 PASS |
| Docker Release build | PASS |
| Published frontend files | 11 files present |
| Environment and Python files in final image | None found |
| Docker startup in Production environment | PASS |
| Docker HTTP endpoint checks | 6/6 PASS |
| Existing API root and health endpoint | PASS |
| Responsive navigation visibility | PASS |

Production security tests use the HTTPS test client.

The existing CI pipeline runs the frontend xUnit tests together
with the backend regression suite.

The deployment workflow includes additional frontend HTTP checks.

### Deployment limitations

- Public Render deployment remains to be verified after merging.
- HTTPS authentication must be verified on the public service.
- IP-based rate limiting behind the Render proxy requires verification.
- Complete browser workflows and physical mobile testing remain necessary.
- Data Protection keys are not persisted across container replacement
  in the locally verified Docker configuration.
- In-memory sessions are lost when the application restarts.
- Users may need to authenticate again after deployment.

## Known limitations and remaining work

- The integrated frontend has been verified locally in Docker.
- Production deployment and HTTPS configuration remain
  to be verified.
- Automated tests do not yet cover complete authenticated
  browser workflows.
- Responsive layouts are implemented, but comprehensive
  cross-browser and physical mobile-device testing remains.
- The Python prototype regression suite runs in GitHub Actions with the API
  and a dedicated MySQL database.
- The frontend xUnit tests are included in the existing CI test command.
- The API auction detail response does not expose a
  separate completed purchase price.
- The highest bid must not be interpreted as the final
  sale price following a direct purchase.
- The Python prototype reuses the Postman Visualizer template.
- The integrated gallery is maintained separately and must remain
  consistent with the approved frontend design.

These limitations must be considered before production
release.

## Related documentation

- [Project README](../README.md)
- [API documentation](Api.md)
- [Auction rules](AuctionRules.md)
- [System design](Design.md)
- [Security](Security.md)
- [Test plan](TestPlan.md)
- [Manual testing](ManualTesting.md)
- [Definition of Done](DefinitionOfDone.md)
