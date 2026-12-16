# The OpenAPI sample

`samples/TailoredApps.Shared.Demo.OpenApi` is one small project, the guest list of a conference, that shows every feature of
[WebApi.OpenApi](../Libraries/WebApi/OpenApi.md). It needs no account, no database and no network. The
[shop](index.md) uses the library as well, the way a larger service does.

---

## Run

```bash
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi
```

Open `http://localhost:5090`. The form has no rules of its own: it reads the document and gives every field the limits of the
validator. Tick *Send without checking* to see the server refuse the same values.

| Address | Development | Staging | Production |
|---------|:-----------:|:-------:|:----------:|
| `/openapi/v1.json` | yes | yes | no |
| `/scalar` | yes | yes | no |
| `/swagger` | yes | no | no |

Development is the default of the library, and so is Production. Staging is what `appsettings.Staging.json` says. To see the
other two:

```bash
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi --launch-profile staging
dotnet run --project samples/TailoredApps.Shared.Demo.OpenApi --launch-profile production
```

## What to look at

| Feature | Where in the code | Where to see it |
|---------|-------------------|-----------------|
| Registration | `Program.cs`, steps 1, 2 and 7 | `/scalar`, `/swagger`, `/openapi/v1.json` |
| The document is written by the build | the project file | `openapi/openapi.json`, committed |
| Validation rules in the schemas | `Guests/Validators.cs` | schema `RegisterGuest`; the form at `/` |
| Rules a schema cannot express | `Guests/Validators.cs`, the second group | the 400 of `POST /guests` |
| Rules with conditions, on a command and the models in it | `Catering/Validators.cs` | schema `OrderCatering`: `address` is not `required`; the 400 of `POST /catering` |
| Errors named as in the document, for a form | `JsonFieldNamesProvider.cs` | `meals[1].portions` in the 400 of `POST /catering` |
| XML comments | `Guests/Messages.cs`, the summaries of the endpoints | descriptions in Scalar and in the form |
| `operationId` from `WithName`, from the path, from the action | `GuestEndpoints.cs`, `GuestsController.cs` | `registerGuest`, `getGuestsByGuestId`, `changeSeats` |
| A value the server takes from the route | `[ReadOnly(true)]` on `ChangeSeats.GuestId` | schema `ChangeSeats` has only `seats` |
| A read-only property is not a parameter | `GuestSearch.IsEmpty` | `GET /guests` |
| Bearer token | `Program.cs`, step 4; `RequireAuthorization()` | the lock at `DELETE /guests/{guestId}` |
| A development endpoint left out | `Program.cs`, step 6 | no `/dev/token` in the document |
| Work skipped while the document is written | `Program.cs`, step 5 | - |
| Configuration per environment | `appsettings.json`, `appsettings.Staging.json` | the launch profiles |
| Publishing the document on purpose | `Properties/PublishProfiles/TestServer.pubxml` | `dotnet publish` |

## Try the rules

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

# Removing a guest needs the token
token=$(curl -s -X POST http://localhost:5090/dev/token | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
curl -i -X DELETE http://localhost:5090/guests/1 -H "Authorization: Bearer $token"
```

Now change a rule in `Guests/Validators.cs`, for example `InclusiveBetween(1, 5)` to `(1, 3)`, and run the project again: the document,
Scalar and the form have the new limit.

## Publish

```bash
dotnet publish samples/TailoredApps.Shared.Demo.OpenApi -o out/production
dotnet publish samples/TailoredApps.Shared.Demo.OpenApi -p:PublishProfile=TestServer -o out/test
```

Only the second folder contains `openapi/openapi.json`.

## Generate a client

```bash
npx orval --input samples/TailoredApps.Shared.Demo.OpenApi/openapi/openapi.json --output api.ts
npx orval --input samples/TailoredApps.Shared.Demo.OpenApi/openapi/openapi.json --output rules.ts --client zod
```

The first file has the typed calls, the second the validation schemas (Zod).

## In your own service

Copy steps 1, 2 and 7 of `Program.cs`. Leave out the `Import` line and `ImportTailoredOpenApiTargets` of the project file: they are
there because the sample references the library as a project, and the NuGet package brings its build files along.

`OpenApiSampleTests` in `tests/TailoredApps.Shared.IntegrationTests` checks what this page says, and the pull request build checks
that the committed document is current.
