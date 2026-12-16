# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Build & Test Commands

Requires the .NET SDK 11.0.100 or newer. Libraries and tests target `net10.0;net11.0`, so the .NET 10
runtime has to be installed as well for the `net10.0` test runs.

## Build
- Build solution: `dotnet build TailoredApps.Shared.slnx`
- Build specific project: `dotnet build src/TailoredApps.Shared.DateTime/TailoredApps.Shared.DateTime.csproj`
- Every library has `GeneratePackageOnBuild`, so a build also packs: `-c Release` leaves all 27 packages in `artifacts/package/release/`.

## Build output
- `Directory.Build.props` sets `UseArtifactsOutput`, so nothing is written to per-project `bin/` or `obj/` folders.
- Everything lands in `artifacts/` (git-ignored): `artifacts/bin/<Project>/<configuration>_<tfm>/`, `artifacts/obj/<Project>/`, and NuGet packages in `artifacts/package/<configuration>/`.

## Test
- Run all tests: `dotnet test TailoredApps.Shared.slnx`
- Run specific test project: `dotnet test tests/TailoredApps.Shared.DateTime.Tests/TailoredApps.Shared.DateTime.Tests.csproj`
- Run single test: `dotnet test --filter "FullyQualifiedName=TailoredApps.Shared.DateTime.Tests.DateTimeProviderTests.As_Library_User_When_Get_Now_I_Get_Mine_System_Date_In_Current_Timezone_And_Local_Kind"`
- Run on one framework only: add `-f net10.0` (or `-f net11.0`); without it every test runs twice.
- Run the sample service: `dotnet run --project samples/TailoredApps.Shared.Demo.WebApi -f net10.0` (`http://localhost:5080`: the browser client, API under `/api`; no network needed).
  With the Aspire dashboard (`http://localhost:15080`): `dotnet run --project samples/TailoredApps.Shared.Demo.AppHost`.
- With coverage, as CI does: `dotnet test TailoredApps.Shared.slnx -p:CollectCoverage=true -p:CoverletOutputFormat=opencover`.
  Write MSBuild properties as `-p:Name=value`: Git Bash on Windows rewrites `/p:` into a path and the command fails with `MSB1008`.

## Docs
- The site is built with **Zensical** (`pip install zensical==0.1.6`, the version CI pins), which reads `mkdocs.yml` and `mkdocs-en.yml` as they are - there is no `zensical.toml`.
- `zensical build --strict --clean -f mkdocs.yml`, then `zensical build --strict --clean -f mkdocs-en.yml` - both must pass. Output: `site/` and `site/en/`.
- Diagrams are ```` ```mermaid ```` blocks, with the same diagram in both languages; prefer one that fits on a screen, and look at it in a browser (`zensical serve -f mkdocs.yml`): the build does not check Mermaid syntax.
- `overrides/` is the `custom_dir` of both sites: `javascripts/diagrams.js` and `stylesheets/diagrams.css` are the full-window viewer for the diagrams (zoom, drag). Zensical draws
  a diagram into a *closed* shadow root, so the viewer moves the diagram's element instead of reading its SVG; after raising the Zensical version check in a browser that it still opens.

## Public API compatibility
- `dotnet build TailoredApps.Shared.slnx -c Release -p:ValidatePublicApi=true` compares the public API of every library with the same
  package at the baseline version on nuget.org (`PublicApiBaselineVersion` in `src/Directory.Build.targets`, currently `2.0.0`) and fails
  on a breaking change (`CP0001`, `CP0002`, ...). Adding API passes. The *Build & Test PR* workflow builds with the switch on.
- On `master` (3.0) the `TailoredApps.Shared.Mediator*` libraries are left out of the comparison (a group in `src/Directory.Build.targets`):
  3.0 renamed them from `TailoredApps.Shared.MediatR*`, so the baseline has no package with their id, and their public API changed on purpose. A deliberate break in another library is recorded member by member in that library's
  `CompatibilitySuppressions.xml` (build it with `-p:ValidatePublicApi=true -p:ApiCompatGenerateSuppressionFile=true`, review it), so the rest
  of its API stays guarded; DateTime, ExceptionHandling, PayNow and Tpay have one for the obsolete members 3.0 removed. When `3.0.0` is
  published, remove the group and the suppression files and raise the baseline to `3.0.0`.
- A library that did not exist in the baseline sets `<PublicApiBaselineVersion>` in its csproj to the first version it was published in,
  and `<SkipPublicApiValidation>true</SkipPublicApiValidation>` until it has been published at all.
- On `release/1.x` (no such switch there) run per library:
  `dotnet build src/<Library>/<Library>.csproj -c Release -p:EnablePackageValidation=true -p:PackageValidationBaselineVersion=1.6.0`.

# Architecture

The repository is 27 NuGet packages (`TailoredApps.Shared.*`) under `src/`, with one test project per library family under `tests/`.
Every library is consumed through dependency-injection extension methods. All packages are released together under a single version
taken from the git tag.

The main application is the sample service in `samples/` (namespace `TailoredApps.Demo.*`, never packed): a shop Web API that uses all 27
libraries, laid out like our real services - `TailoredApps.Shared.Demo.DataModel` (messages, responses, models per feature),
`.Demo.Services` (entities, `ShopDataContext`, repositories on the unit of work, handlers with one interface each, validators, policies,
mediator processors, mapper profiles; no ASP.NET Core) and `.Demo.WebApi` (`Program` + `Startup`, thin controllers sending messages with
`ISender`, minimal-API endpoints, JWT roles, the exception provider mapping `ShopException`). It also shows ForkForward.Mapper (samples
only: no library depends on a mapper) and every mediator feature; pre/post-processors and stream behaviors are registered by name because
scanning does not find them. The payment gateways are faked by an HTTP handler (`Payments/FakeGateway.cs`, also compiled into the AOT
smoke app), e-mail goes to the console and the database is SQLite in memory. Two more projects sit around it: `.Demo.Client`, a Blazor
WebAssembly client with MudBlazor that references `.Demo.DataModel` only and is served by the WebApi (it targets `net10.0` alone: Mono
cannot run the runtime-async `net11.0` assets), and `.Demo.AppHost`, a .NET Aspire host (single framework, `TargetFrameworks` cleared:
the Aspire SDK cannot cross-target; it starts the multi-targeted WebApi with `AddExecutable` and `--framework`, because `AddProject`
cannot; the shop's port under Aspire is `--Shop:Port`, default 5080). Both the client and the WebApi set `DisableBuildCompression`: after an
incremental build the gzip copy of the client's `dotnet.js` (which holds the list of its assemblies) kept the old list, so a browser failed
to load the page while a plain request looked fine - verify client changes in a browser. Endpoints under `/api/dev/` (token, gateway
confirmation) are mapped in the Development environment only. Stop an AppHost by ending its own process; never end `dcp` by name - other
Aspire applications of the user run on this machine.
`tests/TailoredApps.Shared.IntegrationTests` starts it with `WebApplicationFactory` (frozen `TimeProvider`, recorded e-mail) and runs in CI
with the other tests. A new library is added to the demo with a test of its scenario.

## Build configuration shared by every project
- `Directory.Build.props` (root): artifacts output, `TargetFrameworks` (`net10.0;net11.0` for every project) and `LangVersion=latest`, so both target frameworks compile with the same C# version. It stamps the build time into `SourceRevisionId` for Release builds only, and a Debug build carries no commit id either: a value that changes with every build (or commit) made every build recompile everything and renamed the content-named files of the WebAssembly client each time.
- `TreatWarningsAsErrors` and `MSBuildTreatWarningsAsErrors` are on for every project (`Directory.Build.props`), NuGet audit included (`NU1901`-`NU1904`): a new advisory for a transitive package breaks the build without a code change. Fix it with a direct reference to the patched version (see `Microsoft.Bcl.Cryptography`). Let a warning through only in the project it concerns, with the reason in a comment. One exception: in test projects a run with `CollectCoverage=true` leaves `MSBuildTreatWarningsAsErrors` off (`tests/Directory.Build.props`), because coverlet reports a missing hits file at random.
- `eng/RuntimeAsync.targets` (imported by `src/Directory.Build.targets` and `samples/Directory.Build.targets`): turns on runtime async for the `net11.0` assets of the libraries and the demo (`UseRuntimeAsync`, opt out per project or per build). Tests are compiled the classic way on purpose. Never set `Features` or `EnablePreviewFeatures` in a csproj.
- Trimming and NativeAOT: options are bound by the generated configuration binder (`EnableConfigurationBindingGenerator` in `src/Directory.Build.props`; `Email.Office365` opts out because of its certificate options). A library that is AOT-safe sets `<IsAotCompatible>true</IsAotCompatible>` in its csproj; `eng/AotCompatible.globalconfig` then turns every trimming/AOT analyzer warning into an error there. JSON in those libraries goes through a `JsonSerializerContext` (`JsonSerializer` with a `JsonTypeInfo`, never the reflection overloads); generic parameters that reach the container carry `DynamicallyAccessedMembers`.
- `tests/TailoredApps.Shared.AotSmoke` (console: payments, options, signatures, the mediator with its behaviors but no cache), `tests/TailoredApps.Shared.AotSmoke.Web` (minimal API: WebApi, ExceptionHandling, Email, `[Authorize]` with JWT) and `tests/TailoredApps.Shared.AotSmoke.Caching` (the mediator response cache) are applications, not test projects: the *NativeAOT smoke test* job publishes them with NativeAOT for `net10.0` and `net11.0` on Linux and Windows and runs them. Together they reference exactly the `IsAotCompatible` libraries; add a library and a check there when it becomes AOT-safe. The first two allow no trim/AOT warning at all. The caching one exists because `Microsoft.Extensions.Caching.Hybrid` still reports warnings for a JSON fallback: it lets `IL2026`/`IL2070`/`IL3050` through and the job fails when such a warning names any other assembly - never loosen the other two instead. Publishing needs clang and zlib (Linux) or the C++ build tools (Windows). With Visual Studio 2026 a `net10.0` publish fails unless `C:\Program Files (x86)\Microsoft Visual Studio\Installer` (vswhere.exe) is on the PATH.
- Known platform limits, verified on .NET 11: MVC controllers do not work under NativeAOT (routes answer 404) and EF Core is not AOT-ready, so the EntityFramework family stays outside the AOT set (as do `Mediator.ML`, Stripe and `Email.Office365`, because of their dependencies); the container cannot close an open generic service over a value type under NativeAOT, which is why the mediator behaviors have a closed, per-request registration; Blazor WebAssembly (Mono) cannot execute runtime-async methods, so the `net11.0` assets fail there with `PlatformNotSupportedException`.
- Package versions are managed centrally in `Directory.Packages.props`; a project file lists `<PackageReference Include="X" />` without a version.
  Packages tied to the runtime generation (`Microsoft.Extensions.*`, `Microsoft.EntityFrameworkCore*`) have one `PackageVersion` per target
  framework in conditional groups (`net10.0` -> `10.*`, `net11.0` -> `11.*`). Adding such a dependency means adding it to both groups.
- Most versions float (`10.*`, `1.*`). The weekly *Bump dependencies* workflow (`scripts/Bump-Deps.ps1`) raises the pinned ones and writes its own docs entry.
- Project files hold only what is their own (PackageId, Title, Description, tags, references). Target frameworks, `SourceRevisionId`, nullable, packaging and the shared package metadata come from `Directory.Build.props`, `src/Directory.Build.props`, `tests/Directory.Build.props` and `samples/Directory.Build.props`.
- `nuget.config` restricts package sources to nuget.org.

## Library families and how they fit together
- **Payments** - `TailoredApps.Shared.Payments` holds the contracts: `IPaymentProvider` (channels, `RequestPayment`, `GetStatus`, and the
  legacy `TransactionStatusChange`), `IWebhookPaymentProvider` (`HandleWebhookAsync` returning `PaymentWebhookResult` Ok / Ignore / Fail) and the
  `IPaymentService` facade that picks a provider by its `Key`. Hosts call `AddPayments(...)` and `RegisterPaymentProvider<T>()`.
  Each provider is its own package (`Payments.Provider.*`) with the same shape: `XServiceOptions` bound from `Payments:Providers:X`, a service
  caller (HTTP calls and signature verification), `XProvider`, and a `RegisterXProvider()` extension. HotPay is the smallest one to copy.
  Signature checks must fail closed and use `Payments/Security/WebhookSignature` (constant time); identifiers placed in gateway URLs go through `PaymentIdentifier`.
  A gateway that cannot handle a call (5xx, 408, 429, no answer) is `PaymentGatewayException` from every provider; creating a payment turns a 4xx into
  `Rejected`, and a failed status query is always `PaymentGatewayException`. A provider on an SDK translates its exceptions (Stripe: `StripeException`).
- **Mediator** - built on **ForkForward.Mediator** (a fork of MediatR 12.5.0; namespace `ForkForward.Mediator`, registration `AddMediator`), not on the
  MediatR package; 3.0 renamed the libraries, packages and namespaces from `TailoredApps.Shared.MediatR*` to `TailoredApps.Shared.Mediator*` (the old ids stay on nuget.org with 2.x and the first two previews). Inside `TailoredApps.Shared.*` namespaces the class `Mediator` of the fork has to be written `ForkForward.Mediator.Mediator`: the short name is a namespace there (CS0118). `PipelineRegistration` adds the behaviours in a fixed order:
  Logging -> Validation (FluentValidation) -> Caching -> Fallback -> Retry.
  A request opts in by having an `ICachePolicy<,>`, `IFallbackHandler<,>` or `IRetryableRequest<,>` implementation, which assembly scanning (Scrutor) registers.
  Caching uses `HybridCache` (registered by `RegisterPipelineBehaviors()`). Scanning is marked `RequiresUnreferencedCode`; a trimmed or NativeAOT
  application registers by name instead (`AddPipelineBehaviors<,>()` / `AddPipelineBehaviorsWithoutCaching<,>()`, `AddCachePolicy`, `AddFallbackHandler`,
  `AddRetryPolicy`, `AddCacheSerialization(JsonSerializerContext)`), and the default cache key refuses to run without reflection-based JSON. Satellites: `Mediator.Caching` (marker contracts), `Mediator.Email`,
  `Mediator.PagedRequest`, and `Mediator.ML`, whose namespace is `TailoredApps.Shared.Mediator.ImageClassification`, not the project name.
- **EntityFramework** - a unit of work over `DbContext` with hooks (before/after save, commit, rollback) that also drive audit change collection,
  plus paging/sorting/filtering extensions (dynamic LINQ with sort-field validation). `EntityFramework.UnitOfWork.WebApiCore` adds the MVC
  transaction filter (`AddUnitOfWorkForWebApi<,>`); `EntityFramework.UnitOfWork.MinimalApi` is the same rule as an endpoint filter
  (`WithUnitOfWorkTransaction()`). `Querying` holds the framework-free query contracts used by both EntityFramework and `Mediator.PagedRequest`.
- **ExceptionHandling** - `AddExceptionHandlingForWebApi<,>` plus a filter and middleware; an `IExceptionHandlingProvider` maps exceptions to the
  response model. Unexpected exceptions are answered with 500 and a generic message. Exceptions mapped to 4xx are not logged as errors (middleware
  diagnostics suppressed, Debug entry instead), and `LoggingBehavior` logs validation refusals and cancellations at Information.
  `ExceptionHandling.MinimalApi` holds the endpoint-filter counterparts for minimal APIs (`WithExceptionHandling()`, `WithValidation<T>()`).
  The `*.MinimalApi` packages were added next to the existing libraries on purpose: the MVC ones were not changed.
- **Email** - `IEmailProvider` with SMTP, console and Office365 providers (`Register*Provider()`), and message builders that HTML-encode template variables.
- **WebApi** - `builder.AddTailoredWebApiDefaults()` and `app.MapTailoredWebApiDefaults()` wire OpenTelemetry (OTLP), health checks and HTTP
  client resilience with service discovery from the `WebApiDefaults` configuration section. `WebApi.OpenApi` (`AddTailoredOpenApi()`,
  `MapTailoredOpenApi()`) has the build write `openapi/openapi.json` with the FluentValidation rules in it and serves that file with Scalar
  and Swagger UI in Development; nothing is generated at run time. Its `build/*.targets` replaces the `GenerateOpenApiDocuments` target of
  `Microsoft.Extensions.ApiDescription.Server` and keeps the file out of the publish output. After changing a message, validator or
  endpoint of the demo, build it (Debug, both frameworks) and commit the document: the PR job *OpenAPI document is current* compares it.
  `samples/TailoredApps.Shared.Demo.OpenApi` (one project, `net10.0` only, port 5090) shows every feature of this library and commits its
  document too; a new feature of the library gets a place there, a row in its README and `docs*/Demo/OpenApi.md`, and a check in `OpenApiSampleTests`.

`Payments.Tests` covers the core library and every provider; `Mediator.Tests` also covers `Mediator.Email` and `Mediator.PagedRequest`; `Email.Tests` also covers `Email.Office365`.

# Branches and releases

- `master` is the **3.0** line, in a test phase: pre-releases are tagged `v3.0.0-preview.N`, and breaking changes are allowed until `3.0.0`
  but must be deliberate (the PR build still compares the libraries with `2.0.0`, see *Public API compatibility*). 3.0 replaces MediatR with
  ForkForward.Mediator and renames the `MediatR*` libraries to `Mediator*`; `docs/Migration/v3.md` lists what an application has to change.
- `release/2.1` is the **2.1.x** maintenance line (branched from `v2.1.0`): fixes only, tagged `v2.1.N` from that branch, compatible with `2.0.0`.
- `release/1.x` is the **1.6.x** maintenance line (it still builds `net8.0`, `net9.0` and the `netstandard` assets): security fixes only,
  tagged `v1.6.N` from that branch, binary compatible with `1.6.0`.
- Pushing any `v*` tag publishes all 27 packages to nuget.org and creates the GitHub Release. It cannot be undone, so never push a tag
  unless explicitly asked. `release.yml` uses nuget.org Trusted Publishing (GitHub OIDC, environment `nuget`, secret `NUGET_USER`) - there is
  no stored API key. The job fails if any package push fails; when checking a release, read the push step, not just the run colour.
- Pull requests target `master` (or `release/**`) and are squash-merged. PR checks: *Build & Test PR* (Windows, includes the public API comparison) and *Docs guard*.
- Consumers mostly build with the .NET 10 SDK (C# 14). Keep C# 15 `union` types out of the public API - an older compiler can only reach
  them through `.Value`. `closed` hierarchies and other C# 14/15 syntax inside the libraries are fine.

# Repository conventions

- `.gitattributes` declares `* binary`: `git diff` and `--stat` show every file as `Bin`. Use `git diff --text`; files changed on both sides of a merge conflict unless a merge driver is forced.
- Line endings and BOMs are mixed (many sources are CRLF with a BOM). Preserve what a file already uses when editing it.
- Workflows pin every action to a commit SHA with a version comment (Dependabot keeps them current) and declare least-privilege `permissions`. Keep both when editing workflows.
- `docs/Security/index.md` (and `docs-en/`) records the security review, the behaviour it changed and the follow-ups that are still open.

# Code Style Guidelines

## Naming Conventions
- Use PascalCase for class, method, property, interface names
- Interface names should start with "I" (e.g., `IPaymentProvider`)
- Use descriptive names for types and members
- Use verb phrases for method names (e.g., `SendMail`)

## Code Organization
- Use namespaces that match directory structure
- One file-scoped namespace per file (`namespace X;`), as `.editorconfig` requires
- Group related functionality in dedicated projects
- XML documentation on public interfaces and classes

## Error Handling
- Use exceptions for exceptional cases, not control flow
- Validate method arguments with explicit checks

## Testing
- Use xUnit for unit tests
- Test method naming format: `When_Condition_Should_ExpectedBehavior`
- Arrange-Act-Assert pattern for test structure

# Documentation (mandatory for every library)

Documentation is part of "done". Any PR that adds or changes a shared library MUST include its
documentation in the **same PR** — a PR without it is incomplete and will be rejected.
`DOCUMENTATION_RULE.md` is the authoritative spec; always follow it. The essentials:

## Docs spec — always include
- A library page in **both** languages: `docs/Libraries/<Name>/index.md` (Polish) and
  `docs-en/Libraries/<Name>/index.md` (English).
- Each page, in this order: header + NuGet/License badges → description → installation
  (`dotnet add package ...`) → DI registration (`Program.cs`) → real usage example → API Reference
  table → **🤖 AI Agent Prompt** section.
- Register the page in the `nav` of **both** `mkdocs.yml` and `mkdocs-en.yml`.
- Add a row to the library table in **both** `docs/index.md` and `docs-en/index.md`.
- `zensical build --strict` must pass for both configs (no orphan pages, no broken links). Never leave a
  stray page outside the nav.

## AI-setup spec — always include
Every library page MUST carry a `## 🤖 AI Agent Prompt` section: a ready-to-paste prompt block that
tells an AI coding agent how to wire the library into a project. It must state:
- **Registration** — the exact `Program.cs` calls.
- **What gets configured** — the public surface.
- **Configuration** — the keys or options.
- **Rules** — the dos and don'ts the agent must follow.

## Package- and IDE-facing docs
- A `README.md` next to the library csproj. It is packed into the NuGet package automatically (`src/Directory.Build.props`) and is
  the page nuget.org shows; nothing goes into the csproj.
- XML doc comments on every public type and member (`<GenerateDocumentationFile>True</GenerateDocumentationFile>`).

When in doubt, mirror an existing page such as `docs/Libraries/EntityFramework/UnitOfWork.WebApiCore.md`.

## Automated dependency bumps
`.github/workflows/bump-deps.yml` changes the package versions in `Directory.Packages.props`, and every bump ships its own docs entry.
`scripts/Bump-Deps.ps1 -RecordsPath <json>` emits a machine-readable BUMP/SKIP report and
`scripts/New-BumpDocs.ps1 -RecordsPath <json>` turns it into a dated entry on
`docs/Dependencies/index.md` + `docs-en/Dependencies/index.md`. Only the region between the
`<!-- BUMP-LOG:START -->` / `<!-- BUMP-LOG:END -->` markers is rewritten — never hand-edit it.

## Enforcement
- **CI (blocking):** the *Docs guard* workflow (`.github/workflows/docs-guard.yml`) fails a PR when
  `src/**` changed without matching `docs/**` + `docs-en/**` updates (escape hatch: add the `skip-docs`
  label), and runs `zensical build --strict` for both sites (the check is still named *mkdocs build --strict*: branch protection
  requires it by that name). Both checks block merge.
- **Local (pre-push):** enable the shared hook once per clone — `git config core.hooksPath .githooks`.
  It blocks a push that changes `src/**` without docs. Bypass a single push with `SKIP_DOCS_CHECK=1 git push`.
- **Changelog:** GitHub Releases are generated from merged PRs on every `v*` tag; note categories live in
  `.github/release.yml`. Label PRs (`new-library`, `feature`, `bug`, `documentation`, `dependencies`) so
  they group correctly.