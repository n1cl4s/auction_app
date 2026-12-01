# Postman-tester

| Fil | Syfte |
| --- | --- |
| `simple-auctions-utforskande.postman_collection.json` | Utforskande testning mot startkoden (manuell, utan tester) |
| `auction-api.postman_collection.json` | Automatiserade API-tester mot nuvarande API (TASK-19) |

## Köra i Postman

1. Starta API:et (`dotnet run`) så att det svarar på `http://localhost:5000`.
2. Importera `auction-api.postman_collection.json` (File → Import).
3. Högerklicka på collectionen → **Run collection** → **Run**.

Kör alltid hela collectionen uppifrån och ned. Mapparna bygger på varandra:
00 skapar användare, 02 skapar auktionen som 03 och 04 använder.

Varje körning skapar nya användare (`seller-<tid>@example.test` m.fl.),
så collectionen kan köras flera gånger mot samma databas.

## Köra från terminalen (Newman)

```bash
npm install -g newman
newman run postman/auction-api.postman_collection.json
```

Mot en annan miljö, till exempel det driftsatta API:et:

```bash
newman run postman/auction-api.postman_collection.json --env-var baseUrl=https://<adress>
```

## Vad som testas

| Mapp | Innehåll |
| --- | --- |
| 00 Setup | Registrering, dubblett (409), ogiltig e-post och tomt lösenord (400) |
| 01 Auth | Fel lösenord (401), inloggning, vem är inloggad, åtkomst till egen/annan användare (200/403), utloggning |
| 02 Auktioner – skapa | Kräver inloggning (401), startpris ≥ 1000 kr i hela kronor, köp nu > startpris, sluttid i framtiden |
| 03 Auktioner – visa, lista, filtrera | Visa auktion, 404, filter `active`, `maxPrice`, `search`, sortering, `/mine` |
| 04 Bud | Eget bud (403), första bud ≥ startpris, höjning ≥ 1000 kr, ören, negativt, 404, utan inloggning (401) |
| 05 Admin | `/api/auth/admin` utan inloggning (401) och som vanlig användare (403) |
| 06 Bilder | Lista bilder, 404 för okänd auktion |

Gränsvärden testas på båda sidor där regeln har en gräns:
startpris 999/1000 kr, första bud 99 999/100 000 kr och höjning 999/1000 kr.

## Ej täckt

- Positivt admin-test: kräver en användare med `is_admin = 1` i databasen.
- Bud efter sluttid och vinnare: kräver en auktion som har hunnit avslutas.
  Täcks av integrationstesterna i `SimpleAuctions.Tests`.
- Uppladdning av bild (binär body).
