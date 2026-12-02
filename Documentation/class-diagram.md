# Class diagram

These are the class diagrams for the auction API. They are drawn with [Mermaid](https://mermaid.js.org/), so GitHub shows them as pictures right away. If the code changes, you just update the text here.

The diagrams show the code as it looks on `dev` on 1 December 2026.

## 1. Models and how they are connected

These classes are in `Models/` and match the tables in the database (`Database/car-auctions.sql`).

```mermaid
classDiagram
    direction LR

    class User {
        +int Id
        +string Email
        +string PasswordHash
        +bool IsAdmin
    }

    class Auction {
        +int Id
        +string Name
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

- All models are `record`. They only hold data and have no methods.
- The classes point to each other with ids, for example `SellerId` and `AuctionId`, not with objects. This is because they are read straight from the database with SQL.
- In `Auction`, everything after `SellerId` can be empty (`null`). The car fields and prices are optional in the code, but the API requires a starting price when you create an auction.
- An auction can only be bought directly once. That is why it is `0..1` between `Auction` and `BuyNowPurchase`.
- `ended`, `currentPrice` and `winnerId` are not saved. They are calculated every time you get an auction.

## 2. How the code is split into layers

A request goes from an endpoint to a repository, which talks to the database. The bid rules are in their own class so they can be tested without a database.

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

    class UserRepository {
        +GetByEmail(email) User
        +GetById(id) User
        +Create(email, passwordHash) User
        +SetAdminAsync(id, isAdmin) bool
    }
    class AuctionRepository {
        +GetAll(search, transmission, fuelType, maxPrice, active, sort, order) List~Auction~
        +GetBySeller(sellerId) List~Auction~
        +GetById(id) Auction
        +Create(name, endTime, sellerId, carDetails, startingPrice, buyNowPrice) Auction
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

    UserEndpoints ..> UserRepository
    AuthEndpoints ..> UserRepository
    AuctionEndpoints ..> AuctionRepository
    AuctionEndpoints ..> BidRepository
    BidEndpoints ..> AuctionRepository
    BidEndpoints ..> BidRepository
    AuctionImageEndpoints ..> AuctionRepository
    AuctionImageEndpoints ..> AuctionImageRepository
    BidRepository ..> BidRules
```

**Good to know**

- The dashed arrow means "uses".
- The endpoint classes are `static` and only register the addresses in `Program.cs`. The logic itself is in lambda functions inside them.
- Repositories are created with dependency injection (`AddScoped` in `Program.cs`) and get the connection string from the configuration.
- `BidRepository.Create` gets the auction and the highest bid, and then asks `BidRules.Validate` if the bid is valid. `Validate` returns an error message, or `null` if the bid is OK.
- `BidResult` in the diagram stands for what `Create` returns: the bid, an error message and two flags (`Found` and `Forbidden`).
- `BuyNowPurchaseRepository` exists but is not used by any endpoint yet. Buy now has no endpoint.

## 3. DTOs

The DTOs in `DTOs/` are what is sent in to and out from the API.

| DTO | Used for | Fields |
| --- | --- | --- |
| `CreateUserDto` | Register user | Email, Password |
| `LoginDto` | Log in | Email, Password |
| `UserResponseDto` | Response with user | Id, Email (never password) |
| `CreateAuctionDto` | Create auction | Name, EndTime, car fields, StartingPrice, BuyNowPrice |
| `CreateBidDto` | Place bid | Amount |
| `AuctionImageResponse` | Response with image info | Id, DisplayOrder, ContentType, Url |
