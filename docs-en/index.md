# TailoredApps .NET Shared Components

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)
[![GitHub](https://img.shields.io/badge/GitHub-SharedComponents-181717?logo=github)](https://github.com/tailored-apps/SharedComponents)

Welcome to the documentation of **TailoredApps Shared Components** — a set of reusable .NET libraries that accelerate the development of professional web applications. Each library solves one specific problem and is designed for testability, extensibility, and integration with the ASP.NET Core + mediator ecosystem.

---

## Libraries

| Library | NuGet | Description |
|---|---|---|
| [DateTime](Libraries/DateTime/index.md) | `TailoredApps.Shared.DateTime` | `IDateTimeProvider` abstraction for mocking time in tests (`DateTime`, `DateTimeOffset`) on top of `System.TimeProvider` |
| [Email](Libraries/Email/index.md) | `TailoredApps.Shared.Email` | SMTP provider, email template builder, console mode |
| [Email.Models](Libraries/Email/Models.md) | `TailoredApps.Shared.Email.Models` | `MailMessage` data model |
| [Email.Office365](Libraries/Email/Office365.md) | `TailoredApps.Shared.Email.Office365` | Sending via Microsoft Graph API (IMAP OAuth2) |
| [EntityFramework](Libraries/EntityFramework/index.md) | `TailoredApps.Shared.EntityFramework` | Unit of Work pattern on EF Core with auditing and hooks |
| [EntityFramework.UnitOfWork.WebApiCore](Libraries/EntityFramework/UnitOfWork.WebApiCore.md) | `TailoredApps.Shared.EntityFramework.UnitOfWork.WebApiCore` | Automatic transactions via ASP.NET Core filter |
| [EntityFramework.UnitOfWork.MinimalApi](Libraries/EntityFramework/UnitOfWork.MinimalApi.md) | `TailoredApps.Shared.EntityFramework.UnitOfWork.MinimalApi` | Automatic transactions for minimal APIs through an endpoint filter |
| [ExceptionHandling](Libraries/ExceptionHandling/index.md) | `TailoredApps.Shared.ExceptionHandling` | Middleware and filter for exception handling in Web API |
| [ExceptionHandling.MinimalApi](Libraries/ExceptionHandling/MinimalApi.md) | `TailoredApps.Shared.ExceptionHandling.MinimalApi` | Exception handling and FluentValidation for minimal APIs (endpoint filters), NativeAOT-compatible |
| [Mediator](Libraries/Mediator/index.md) | `TailoredApps.Shared.Mediator` | Pipeline behaviors: Logging, Validation, Caching, Fallback, Retry |
| [Mediator.Caching](Libraries/Mediator/Caching.md) | `TailoredApps.Shared.Mediator.Caching` | `ICachableRequest` marker interface for caching requests |
| [Mediator.Email](Libraries/Mediator/Email.md) | `TailoredApps.Shared.Mediator.Email` | `SendMail` command + handler — email via the mediator pipeline |
| [Mediator.ML](Libraries/Mediator/ML.md) | `TailoredApps.Shared.Mediator.ML` | Image classification via ML.NET in mediator pipelines |
| [Mediator.PagedRequest](Libraries/Mediator/PagedRequest.md) | `TailoredApps.Shared.Mediator.PagedRequest` | Base mediator request with pagination and sorting |
| [Payments](Libraries/Payments/index.md) | `TailoredApps.Shared.Payments` | Payment gateway abstraction — IPaymentService + IPaymentProvider |
| [Payments.Provider.Adyen](Libraries/Payments/Providers/Adyen.md) | `TailoredApps.Shared.Payments.Provider.Adyen` | Adyen integration |
| [Payments.Provider.CashBill](Libraries/Payments/Providers/CashBill.md) | `TailoredApps.Shared.Payments.Provider.CashBill` | CashBill integration |
| [Payments.Provider.HotPay](Libraries/Payments/Providers/HotPay.md) | `TailoredApps.Shared.Payments.Provider.HotPay` | HotPay integration |
| [Payments.Provider.PayNow](Libraries/Payments/Providers/PayNow.md) | `TailoredApps.Shared.Payments.Provider.PayNow` | PayNow (mBank) integration |
| [Payments.Provider.PayU](Libraries/Payments/Providers/PayU.md) | `TailoredApps.Shared.Payments.Provider.PayU` | PayU integration |
| [Payments.Provider.Przelewy24](Libraries/Payments/Providers/Przelewy24.md) | `TailoredApps.Shared.Payments.Provider.Przelewy24` | Przelewy24 integration |
| [Payments.Provider.Revolut](Libraries/Payments/Providers/Revolut.md) | `TailoredApps.Shared.Payments.Provider.Revolut` | Revolut Pay integration |
| [Payments.Provider.Stripe](Libraries/Payments/Providers/Stripe.md) | `TailoredApps.Shared.Payments.Provider.Stripe` | Stripe Checkout integration |
| [Payments.Provider.Tpay](Libraries/Payments/Providers/Tpay.md) | `TailoredApps.Shared.Payments.Provider.Tpay` | Tpay integration |
| [Querying](Libraries/Querying/index.md) | `TailoredApps.Shared.Querying` | Base query classes: `QueryBase`, `PagedAndSortedQuery`, `IPagedResult` |
| [WebApi](Libraries/WebApi/index.md) | `TailoredApps.Shared.WebApi` | Production Web API defaults: OpenTelemetry (metrics/tracing/logs via OTLP), health checks, HTTP resilience |
| [WebApi.OpenApi](Libraries/WebApi/OpenApi.md) | `TailoredApps.Shared.WebApi.OpenApi` | OpenAPI document written by the build, with the FluentValidation rules; Scalar and Swagger UI in Development |

### How the libraries fit together

An arrow is a package dependency: installing the package at its start brings in the one it points to. The other libraries stand on their own.

```mermaid
flowchart TB
    subgraph api["Web API"]
        direction LR
        webapi[WebApi]
        openapi[WebApi.OpenApi]
        ehm[ExceptionHandling.MinimalApi] --> eh[ExceptionHandling]
    end
    subgraph med["Mediator"]
        direction LR
        ml[Mediator.ML] --> mediator[Mediator] --> caching[Mediator.Caching]
        mmail[Mediator.Email]
        paged[Mediator.PagedRequest]
    end
    subgraph data["Data"]
        direction LR
        uowm[UnitOfWork.MinimalApi] --> ef[EntityFramework]
        uoww[UnitOfWork.WebApiCore] --> ef
        ef --> querying[Querying]
    end
    subgraph mail["Email"]
        direction LR
        office[Email.Office365] --> email[Email] --> models[Email.Models]
    end
    subgraph pay["Payments"]
        direction LR
        providers["9 x Payments.Provider.*"] --> payments[Payments]
    end
    dt[DateTime]
    api ~~~ med
    med ~~~ data
    med ~~~ mail
    data ~~~ pay
    mail ~~~ dt
    mmail --> email
    paged --> querying
```

---

## Demo application

All the libraries together, in a running application: [Sample service and integration tests](Demo/index.md) - a Web API shop
(`samples/`: contract, logic and host, with ForkForward.Mediator and ForkForward.Mapper) with faked payment gateways that runs with no account and no network, and tests that drive it over
HTTP in CI.

---

## Upgrading from 1.x

Moving from 1.x to 2.0? The changes required in application code - handling a failing payment gateway, the required members of `PaymentRequest`, Tpay and Adyen webhooks - are collected on the [Upgrading to 2.0](Migration/v2.md) page.

The **3.0** line is in a test phase (`3.0.0-preview.N`): the mediator libraries move to ForkForward.Mediator and are renamed from `TailoredApps.Shared.MediatR*` to `TailoredApps.Shared.Mediator*`. What to change in an application: [Upgrading to 3.0](Migration/v3.md).

---

## Target frameworks

From version 2.0 the libraries ship for `net10.0` and `net11.0`; older frameworks are served by the 1.x packages (`1.6.x`). The `net11.0` assets are compiled with **runtime async**. Details, limitations and how to switch it off: [Target frameworks and runtime async](Platform/index.md).

---

## Quick Start

```bash
# Install the chosen library
dotnet add package TailoredApps.Shared.Mediator
dotnet add package TailoredApps.Shared.EntityFramework
dotnet add package TailoredApps.Shared.Payments
```

Full documentation for each library — including code examples, DI registration, and ready-made AI agent prompts — is available in the **Libraries** section in the side menu.

---

## Contributing

Before adding a new library, read the [contributing guidelines](contributing.md) and [DOCUMENTATION_RULE](https://github.com/tailored-apps/SharedComponents/blob/master/DOCUMENTATION_RULE.md).

**Every new library must have a documentation page — PRs without one will be rejected.**
