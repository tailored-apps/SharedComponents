# Przykład OpenAPI

`samples/TailoredApps.Shared.Demo.OpenApi` to jeden mały projekt, lista gości konferencji, który pokazuje każdą funkcję biblioteki
[WebApi.OpenApi](../Libraries/WebApi/OpenApi.md). Nie wymaga konta, bazy danych ani sieci. Biblioteki używa też
[sklep](index.md), tak jak robi to większy serwis.

---

## Uruchomienie

```bash
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi
```

Otwórz `http://localhost:5090`. Formularz nie ma własnych reguł: czyta dokument i nadaje każdemu polu ograniczenia z walidatora.
Zaznacz *Send without checking*, żeby zobaczyć, jak te same wartości odrzuca serwer.

| Adres | Development | Staging | Production |
|-------|:-----------:|:-------:|:----------:|
| `/openapi/v1.json` | tak | tak | nie |
| `/scalar` | tak | tak | nie |
| `/swagger` | tak | nie | nie |

Development i Production to domyślne zachowanie biblioteki. Staging wynika z `appsettings.Staging.json`. Pozostałe dwa
środowiska uruchomisz tak:

```bash
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi --launch-profile staging
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi --launch-profile production
```

## Na co spojrzeć

| Funkcja | Gdzie w kodzie | Gdzie to zobaczyć |
|---------|----------------|-------------------|
| Rejestracja | `Program.cs`, kroki 1, 2 i 7 | `/scalar`, `/swagger`, `/openapi/v1.json` |
| Dokument zapisywany przez build | plik projektu | `openapi/openapi.json`, w repozytorium |
| Reguły walidacji w schematach | `Guests/Validators.cs` | schemat `RegisterGuest`; formularz pod `/` |
| Reguły, których schemat nie wyrazi | `Guests/Validators.cs`, druga grupa | odpowiedź 400 z `POST /guests` |
| Reguły z warunkami, na komendzie i na modelach w niej | `Catering/Validators.cs` | schemat `OrderCatering`: `address` nie jest `required`; odpowiedź 400 z `POST /catering` |
| Błędy nazwane jak w dokumencie, dla formularza | `JsonFieldNamesProvider.cs` | `meals[1].portions` w odpowiedzi 400 z `POST /catering` |
| Komentarze XML | `Guests/Messages.cs`, opisy endpointów | opisy w Scalarze i w formularzu |
| `operationId` z `WithName`, ze ścieżki, z nazwy akcji | `GuestEndpoints.cs`, `GuestsController.cs` | `registerGuest`, `getGuestsByGuestId`, `changeSeats` |
| Wartość, którą serwer bierze z adresu | `[ReadOnly(true)]` na `ChangeSeats.GuestId` | schemat `ChangeSeats` ma tylko `seats` |
| Właściwość tylko do odczytu nie jest parametrem | `GuestSearch.IsEmpty` | `GET /guests` |
| Token Bearer | `Program.cs`, krok 4; `RequireAuthorization()` | kłódka przy `DELETE /guests/{guestId}` |
| Pominięty endpoint deweloperski | `Program.cs`, krok 6 | brak `/dev/token` w dokumencie |
| Praca pomijana podczas zapisywania dokumentu | `Program.cs`, krok 5 | - |
| Konfiguracja dla środowiska | `appsettings.json`, `appsettings.Staging.json` | profile uruchomienia |
| Celowa publikacja dokumentu | `Properties/PublishProfiles/TestServer.pubxml` | `dotnet publish` |

## Wypróbuj reguły

```bash
# In the document: refused by the form, and by the server as well
curl -X POST http://localhost:5090/guests -H "Content-Type: application/json" \
  -d '{"fullName":"Ada Example","email":"ada@demo.example","invitationCode":"abc","seats":9,"workshops":["OpenAPI"]}'

# Not in the document (Must, When): only the server knows
curl -X POST http://localhost:5090/guests -H "Content-Type: application/json" \
  -d '{"fullName":"Ada Example","email":"ada@demo.example","invitationCode":"ABC-1234","seats":1,"workshops":["Knitting"],"paidByCompany":true}'

# A condition: delivered to the US, so the state is needed, and a special meal needs its allergens and a note
curl -X POST http://localhost:5090/catering -H "Content-Type: application/json" \
  -d '{"email":"ada@demo.example","delivery":true,"address":{"street":"Main 1","country":"US"},"meals":[{"name":"Cake","portions":1,"special":true}]}'

# Usunięcie gościa wymaga tokenu
token=$(curl -s -X POST http://localhost:5090/dev/token | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
curl -i -X DELETE http://localhost:5090/guests/1 -H "Authorization: Bearer $token"
```

Zmień teraz regułę w `Guests/Validators.cs`, na przykład `InclusiveBetween(1, 5)` na `(1, 3)`, i uruchom projekt ponownie: nowy limit
mają dokument, Scalar i formularz.

## Publikacja

```bash
dotnet publish samples/TailoredApps.Shared.Demo.OpenApi -o out/production
dotnet publish samples/TailoredApps.Shared.Demo.OpenApi -p:PublishProfile=TestServer -o out/test
```

Tylko drugi katalog zawiera `openapi/openapi.json`.

## Generowanie klienta

```bash
npx orval --input samples/TailoredApps.Shared.Demo.OpenApi/openapi/openapi.json --output api.ts
npx orval --input samples/TailoredApps.Shared.Demo.OpenApi/openapi/openapi.json --output rules.ts --client zod
```

Pierwszy plik zawiera typowane wywołania, drugi schematy walidacji (Zod).

## We własnym serwisie

Skopiuj kroki 1, 2 i 7 z `Program.cs`. Pomiń wiersz `Import` i `ImportTailoredOpenApiTargets` z pliku projektu: są tam dlatego, że
przykład odwołuje się do biblioteki jako do projektu, a paczka NuGet przynosi swoje pliki builda ze sobą.

`OpenApiSampleTests` w `tests/TailoredApps.Shared.IntegrationTests` sprawdza to, co mówi ta strona, a build pull requesta
sprawdza, czy dokument w repozytorium jest aktualny.
