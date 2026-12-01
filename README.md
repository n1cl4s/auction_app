# MalmoCodeLab Auction

Det här är ett API för bilauktioner. Det är byggt i C# och .NET 10 och sparar allt i en MySQL-databas. Vi gör det i kursen **Test, integration, leverans** (MAI26MA), och vi utgick från [WeeHorse/simple-auctions](https://github.com/WeeHorse/simple-auctions).

En säljare lägger upp en bil med ett startpris och kan också sätta ett köp nu-pris. Köpare lägger bud, och varje nytt bud måste vara minst 1000 kr högre än det förra. När tiden är slut vinner den som har lagt högst bud.

## Innehåll

- [Det här behöver du](#det-här-behöver-du)
- [Kom igång](#kom-igång)
- [Köra testerna](#köra-testerna)
- [Testdatabas och testdata](#testdatabas-och-testdata)
- [Driftsatt API](#driftsatt-api)
- [Regler för auktionerna](#regler-för-auktionerna)
- [Endpoints](#endpoints)
- [Mappar i projektet](#mappar-i-projektet)
- [Det som inte är klart och risker](#det-som-inte-är-klart-och-risker)
- [Gruppen](#gruppen)

Fler dokument:

| Fil | Vad den handlar om |
| --- | --- |
| [Documentation/Design.md](Documentation/Design.md) | Hur systemet är uppbyggt |
| [Test.md](Test.md) | De automatiska testerna |
| [DatabaseTest.md](DatabaseTest.md) | Exempelbilar och bilder för testdatabasen |
| [postman/README.md](postman/README.md) | Våra Postman-tester och hur man kör dem |

## Det här behöver du

- .NET 10 SDK
- Docker (för databasen och för testerna)
- MySQL 8.4, vi kör den i Docker
- Postman om du vill testa API:et för hand

## Kom igång

### 1. Klona repot

```bash
git clone https://github.com/n1cl4s/auction_app.git
cd auction_app
```

### 2. Starta MySQL i Docker

Hoppa över det här om du redan har en MySQL-container igång.

```bash
docker run -d --name auction-mysql -e MYSQL_ROOT_PASSWORD=ditt-root-losenord -p 3306:3306 mysql:8.4
```

### 3. Skapa databasen

Skriptet `Database/car-auctions.sql` skapar databasen `simple_car_auctions` och alla tabeller.

```bash
docker cp Database/car-auctions.sql auction-mysql:/tmp/car-auctions.sql
docker exec -it auction-mysql mysql -uroot -p -e "source /tmp/car-auctions.sql"
```

Om du vill börja om med en tom databas kör du `Database/reset-car-auctions.sql` först. **Den raderar all data i databasen.**

### 4. Skapa en användare för API:et

API:et ska inte logga in som root, så vi skapar en egen användare:

```sql
CREATE USER 'auctionuser'@'%' IDENTIFIED BY 'ditt-losenord';
GRANT SELECT, INSERT, UPDATE, DELETE ON simple_car_auctions.* TO 'auctionuser'@'%';
```

Skriv `'%'` och inte `'localhost'` när MySQL körs i Docker. Annars släpps API:et inte in.

Om användaren redan finns byter du lösenordet med:

```sql
ALTER USER 'auctionuser'@'%' IDENTIFIED BY 'ditt-losenord';
```

### 5. Koppla API:et till databasen och starta

Lösenordet sparas med user-secrets, så det hamnar aldrig på GitHub.

```bash
dotnet user-secrets set "ConnectionStrings:AuctionDatabase" "Server=127.0.0.1;Port=3306;Database=simple_car_auctions;User ID=auctionuser;Password=ditt-losenord;"
dotnet run
```

Nu kör API:et på `http://localhost:5000`. Testa att det svarar:

```bash
curl http://localhost:5000/
```

### 6. Göra någon till admin (om du behöver)

Det finns ingen endpoint för det. Registrera först en användare och kör sedan det här i databasen:

```sql
UPDATE simple_car_auctions.users SET is_admin = TRUE WHERE email = 'admin@example.test';
```

## Köra testerna

### xUnit-testerna

Starta Docker och kör det här i projektmappen:

```bash
dotnet test SimpleAuctions.slnx
```

Testerna startar en egen MySQL-container med en tom databas, så din vanliga databas påverkas inte. Databasen töms före varje test, och containern tas bort när testerna är klara. Mer om det står i [Test.md](Test.md).

| Testfil | Typ av test | Vad den testar |
| --- | --- | --- |
| `BidRulesTests.cs` | Enhetstest | Budreglerna, utan databas |
| `UserRoleTests.cs` | Enhetstest | Om en användare är admin |
| `TestDatabaseTests.cs` | Integrationstest | Reset-skriptet och köp nu mot testdatabasen |
| `UserAuthenticationTests.cs` | API-test | Registrera, logga in och ut, admin |
| `AuctionApiTests.cs` | API-test | Skapa auktioner, bilfält och bilder |
| `AuctionListingTests.cs` | API-test | Mina auktioner, filter och sortering |
| `BidApiTests.cs` | API-test | Lägga bud, bud på egen auktion, minsta höjning och startpris |

### Postman-testerna

Starta API:et och kör:

```bash
npx newman run postman/auction-api.postman_collection.json
```

Du kan också importera filen i Postman och välja **Run collection**. Se [postman/README.md](postman/README.md).

## Testdatabas och testdata

- För **de automatiska testerna** behöver du inte förbereda något. De skapar sin egen databas.
- När du **testar för hand** använder du din lokala databas. Vill du ha in de elva exempelbilarna och deras bilder, följ [DatabaseTest.md](DatabaseTest.md). Lägg bara in testdata i en databas som är till för test.

## Driftsatt API

> **TODO:** Lägg in adressen när API:et är driftsatt.

## Regler för auktionerna

Reglerna finns i koden i [AuctionEndpoints.cs](Endpoints/AuctionEndpoints.cs) och [BidRules.cs](Rules/BidRules.cs).

**Skapa en auktion**

- Du måste vara inloggad, och du blir själv säljare.
- Auktionen måste ha ett namn (1–200 tecken) och en sluttid som ligger framåt i tiden.
- Startpriset måste vara minst 1000 kr och i hela kronor.
- Köp nu-priset behövs inte, men om det finns måste det vara högre än startpriset.
- Auktionen börjar direkt.

**Lägga bud**

- Du måste vara inloggad.
- Man kan inte buda på sin egen auktion.
- Man kan inte buda när auktionen har tagit slut.
- Budet måste vara i hela kronor och större än 0.
- Det första budet måste vara minst lika stort som startpriset.
- Varje nytt bud måste vara minst 1000 kr högre än det högsta budet.

**Resultat**

- En auktion pågår fram till sluttiden.
- Det högsta budet är det nuvarande priset. När auktionen är slut vinner den som har lagt högst bud.
- Om ingen har budat finns det ingen vinnare.

Alla tider sparas i UTC. Skicka `endTime` så här: `2030-01-01T12:00:00Z`.

## Endpoints

| Metod | Adress | Vad den gör | Inloggning |
| --- | --- | --- | --- |
| GET | `/` | Kollar att API:et är igång | Nej |
| POST | `/api/users` | Registrera användare | Nej |
| GET | `/api/users/{id}` | Visa din egen användare | Ja |
| POST | `/api/auth/login` | Logga in | Nej |
| GET | `/api/auth/login` | Visa vem som är inloggad | Ja |
| DELETE | `/api/auth/login` | Logga ut | Nej |
| GET | `/api/auth/admin` | Kolla om du är admin | Admin |
| GET | `/api/auctions` | Lista auktioner, med filter och sortering | Nej |
| GET | `/api/auctions/mine` | Lista dina egna auktioner | Ja |
| GET | `/api/auctions/{id}` | Visa en auktion med bud och resultat | Nej |
| POST | `/api/auctions` | Skapa auktion | Ja |
| GET | `/api/auctions/{id}/bids` | Lista bud, högst först | Nej |
| POST | `/api/auctions/{id}/bids` | Lägga bud | Ja |
| GET | `/api/auctions/{id}/images` | Lista bilder | Nej |
| GET | `/api/auctions/{id}/images/{imageId}` | Hämta en bild | Nej |
| POST | `/api/auctions/{id}/images` | Ladda upp en bild (PNG eller JPEG, max 5 MB) | Säljaren |

### Filter och sortering

Du kan lägga till de här i adressen till `GET /api/auctions`:

| Parameter | Exempel | Vad den gör |
| --- | --- | --- |
| `search` | `?search=volvo` | Söker i namn och bilmodell |
| `transmission` | `?transmission=manual` | Växellåda |
| `fuelType` | `?fuelType=petrol` | Bränsle |
| `maxPrice` | `?maxPrice=500000` | Bara auktioner där priset är högst så här mycket |
| `active` | `?active=true` | `true` = pågår, `false` = avslutade |
| `sort` | `?sort=price` | Sortera på `endtime`, `price`, `name`, `year` eller `mileage` |
| `order` | `?order=desc` | `asc` = stigande (standard), `desc` = fallande |

### Exempel

Registrera eller logga in:

```json
{ "email": "seller@example.test", "password": "DemoPassword123!" }
```

Skapa en auktion:

```json
{
  "name": "Volvo PV444",
  "endTime": "2030-01-01T12:00:00Z",
  "carModel": "Volvo PV444",
  "modelYear": 1955,
  "mileageKm": 120000,
  "transmission": "manual",
  "fuelType": "petrol",
  "description": "Originalskick.",
  "color": "black",
  "startingPrice": 100000,
  "buyNowPrice": 250000
}
```

Lägga ett bud:

```json
{ "amount": 101000 }
```

Exempel på hur man laddar upp bilder finns i [AuctionImages.http](AuctionImages.http).

## Mappar i projektet

| Mapp eller fil | Vad som finns där |
| --- | --- |
| `Program.cs` | Startar API:et och kopplar ihop allt |
| `Endpoints/` | Tar emot anropen och skickar tillbaka svar |
| `Repositories/` | SQL-frågor mot databasen |
| `Rules/BidRules.cs` | Budreglerna, som kan testas utan databas |
| `Models/` | Användare, auktion, bud, köp nu och bilder |
| `DTOs/` | Det som skickas in och ut, aldrig lösenord |
| `Database/` | SQL-skript, testdata och exempelbilder |
| `SimpleAuctions.Tests/` | xUnit-testerna |
| `postman/` | Postman-testerna |
| `Documentation/` | Design och arkitektur |

## Det som inte är klart och risker

- **Köp nu** sparas i databasen, men det finns ingen endpoint för att köpa än.
- **Admin** kan bara kollas. Det finns ingen admin-funktion än, till exempel att avbryta en auktion.
- **Bud samtidigt:** om två personer budar exakt samtidigt kan båda buden godkännas.
- **Inloggning:** sessioner sparas i minnet och försvinner när API:et startas om. Därför kan man få felet `CryptographicException: The payload was invalid` i loggen efter en omstart. Det är ofarligt, man behöver bara logga in igen.
- **Säkerhet:** det finns inget skydd mot CSRF och ingen gräns för hur många gånger man kan försöka logga in.
- **Mac:** AirPlay använder också port 5000. Om du får `403 Forbidden` med tomt svar och headern `Server: AirTunes`, stäng av AirPlay-mottagare i Systeminställningar.

## Gruppen

> **TODO:** Skriv vem som har gjort vad.

| Namn | GitHub | Vad personen har gjort |
| --- | --- | --- |
| | | |
