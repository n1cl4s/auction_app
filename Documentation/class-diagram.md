# Klassdiagram

Här är klassdiagrammen för auktions-API:et. De är ritade med [Mermaid](https://mermaid.js.org/), så GitHub visar dem som bilder direkt. Om koden ändras uppdaterar man bara texten här.

Diagrammen visar koden som den ser ut på `dev` den 1 december 2026.

## 1. Modeller och hur de hänger ihop

De här klasserna finns i `Models/` och motsvarar tabellerna i databasen (`Database/car-auctions.sql`).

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

    User "1" --> "0..*" Auction : säljer
    User "1" --> "0..*" Bid : lägger
    Auction "1" --> "0..*" Bid : har
    Auction "1" --> "0..*" AuctionImageMetadata : har
    Auction "1" --> "0..1" BuyNowPurchase : kan köpas direkt
    User "1" --> "0..*" BuyNowPurchase : köper
```

**Att tänka på**

- Alla modeller är `record`. De håller bara data och har inga metoder.
- Klasserna pekar på varandra med id:n, till exempel `SellerId` och `AuctionId`, inte med objekt. Det är för att de läses direkt från databasen med SQL.
- I `Auction` får allt efter `SellerId` vara tomt (`null`). Bilfälten och priserna är valfria i koden, men API:et kräver startpris när man skapar en auktion.
- En auktion kan bara köpas direkt en gång. Därför är det `0..1` mellan `Auction` och `BuyNowPurchase`.
- `ended`, `currentPrice` och `winnerId` sparas inte. De räknas ut varje gång man hämtar en auktion.

## 2. Hur koden är uppdelad i lager

Ett anrop går från en endpoint till en repository, som pratar med databasen. Budreglerna ligger i en egen klass så att de kan testas utan databas.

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

**Att tänka på**

- Den streckade pilen betyder "använder".
- Endpoint-klasserna är `static` och registrerar bara adresserna i `Program.cs`. Själva logiken ligger i lambdafunktioner inuti dem.
- Repositories skapas med dependency injection (`AddScoped` i `Program.cs`) och får anslutningssträngen från konfigurationen.
- `BidRepository.Create` hämtar auktionen och högsta budet och frågar sedan `BidRules.Validate` om budet är giltigt. `Validate` returnerar ett felmeddelande, eller `null` om budet är okej.
- `BidResult` i diagrammet står för det som `Create` returnerar: budet, ett felmeddelande och två flaggor (`Found` och `Forbidden`).
- `BuyNowPurchaseRepository` finns men används inte av någon endpoint än. Köp nu saknar endpoint.

## 3. DTO:er

DTO:erna i `DTOs/` är det som skickas in till och ut från API:et.

| DTO | Används till | Fält |
| --- | --- | --- |
| `CreateUserDto` | Registrera användare | Email, Password |
| `LoginDto` | Logga in | Email, Password |
| `UserResponseDto` | Svar med användare | Id, Email (aldrig lösenord) |
| `CreateAuctionDto` | Skapa auktion | Name, EndTime, bilfält, StartingPrice, BuyNowPrice |
| `CreateBidDto` | Lägga bud | Amount |
| `AuctionImageResponse` | Svar med bildinfo | Id, DisplayOrder, ContentType, Url |
