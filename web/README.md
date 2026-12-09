# Web frontend

The web frontend uses Node.js 20 or later and its built-in modules; no npm packages are required to run it. It is intended for local development, not production deployment.

For a single-command local setup, including a dedicated database and sample auctions, see [Start the API and web UI together](../README.md#start-the-api-and-web-ui-together).

Alternatively, start each part manually:

1. Follow the [project setup](../README.md#getting-started) to start MySQL and the API in the Development environment.
2. From the repository root, run `node web/server.js` in another terminal.
3. Open `http://localhost:5173`.

The web server listens on localhost and proxies `/api/` requests to `http://localhost:5000`, so the browser uses the same origin for the UI, API requests and cookies. Set `API_URL` to another HTTP(S) API origin or `PORT` to change the web port. When running locally over HTTP, the API must use its Development environment so the authentication and CSRF cookies work.

The UI obtains a fresh CSRF token before each state-changing request. It supports account registration and login, browsing and filtering auctions, creating auctions, uploading PNG/JPEG images, bidding, buy now, personal auction lists and administrator user management. Administrator access must first be granted by an authorized database operator; see the [project setup](../README.md#6-make-someone-admin-if-you-need-it).

Auction details and image metadata are loaded separately for each listing. Status filtering uses the returned auction details so that purchases closed by buy now are shown as closed. The API's individual auction response does not currently include `startTime`, so the frontend obtains it from the auction list. Bidder and winner identities are shown as user IDs.

Run the request-helper tests with Node.js 20 or later from the repository root: `node --test web/tests/api.test.js`. These tests also run in CI.
