# API reference

This page lists the endpoints, filters and example request bodies. For setup, see the [README](../README.md). For the auction rules, see [AuctionRules.md](AuctionRules.md).

## CSRF protection for API clients

Before sending an unsafe HTTP request (for example POST, PUT, PATCH or DELETE):

1. Send `GET /api/auth/csrf`.
2. Keep the `SimpleAuctions.Csrf` cookie returned by the API.
3. Read the `token` value from the JSON response.
4. Send that value in the `X-CSRF-TOKEN` header and include the matching cookie in the next request.
5. Include the authentication cookie when authentication is required.

Obtain a fresh token after login or logout, as the token must match the current authentication context. Missing or invalid tokens and missing matching cookies are rejected with `400 Bad Request` when the request reaches CSRF validation. A valid CSRF token does not replace authentication or authorization.

The main Postman collection handles token retrieval automatically.

See [Security.md](Security.md) for implementation details and current limitations.

## Endpoints

| Method | Address | What it does | Login |
| --- | --- | --- | --- |
| GET | `/` | Checks that the API is running | No |
| GET | `/api/auth/csrf` | Obtain a CSRF request token and matching cookie | No |
| POST | `/api/users` | Register a user | No |
| GET | `/api/users/{id}` | Show your own user | Yes |
| POST | `/api/auth/login` | Log in | No |
| GET | `/api/auth/login` | Show who is logged in | Yes |
| DELETE | `/api/auth/login` | Log out | No |
| GET | `/api/auth/admin` | Check if you are admin | Admin |
| GET | `/api/admin/users` | List registered users | Admin |
| PATCH | `/api/admin/users/{id}/block` | Block a user with a reason | Admin |
| PATCH | `/api/admin/users/{id}/unblock` | Unblock a user | Admin |
| GET | `/api/auctions` | List auctions, with filters and sorting | No |
| GET | `/api/auctions/mine` | List your own auctions | Yes |
| GET | `/api/auctions/bidded` | List auctions you have bid on | Yes |
| GET | `/api/auctions/{id}` | Show an auction with bids and result | No |
| POST | `/api/auctions` | Create an auction | Yes |
| GET | `/api/auctions/{id}/bids` | List bids, highest first | No |
| POST | `/api/auctions/{id}/bids` | Place a bid | Yes |
| POST | `/api/auctions/{id}/buy-now` | Buy the auction at the buy now price | Yes |
| GET | `/api/auctions/{id}/images` | List images | No |
| GET | `/api/auctions/{id}/images/{imageId}` | Get one image | No |
| POST | `/api/auctions/{id}/images` | Upload an image (PNG or JPEG, max 5 MB) | Seller |

Unsafe HTTP methods require CSRF validation even when the Login column says No. See [CSRF protection for API clients](#csrf-protection-for-api-clients).

## Filters and sorting

You can add these to the address of `GET /api/auctions`:

| Parameter | Example | What it does |
| --- | --- | --- |
| `search` | `?search=volvo` | Searches in name and car model |
| `transmission` | `?transmission=manual` | Gearbox |
| `fuelType` | `?fuelType=petrol` | Fuel |
| `maxPrice` | `?maxPrice=500000` | Only auctions where the price is at most this |
| `active` | `?active=true` | `true` = ongoing, `false` = ended. A bought auction is ended |
| `status` | `?status=upcoming` | `upcoming` = not started, `active` = ongoing, `closed` = ended or bought. Other values give `400` |
| `sort` | `?sort=price` | Sort by `endtime`, `price`, `name`, `year` or `mileage` |
| `order` | `?order=desc` | `asc` = ascending (default), `desc` = descending |

## Examples

The examples below show request bodies. Obtain a CSRF token and include the required cookies and header before sending these requests. The credentials shown are examples only.

Register or log in:

```json
{ "email": "seller@example.test", "password": "DemoPassword123!" }
```

Block a user (administrator only):

```json
{ "reason": "Violation of auction rules." }
```

Create an auction:

```json
{
  "name": "Volvo PV444",
  "endTime": "2030-01-01T12:00:00Z",
  "carModel": "Volvo PV444",
  "modelYear": 1955,
  "mileageKm": 120000,
  "transmission": "manual",
  "fuelType": "petrol",
  "description": "Original condition.",
  "color": "black",
  "startingPrice": 100000,
  "buyNowPrice": 250000
}
```

Place a bid:

```json
{ "amount": 101000 }
```

Examples of how to upload images are in [AuctionImages.http](../AuctionImages.http). Include a valid CSRF token and matching cookie when uploading images; older HTTP examples may need to be adapted.
