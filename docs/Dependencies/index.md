# Aktualizacje zależności

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)
[![GitHub](https://img.shields.io/badge/GitHub-SharedComponents-181717?logo=github)](https://github.com/tailored-apps/SharedComponents)

Historia automatycznych aktualizacji referencji NuGet w bibliotekach tego repozytorium. Strona jest generowana przez workflow **Bump dependencies** (`.github/workflows/bump-deps.yml`) i dopisywana do każdego PR-a z podbiciem wersji paczek.

!!! info "Strona generowana automatycznie"
    Treść pomiędzy znacznikami `BUMP-LOG` jest nadpisywana przez `scripts/New-BumpDocs.ps1`.
    Nie edytuj jej ręcznie — zmiany zostaną utracone przy kolejnym przebiegu.

---

## Jak działa automatyczny bump

Workflow uruchamia się w każdy poniedziałek o 06:00 UTC (oraz ręcznie przez *workflow dispatch*)
i wykonuje `scripts/Bump-Deps.ps1`, który dla każdej paczki z `Directory.Packages.props` (centralne
wersje, elementy `PackageVersion`) i dla każdego SDK z elementu `<Sdk>` w plikach `*.csproj` sprawdza w nuget.org najnowszą stabilną wersję. Wpisy sprzed
wersji 2.0 wymieniają pojedyncze pliki `*.csproj`, bo wtedy każdy projekt miał własne wersje.

| Reguła | Zachowanie |
|---|---|
| Wersje wildcard (`10.*`, `2.*`) | pomijane — aktualizują się same przy `restore` |
| Wersje pre-release | ignorowane |
| Licencja nowej wersji spoza allowlisty (`MIT`, `Apache-2.0`) | **SKIP** |
| Zmiana licencji między wersją obecną a najnowszą | **SKIP** (wykrywanie relicencjonowania) |
| Brak zadeklarowanej licencji SPDX | **SKIP** (chyba że `-AllowUndeclaredLicense`) |
| Pakiet na liście `-Ignore` (np. `MediatR` >= 13.0.0, RPL-1.5) | clamp do najwyższej wersji poniżej progu |

Po podbiciu wersji workflow buduje całe rozwiązanie (`dotnet build`), generuje wpis na tej stronie
i dopiero wtedy tworzy PR z etykietami `dependencies` i `automated`.

### Uruchomienie lokalne

```bash
# podgląd bez modyfikacji plików
pwsh ./scripts/Bump-Deps.ps1 -DryRun -RecordsPath ./bump-records.json

# wygenerowanie wpisu dokumentacji z raportu
pwsh ./scripts/New-BumpDocs.ps1 -RecordsPath ./bump-records.json
```

---

## Zmiany ręczne

Zmiany w zależnościach wprowadzone poza automatycznym bumpem.

### 2026-12-28: `Stripe.net` 53, `xunit.runner.visualstudio` 4, dodano `YamlDotNet`

- `Stripe.net` `47.*` → `53.*`. Wersje wildcard nie przechodzą same na nową wersję główną. Provider Stripe wysyła teraz
  `allowed_payment_method_types`, zobacz [migrację do 3.0](../Migration/v3.md).
- `xunit.runner.visualstudio` `2.*` → `4.*` (nadal uruchamia testy xUnit v2; dotyczy tylko projektów testowych).
- `YamlDotNet` `18.1.2`, bezpośrednia referencja w `TailoredApps.Shared.Demo.AppHost`. `Aspire.Hosting` `17.0.2` wymaga `18.1.0`, która ma
  podatność o wysokiej wadze (NU1903, GHSA-r5w3-c3gf-w53h) i zatrzymywała restore solucji, a z nim automatyczny bump. Referencję można
  usunąć, gdy Aspire sam będzie wymagał poprawionej wersji.
- `scripts/Bump-Deps.ps1` podnosi teraz także SDK z elementu `<Sdk>`: `Aspire.AppHost.Sdk` pozostawał na 13, gdy pakiety Aspire były na 17.
  Aspire 17 oznacza to SDK jako przestarzałe (ASPIRE012); AppHost zostaje przy nim, żeby `dotnet run` działał bez instalowania Aspire CLI.

### 2026-12-16: dodano `Microsoft.Bcl.Cryptography`

Wersja `10.0.2` ma podatność typu DoS o wysokiej wadze (NU1903, GHSA-jhxf-6qff-p2jg, CVE-2026-128145). Poprawione wersje to
`10.0.16` i `11.0.1`. Ostrzeżenie zatrzymywało restore solucji, bo `TailoredApps.Shared.AotSmoke.Web` traktuje ostrzeżenia jako błędy.

- To zależność przechodnia: wymaga jej `Microsoft.IdentityModel.Tokens`, który przychodzi z `Microsoft.Identity.Web.Certificate`
  i z `Microsoft.AspNetCore.Authentication.JwtBearer`. Najnowszy `Microsoft.IdentityModel.Tokens` (`8.25.0`) nadal wskazuje `10.0.2`.
- `TailoredApps.Shared.Email.Office365` ma teraz bezpośrednią referencję, więc aplikacje korzystające z tego pakietu też dostają
  poprawioną wersję. Drugą referencję ma aplikacja testowa `TailoredApps.Shared.AotSmoke.Web`.
- Wersja idzie za generacją runtime: `10.*` dla `net10.0`, `11.*` dla `net11.0`.
- Referencję można usunąć, gdy `Microsoft.IdentityModel.Tokens` sam będzie wymagał poprawionej wersji.

### 2026-11-19: usunięto `Microsoft.Bcl.Memory`

Referencja w `TailoredApps.Shared.MediatR.ML` była nadmiarowa, więc została usunięta razem z wpisem w
`Directory.Packages.props`. Pakiet `TailoredApps.Shared.MediatR.ML` nie wymienia jej już wśród swoich zależności.

- Dodano ją w marcu 2026 jako przypięcie zależności przechodniej w wersji `9.0.4` (NU1903, GHSA-73j8-2gch-69rq).
- Dla `net10.0` i `net11.0` żaden pakiet w grafie biblioteki jej nie wymaga: pakiety ML deklarują ją tylko dla
  `netstandard2.0`, a sama biblioteka z niej nie korzysta.
- Wersje `Microsoft.Bcl.Memory` idą za generacją runtime (`10.0.x`, `11.0.x`), a wpis był jeden dla obu frameworków:
  automatyczny bump podniósłby go do `11.0.0` także dla assetu `net10.0`.
- Po usunięciu `dotnet list TailoredApps.Shared.slnx package --vulnerable --include-transitive` nie zgłasza podatnych pakietów.

---

## Dziennik zmian

<!-- BUMP-LOG:START -->

## 2026-12-28

Zaktualizowano **4** referencje pakietów w **2** projektach.

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MailKit` | `5.1.1` | `5.2.1` | `MIT` |
| `MimeKit` | `5.1.1` | `5.2.1` | `MIT` |
| `System.Linq.Dynamic.Core` | `1.8.1` | `1.8.2` | `Apache-2.0` |

**`samples/TailoredApps.Shared.Demo.AppHost/TailoredApps.Shared.Demo.AppHost.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Aspire.AppHost.Sdk` | `13.6.5` | `17.0.2` | `MIT` |

## 2026-12-21

Zaktualizowano **6** referencji pakietów w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/50822904604).

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Aspire.Hosting.AppHost` | `17.0.1` | `17.0.2` | `MIT` |
| `MailKit` | `5.0.0` | `5.1.1` | `MIT` |
| `Microsoft.Identity.Web.Certificate` | `4.18.0` | `4.19.0` | `MIT` |
| `MimeKit` | `5.0.0` | `5.1.1` | `MIT` |
| `Scalar.AspNetCore` | `3.5.1` | `3.6.0` | `MIT` |
| `System.Linq.Dynamic.Core` | `1.8.0` | `1.8.1` | `Apache-2.0` |

## 2026-12-07

Zaktualizowano **1** referencję pakietu w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/47893986842).

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Aspire.Hosting.AppHost` | `17.0.0` | `17.0.1` | `MIT` |

## 2026-11-30

Zaktualizowano **1** referencję pakietu w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/46486563889).

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `System.Linq.Dynamic.Core` | `1.7.4` | `1.8.0` | `Apache-2.0` |

## 2026-11-23

Zaktualizowano **2** referencje pakietów w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/45229570226).

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Aspire.Hosting.AppHost` | `13.6.5` | `17.0.0` | `MIT` |
| `ForkForward.Mapper` | `14.1.1` | `15.0.0` | `MIT` |

## 2026-11-16

Zaktualizowano **8** referencji pakietów w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/43893085293).

**`Directory.Packages.props`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.1.0` | `10.1.1` | `MIT` |
| `MailKit` | `4.18.2` | `5.0.0` | `MIT` |
| `Microsoft.Extensions.ML` | `5.0.1` | `6.0.0` | `MIT` |
| `Microsoft.ML` | `5.0.1` | `6.0.0` | `MIT` |
| `Microsoft.ML.AutoML` | `0.23.1` | `0.24.0` | `MIT` |
| `Microsoft.ML.ImageAnalytics` | `5.0.1` | `6.0.0` | `MIT` |
| `Microsoft.ML.Vision` | `5.0.1` | `6.0.0` | `MIT` |
| `MimeKit` | `4.18.2` | `5.0.0` | `MIT` |

## 2026-11-09

Zaktualizowano **1** referencję pakietu w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/42645265699).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Identity.Web` | `4.16.1` | `4.18.0` | `MIT` |

## 2026-10-26

Zaktualizowano **4** referencje pakietów w **3** projektach.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/40322620364).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MailKit` | `4.18.1` | `4.18.2` | `MIT` |
| `MimeKit` | `4.18.1` | `4.18.2` | `MIT` |

**`src/TailoredApps.Shared.MediatR.ML/TailoredApps.Shared.MediatR.ML.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Bcl.Memory` | `10.0.13` | `10.0.14` | `MIT` |

**`tests/TailoredApps.Shared.Email.Tests/TailoredApps.Shared.Email.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MimeKit` | `4.18.1` | `4.18.2` | `MIT` |

## 2026-10-19

Zaktualizowano **7** referencji pakietów w **2** projektach.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/39252318737).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Identity.Web` | `4.16.0` | `4.16.1` | `MIT` |

**`src/TailoredApps.Shared.MediatR.ML/TailoredApps.Shared.MediatR.ML.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Bcl.Memory` | `10.0.12` | `10.0.13` | `MIT` |
| `Microsoft.Extensions.ML` | `5.0.0` | `5.0.1` | `MIT` |
| `Microsoft.ML` | `5.0.0` | `5.0.1` | `MIT` |
| `Microsoft.ML.AutoML` | `0.23.0` | `0.23.1` | `MIT` |
| `Microsoft.ML.ImageAnalytics` | `5.0.0` | `5.0.1` | `MIT` |
| `Microsoft.ML.Vision` | `5.0.0` | `5.0.1` | `MIT` |

## 2026-10-05

Zaktualizowano **1** referencję pakietu w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/37320495658).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Identity.Web` | `4.15.0` | `4.16.0` | `MIT` |

## 2026-09-28

Zaktualizowano **10** referencji pakietów w **10** projektach.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/36426941881).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MailKit` | `4.18.0` | `4.18.1` | `MIT` |

**`tests/TailoredApps.Shared.DateTime.Tests/TailoredApps.Shared.DateTime.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.Email.Tests/TailoredApps.Shared.Email.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.EntityFramework.Tests/TailoredApps.Shared.EntityFramework.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.EntityFramework.UnitOfWork.WebApiCore.Tests/TailoredApps.Shared.EntityFramework.UnitOfWork.WebApiCore.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.ExceptionHandling.Tests/TailoredApps.Shared.ExceptionHandling.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.MediatR.ML.Tests/TailoredApps.Shared.MediatR.ML.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.MediatR.Tests/TailoredApps.Shared.MediatR.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.Payments.Tests/TailoredApps.Shared.Payments.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**`tests/TailoredApps.Shared.Querying.Tests/TailoredApps.Shared.Querying.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `coverlet.msbuild` | `10.0.1` | `10.1.0` | `MIT` |

**Pominięte (1):**

| Projekt | Pakiet | Kandydat | Powód |
|---|---|---|---|
| `src/TailoredApps.Shared.MediatR.ML/TailoredApps.Shared.MediatR.ML.csproj` | `Microsoft.Extensions.ML` | — | no nuget metadata |

## 2026-09-21

Zaktualizowano **5** referencji pakietów w **3** projektach.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/35598552811).

**`src/TailoredApps.Shared.Email.Office365/TailoredApps.Shared.Email.Office365.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MailKit` | `4.17.0` | `4.18.0` | `MIT` |
| `Microsoft.Identity.Web` | `4.14.2` | `4.15.0` | `MIT` |
| `MimeKit` | `4.17.0` | `4.18.1` | `MIT` |

**`src/TailoredApps.Shared.MediatR.ML/TailoredApps.Shared.MediatR.ML.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `Microsoft.Bcl.Memory` | `10.0.11` | `10.0.12` | `MIT` |

**`tests/TailoredApps.Shared.Email.Tests/TailoredApps.Shared.Email.Tests.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `MimeKit` | `4.17.0` | `4.18.1` | `MIT` |

## 2026-08-31

Zaktualizowano **1** referencję pakietu w **1** projekcie.

Źródło: [przebieg workflow](https://github.com/tailored-apps/SharedComponents/actions/runs/33394567918).

**`src/TailoredApps.Shared.EntityFramework/TailoredApps.Shared.EntityFramework.csproj`**

| Pakiet | Z wersji | Na wersję | Licencja |
|---|---|---|---|
| `System.Linq.Dynamic.Core` | `1.7.3` | `1.7.4` | `Apache-2.0` |

<!-- BUMP-LOG:END -->
