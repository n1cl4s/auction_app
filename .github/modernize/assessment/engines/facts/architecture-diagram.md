# Architecture Diagram

This overview shows the runtime request path and the main code-level dependencies in the Auction API. The application serves its browser UI and HTTP API from one ASP.NET Core host.

## Application Architecture

<!-- mermaid-checked: no \n, no em-dash/en-dash, no {} in labels, subgraphs are id["label"], arrows are -->|"label"|, all subgraphs closed by end, ids unique -->
```mermaid
flowchart TD
    subgraph ClientLayer["Clients"]
        Browser["Browser UI at /app"]
        ApiClient["Postman or HTTP client"]
    end
    subgraph ApplicationLayer["ASP.NET Core API - .NET 10"]
        Security["Security middleware and rate limiting"]
        EndpointGroups["Minimal API endpoint groups"]
        Repositories["SQL repositories"]
        BidRulesNode["BidRules"]
        SessionManager["AuthenticationSession"]
        MemoryState[("In-process security state")]
        Migrator["DatabaseMigrator"]
    end
    subgraph DataLayer["Data storage"]
        MySQL[("MySQL 8.4")]
    end

    Browser -->|"HTTP and JSON"| Security
    ApiClient -->|"HTTP and JSON"| Security
    Security -->|"validated requests"| EndpointGroups
    EndpointGroups -->|"data operations"| Repositories
    Repositories -->|"bid validation"| BidRulesNode
    Repositories -->|"parameterized SQL"| MySQL
    EndpointGroups -->|"login and logout"| SessionManager
    SessionManager -->|"active session IDs"| MemoryState
    Security -->|"session and login limit state"| MemoryState
    Migrator -->|"schema updates before serving requests"| MySQL
```

### Technology Stack Summary

| Layer | Technology | Version | Purpose |
| --- | --- | --- | --- |
| Client | Browser UI and Postman | - | Uses the API; the UI is served under `/app` by the API host. |
| API host | ASP.NET Core Minimal APIs | .NET 10 | Serves HTTP endpoints and the browser UI. |
| Security | Cookie authentication, antiforgery, middleware, rate limiting | .NET 10 | Handles authentication, session validation, authorization, CSRF checks and login limits. |
| Business rules | Endpoint handlers and `BidRules` | Project code | Applies request checks and auction bid rules. |
| Data access | Repositories and MySqlConnector | 3.0.0 | Runs parameterized SQL against MySQL. |
| Persistent storage | MySQL | 8.4 | Stores accounts, auctions, bids, images, purchases and audit events. |
| In-process state | Memory cache and rate limiter | .NET 10 | Stores active session IDs and per-IP login rate-limit state. |

### Data Storage & External Services

Repositories use MySqlConnector to persist users, auctions, bids, auction images, Buy Now purchases and security audit events in MySQL. `DatabaseMigrator` updates the required schema during startup before the API accepts requests. Active authentication session IDs and login rate-limit state are held in application memory; no external runtime API, cache or message broker was identified in the project configuration.

### Key Architectural Decisions

- Minimal API endpoint groups receive repositories through dependency injection; there is no separate service layer in the request path.
- Repositories use parameterized SQL, while bid validation is isolated in `BidRules`.
- Security middleware validates cookies, sessions, authorization and CSRF; schema updates run at startup under a MySQL advisory lock.

## Component Relationships

<!-- mermaid-checked: no \n, no em-dash/en-dash, no {} in labels, subgraphs are id["label"], arrows are -->|"label"|, all subgraphs closed by end, ids unique -->
```mermaid
flowchart LR
    subgraph StartupLayer["Startup"]
        cProgram["Program.cs"]
        cMigrator["DatabaseMigrator"]
    end
    subgraph PresentationLayer["HTTP endpoints"]
        cAuth["AuthEndpoints"]
        cUsers["UserEndpoints"]
        cAuctions["AuctionEndpoints"]
        cBids["BidEndpoints"]
        cBuyNow["BuyNowEndpoints"]
        cImages["AuctionImageEndpoints"]
        cAdmin["AdminEndpoints"]
        cFrontend["FrontendEndpoints"]
    end
    subgraph SecurityLayer["Security"]
        cPipeline["ASP.NET Core middleware pipeline"]
        cSessionMiddleware["SessionSecurityMiddleware"]
        cCsrf["CsrfProtectionMiddleware"]
        cSession["AuthenticationSession"]
        cMemory[("In-memory session state")]
        cRateLimiter["Login rate limiter"]
    end
    subgraph DataAccessLayer["Data access and rules"]
        cUserRepo["UserRepository"]
        cAuctionRepo["AuctionRepository"]
        cBidRepo["BidRepository"]
        cImageRepo["AuctionImageRepository"]
        cPurchaseRepo["BuyNowPurchaseRepository"]
        cAuditRepo["AuditLogRepository"]
        cRules["BidRules"]
        cDatabase[("MySQL 8.4")]
    end

    cProgram -->|"configures"| cPipeline
    cProgram -->|"maps"| cAuth
    cProgram -->|"maps"| cUsers
    cProgram -->|"maps"| cAuctions
    cProgram -->|"maps"| cBids
    cProgram -->|"maps"| cBuyNow
    cProgram -->|"maps"| cImages
    cProgram -->|"maps"| cAdmin
    cProgram -->|"maps"| cFrontend
    cProgram -->|"runs before requests"| cMigrator
    cMigrator -->|"updates schema"| cDatabase
    cPipeline -->|"runs"| cSessionMiddleware
    cPipeline -->|"runs"| cCsrf
    cPipeline -->|"uses"| cRateLimiter
    cAuth -->|"signs in and out"| cSession
    cSessionMiddleware -->|"checks"| cSession
    cSessionMiddleware -->|"checks user status"| cUserRepo
    cSession -->|"stores active IDs"| cMemory
    cAuth -->|"reads accounts and writes events"| cUserRepo
    cAuth -->|"writes security events"| cAuditRepo
    cUsers -->|"reads and creates users"| cUserRepo
    cAdmin -->|"manages accounts"| cUserRepo
    cAdmin -->|"writes security events"| cAuditRepo
    cAuctions -->|"reads and creates auctions"| cAuctionRepo
    cAuctions -->|"reads bids and purchases"| cBidRepo
    cAuctions -->|"reads purchases"| cPurchaseRepo
    cBids -->|"reads auctions"| cAuctionRepo
    cBids -->|"creates bids"| cBidRepo
    cBuyNow -->|"checks auctions and bids"| cAuctionRepo
    cBuyNow -->|"stores purchases"| cPurchaseRepo
    cImages -->|"checks auctions"| cAuctionRepo
    cImages -->|"reads and writes images"| cImageRepo
    cBidRepo -->|"validates bids"| cRules
    cUserRepo -->|"SQL"| cDatabase
    cAuctionRepo -->|"SQL"| cDatabase
    cBidRepo -->|"SQL"| cDatabase
    cImageRepo -->|"SQL"| cDatabase
    cPurchaseRepo -->|"SQL"| cDatabase
    cAuditRepo -->|"SQL"| cDatabase
```

### Component Inventory

| Component | Layer | Type | Responsibility |
| --- | --- | --- | --- |
| `Program.cs` | Startup | Composition root | Registers dependencies, configures security and middleware, runs migrations, and maps endpoint groups. |
| `AuthEndpoints`, `UserEndpoints` | Presentation | Minimal API endpoints | Handle authentication and user operations. |
| `AuctionEndpoints`, `BidEndpoints`, `BuyNowEndpoints` | Presentation | Minimal API endpoints | Handle auctions, bids and direct purchases. |
| `AuctionImageEndpoints`, `AdminEndpoints`, `FrontendEndpoints` | Presentation | Minimal API endpoints | Handle image operations, administration and UI files served under `/app`. |
| `SessionSecurityMiddleware` | Security | Middleware | Validates authenticated user and active session state. |
| `CsrfProtectionMiddleware` | Security | Middleware | Enforces antiforgery checks for unsafe requests. |
| `AuthenticationSession` | Security | Static session component | Issues and revokes session IDs and authentication cookies. |
| `UserRepository`, `AuctionRepository` | Data access | SQL repositories | Read and update user and auction records. |
| `BidRepository`, `AuctionImageRepository` | Data access | SQL repositories | Persist bids and image data or metadata. |
| `BuyNowPurchaseRepository`, `AuditLogRepository` | Data access | SQL repositories | Persist purchase records and security events. |
| `BidRules` | Business rules | Static rule component | Validates bid amounts and auction constraints. |
| `DatabaseMigrator` | Startup and data | Schema migration | Adds required schema elements before serving requests. |
| MySQL | Data storage | Relational database | Stores application and audit data. |
