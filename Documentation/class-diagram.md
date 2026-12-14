# Class diagram

These are the class diagrams for the auction API. They are drawn with [Mermaid](https://mermaid.js.org/), so GitHub renders them directly. If the code changes, update the diagrams in this file.

The diagrams were last updated on 12 December 2026.

The diagrams show the main responsibilities and dependencies. Method signatures are simplified, and not every private member, nullable type or asynchronous return type is shown.

## 1. Models and how they are connected

These models are in `Models/` and represent data from the car-auction database (`Database/car-auctions.sql`).

```mermaid
classDiagram
    direction LR

    class User {
        +int Id
        +string Email
        +string PasswordHash
        +bool IsAdmin
        +FailedLoginAttempts
        +LockoutEnd
        +IsBlocked
        +BlockedAt
        +BlockedBy
        +BlockReason
        +SessionVersion
    }

    class Auction {
        +int Id
        +string Name
        +DateTimeOffset StartTime
        +DateTimeOffset EndTime
        +int SellerId
        +string CarModel
        +int ModelYear
        +uint MileageKm
        +string Transmission
        +string FuelType
        +string Description
        +string Color
        +decimal StartingPrice
        +decimal BuyNowPrice
    }

    class Bid {
        +int Id
        +decimal Amount
        +DateTimeOffset Time
        +int BuyerId
        +int AuctionId
    }

    class BuyNowPurchase {
        +int AuctionId
        +int BuyerId
        +decimal Price
        +DateTimeOffset PurchasedAt
    }

    class AuctionImageMetadata {
        +int Id
        +uint DisplayOrder
        +string ContentType
    }

    User "1" --> "0..*" Auction : sells
    User "1" --> "0..*" Bid : places
    Auction "1" --> "0..*" Bid : has
    Auction "1" --> "0..*" AuctionImageMetadata : has
    Auction "1" --> "0..1" BuyNowPurchase : can be bought directly
    User "1" --> "0..*" BuyNowPurchase : buys
```

**Good to know**

- The models are records that represent data. Relationships use IDs such as `SellerId` and `AuctionId`, not navigation objects, because data is read directly using SQL.
- The user model includes administrator privileges, failed login attempts, lockout information, blocking information and a session version. The security members are shown without CLR types to keep the diagram independent of unverified type and nullability details.
- In `Auction`, only the optional car fields and prices (`CarModel` to `BuyNowPrice`) can be nullable in the model. `StartTime` is not nullable. The API requires a starting price when creating an auction.
- An auction can only have one Buy Now purchase record, which is why the relationship is `0..1`.
- `ended`, `currentPrice` and `winnerId` are calculated rather than stored as separate auction columns.
- Password hashes belong to the stored user model and must not be included in API user responses.

### Security-related database data

The `users` table stores account security information. Active session IDs and IP-based rate-limit counters are kept in application memory instead of MySQL.

The `audit_logs` table stores security events:

| Column | Purpose |
| --- | --- |
| `id` | Audit record identifier |
| `event_type` | Type of security event |
| `actor_user_id` | Optional ID of the user performing the action |
| `target_user_id` | Optional ID of the affected user |
| `details` | Optional event details |
| `created_at` | UTC creation timestamp |

Audit records retain historical user IDs without foreign-key constraints to the `users` table. This table is documented separately because its database structure does not imply a corresponding C# model class.

## 2. How the code is split into layers

A request goes through the security pipeline before reaching an endpoint. Endpoints use repositories to access MySQL. The bid rules are in their own class so they can be tested independently of the database.

```mermaid
classDiagram
    direction TB

    class UserEndpoints {
        <<static>>
        +MapUserEndpoints(app)
    }
    class AuthEndpoints {
        <<static>>
        +MapAuthEndpoints(app)
    }
    class AdminEndpoints {
        <<static>>
        +MapAdminEndpoints(app)
    }
    class AuctionEndpoints {
        <<static>>
        +MapAuctionEndpoints(app)
    }
    class BidEndpoints {
        <<static>>
        +MapBidEndpoints(app)
    }
    class AuctionImageEndpoints {
        <<static>>
        +MapAuctionImageEndpoints(app)
    }
    class BuyNowEndpoints {
        <<static>>
        +MapBuyNowEndpoints(app)
    }
    class IUserRepository {
        <<interface>>
    }

    class UserRepository {
        +GetByEmail(email) User
        +GetById(id) User
        +Create(email, passwordHash) User
        +SetAdminAsync(id, isAdmin) bool
        +IncrementFailedLoginAttemptsAsync()
        +ResetFailedLoginAttemptsAsync()
        +GetAllUsersAsync()
        +BlockUserAsync()
        +UnblockUserAsync()
    }
    class AuctionRepository {
        +GetAll(search, transmission, fuelType, maxPrice, active, sort, order, status) List~Auction~
        +GetBySeller(sellerId) List~Auction~
        +GetByBidder(bidderId) List~Auction~
        +GetById(id) Auction
        +Create(name, endTime, sellerId, carDetails, startingPrice, buyNowPrice, startTime) Auction
    }
    class BidRepository {
        +GetByAuction(auctionId) List~Bid~
        +Create(auctionId, amount, buyerId) BidResult
    }
    class AuctionImageRepository {
        +GetByAuction(auctionId) List~AuctionImageMetadata~
        +GetById(auctionId, imageId) AuctionImageContent
        +Create(auctionId, imageData, contentType) AuctionImageMetadata
    }
    class BuyNowPurchaseRepository {
        +GetByAuction(auctionId) BuyNowPurchase
        +Create(auctionId, buyerId, price) BuyNowPurchase
    }

    class BidRules {
        <<static>>
        +Validate(amount, endTime, now, sellerId, buyerId, highestBid, startPrice) string
    }
    class AuthenticationSession {
        <<static>>
    }

    UserEndpoints ..> UserRepository
    AuthEndpoints ..> UserRepository
    UserEndpoints ..> IUserRepository
    AuthEndpoints ..> IUserRepository
    AdminEndpoints ..> IUserRepository
    IUserRepository <|.. UserRepository
    AuctionEndpoints ..> AuctionRepository
    AuctionEndpoints ..> BidRepository
    AuctionEndpoints ..> BuyNowPurchaseRepository
    BuyNowEndpoints ..> AuctionRepository
    BuyNowEndpoints ..> BidRepository
    BuyNowEndpoints ..> BuyNowPurchaseRepository
    BidEndpoints ..> AuctionRepository
    BidEndpoints ..> BidRepository
    AuctionImageEndpoints ..> AuctionRepository
    AuctionImageEndpoints ..> AuctionImageRepository
    BidRepository ..> BidRules
    UserEndpoints ..> AuthenticationSession
    AuthEndpoints ..> AuthenticationSession
    AdminEndpoints ..> AuthenticationSession
    AuctionEndpoints ..> AuthenticationSession
    BidEndpoints ..> AuthenticationSession
    AuctionImageEndpoints ..> AuthenticationSession
    BuyNowEndpoints ..> AuthenticationSession
```

**Good to know**

- The dashed arrow means "uses" or "depends on".
- The endpoint classes are static and register routes in `Program.cs`. Request handling is implemented in the registered handlers.
- Repositories are configured with dependency injection and use the database connection string.
- `BidRepository.Create` locks the auction, gets the highest bid, and uses `BidRules.Validate` to validate the bid. Validation returns an error message or `null` when the bid is valid.
- `BidResult` represents the result of creating a bid, including the bid, an error message and the `Found` and `Forbidden` flags.
- The `UserRepository` manages login failures, lockouts, administrator user listings and blocking operations. Security method parameters and return types are omitted in this overview; refer to the implementation for exact signatures.
- `BuyNowEndpoints` handles `POST /api/auctions/{id}/buy-now` and saves the purchase with `BuyNowPurchaseRepository`.

## 3. Authentication and security classes

The following diagram focuses on the security components added to or used by the API.

```mermaid
classDiagram
    direction TB

    class Program {
        <<configuration>>
    }
    class AuthEndpoints {
        <<static>>
        +MapAuthEndpoints(app)
    }
    class AdminEndpoints {
        <<static>>
        +MapAdminEndpoints(app)
    }
    class AuthenticationSession {
        <<static>>
        +SignInAsync()
        +SignOutAsync()
        +GetUserId()
        +GetSessionVersion()
        +IsActive()
    }
    class SessionSecurityMiddleware
    class CsrfProtectionMiddleware
    class DatabaseMigrator
    class UserRepository
    class IMemoryCache {
        <<interface>>
    }
    class IAntiforgery {
        <<interface>>
    }
    class CookieAuthentication {
        <<framework>>
    }
    class PasswordHasher {
        <<framework>>
    }

    Program ..> DatabaseMigrator : startup
    Program ..> AuthEndpoints : maps routes
    Program ..> AdminEndpoints : maps routes
    Program ..> CookieAuthentication : configures
    Program ..> IMemoryCache : registers
    Program ..> IAntiforgery : configures
    Program ..> SessionSecurityMiddleware : registers
    Program ..> CsrfProtectionMiddleware : registers
    AuthEndpoints ..> UserRepository
    AuthEndpoints ..> PasswordHasher : verifies credentials
    AuthEndpoints ..> AuthenticationSession
    AdminEndpoints ..> UserRepository
    AdminEndpoints ..> AuthenticationSession
    SessionSecurityMiddleware ..> UserRepository
    SessionSecurityMiddleware ..> AuthenticationSession
    AuthenticationSession ..> IMemoryCache : active session IDs
    AuthenticationSession ..> CookieAuthentication : sign in and out
    CsrfProtectionMiddleware ..> IAntiforgery : validates requests
```

| Component | Responsibility |
| --- | --- |
| `Security/AuthenticationSession.cs` | Creates new session IDs, revokes previous client sessions, signs users out and checks active session IDs. |
| `Middleware/SessionSecurityMiddleware.cs` | Checks the authenticated user, blocking status, session version and active session ID on incoming requests. |
| `Middleware/CsrfProtectionMiddleware.cs` | Validates CSRF tokens and cookies for unsafe HTTP methods. |
| `Database/DatabaseMigrator.cs` | Adds missing security columns, `auctions.start_time` and the audit log table during startup. |
| `AuthEndpoints` | Handles login, logout and authentication checks. |
| `AdminEndpoints` | Handles user listing, blocking and unblocking with administrator access checks. |
| `UserRepository` | Stores account security state and applies security-related account updates in MySQL. |
| `IMemoryCache` | Stores active session IDs in application memory. |
| `IAntiforgery` | ASP.NET Core service for antiforgery token generation and validation. |

`CookieAuthentication` and `PasswordHasher` represent ASP.NET Core framework functionality rather than new project classes. `Program.cs` configures the rate limiter and maps the CSRF token endpoint (`GET /api/auth/csrf`). Security audit records are persisted to MySQL; this diagram does not attempt to show every audit-writing dependency.

## 4. Request pipeline and session lifecycle

The following is a flow diagram rather than a class diagram. It shows the order of the configured middleware.

```mermaid
flowchart TD
    A[Incoming HTTP request] --> B[Exception handling]
    B --> C[Routing]
    C --> D[Rate limiting]
    D --> E[Cookie authentication]
    E --> F[SessionSecurityMiddleware]
    F --> G[Authorization]
    G --> H[CsrfProtectionMiddleware]
    H --> I[REST endpoint]
    I --> J[Repositories and business rules]
    J --> K[(MySQL)]
```

A request may be rejected before reaching the endpoint. Rate-limited login requests receive `429`, invalid authenticated sessions receive `401`, and requests rejected by CSRF validation receive `400`. Endpoint-specific access checks can also return `401` or `403`.

### Login, session rotation and CSRF

```mermaid
sequenceDiagram
    participant C as API client
    participant A as Auction API
    participant U as UserRepository
    participant S as AuthenticationSession
    participant M as IMemoryCache

    C->>A: GET /api/auth/csrf
    A-->>C: Request token and CSRF cookie
    C->>A: POST /api/auth/login with token and cookie
    A->>U: Read user and account status
    Note over A,U: Verify credentials and login restrictions
    A->>S: Sign in after successful validation
    S->>M: Revoke previous session ID if present
    S->>M: Store new active session ID
    S-->>A: Issue authentication cookie
    A-->>C: 200 OK and authentication cookie
    C->>A: GET /api/auth/csrf with authentication cookie
    A-->>C: Token for authenticated context
```

- The authentication cookie is `SimpleAuctions.Session`.
- The CSRF cookie is `SimpleAuctions.Csrf`; the request token is sent in the `X-CSRF-TOKEN` header.
- The CSRF token must match the cookie and authentication context.
- Blocking increments the user's session version. Unblocking does not restore old sessions.
- Logging out revokes the active session ID. A successful login rotates the session presented by the client, not all other sessions belonging to that user.
- Application restarts invalidate active in-memory sessions. Account lockout and blocking information remain stored in MySQL.

For detailed security rules and limitations, see [Security.md](Security.md).

## 5. DTOs

The DTOs in `DTOs/` describe data sent to and from the API. The following table lists their principal fields, not every member.

| DTO | Used for | Fields |
| --- | --- | --- |
| `CreateUserDto` | Register user | Email, Password |
| `LoginDto` | Log in | Email, Password |
| `UserResponseDto` | Response with user | Id, Email; never Password or PasswordHash |
| `CreateAuctionDto` | Create auction | Name, StartTime (optional), EndTime, car fields, StartingPrice, BuyNowPrice |
| `CreateBidDto` | Place bid | Amount |
| `AuctionImageResponse` | Response with image info | Id, DisplayOrder, ContentType, Url |

Administrator user-list responses include account security information without exposing password data. Blocking accepts a JSON request with a `reason` field. The CSRF endpoint returns a JSON object with a `token` field. These contracts are described without assuming a particular DTO class name.

## 6. Integration test architecture

```mermaid
classDiagram
    direction TB
    class AuctionApiFixture
    class AuctionApiFactory
    class CsrfTokenHandler {
        +SendAsync()
    }
    class DelegatingHandler {
        <<framework>>
    }
    class CookieContainerHandler {
        <<framework>>
    }
    class UserAuthenticationTests
    class AdminUserManagementTests
    class CsrfProtectionTests
    class AuditLoggingTests
    class DatabaseMigrationTests
    class TestApi {
        <<test server>>
    }
    class MySqlTestcontainer {
        <<test infrastructure>>
    }

    AuctionApiFixture ..> AuctionApiFactory
    AuctionApiFixture ..> MySqlTestcontainer
    AuctionApiFactory ..> TestApi
    AuctionApiFactory ..> CsrfTokenHandler
    AuctionApiFactory ..> CookieContainerHandler
    DelegatingHandler <|-- CsrfTokenHandler
    UserAuthenticationTests ..> AuctionApiFixture
    AdminUserManagementTests ..> AuctionApiFixture
    CsrfProtectionTests ..> AuctionApiFixture
    AuditLoggingTests ..> AuctionApiFixture
    DatabaseMigrationTests ..> MySqlTestcontainer : separate legacy database
```

- `AuctionApiFixture` configures the isolated MySQL database and test API.
- `AuctionApiFactory` creates test clients with optional automatic CSRF handling.
- `CsrfTokenHandler` obtains and attaches tokens for unsafe HTTP requests. Cookie handling preserves the matching cookies.
- `CsrfProtectionTests` can disable automatic token handling to test missing, invalid and valid tokens explicitly.
- `UserAuthenticationTests` includes session rotation verification.
- `AdminUserManagementTests` verifies user management and invalidation of previous sessions.
- `AuditLoggingTests` verifies security events in the database.
- `DatabaseMigrationTests` uses a separate legacy-schema container and verifies existing data preservation and repeated startup.

The test server and MySQL container boxes represent test infrastructure, not additional project class declarations. The diagram focuses on the security-related tests rather than every test class.

## Related documentation

- [Auction API design](Design.md)
- [Authentication and security](Security.md)
- [Project README](../README.md)
- [Test documentation](Test.md)
- [Database testing](DatabaseTest.md)
- [Postman tests](../postman/README.md)
