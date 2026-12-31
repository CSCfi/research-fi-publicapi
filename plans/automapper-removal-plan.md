Status: Draft
2026-12-30

# Plan: Remove AutoMapper

## 1. Goal and scope

Remove AutoMapper (12.0.1) completely from the solution and use explicit, hand-written mapping instead.
The API responses, exporter output and indexed Elasticsearch documents must not change, except for
differences the team explicitly agrees to.

Why:
- Mapping is no longer hidden behind conventions. Each member is visible, can be searched and is checked
  by the compiler, including nullable analysis.
- The project no longer depends on AutoMapper licensing or version changes. Versions after 12.x/13.x moved
  to a commercial license.
- Debugging EF Core SQL translation becomes easier, because the `Select` expressions are written by hand.

Out of scope:
- Changing the API contract.
- Elasticsearch mapping or index changes.
- Refactoring repository query logic beyond what is needed to replace `ProjectTo`.
- Introducing another mapping library such as Mapster or Mapperly. See the open decisions.

## 2. Current inventory

### Packages and DI

| Project | Reference | Actual source usage |
|---|---|---|
| [Interface.csproj](../aspnetcore/src/Interface/Interface.csproj) | `AutoMapper`, `AutoMapper.Extensions.Microsoft.DependencyInjection` | Profiles in `Maps/V1`, `Maps/V2`; `IMapper` in services |
| [ElasticService.csproj](../aspnetcore/src/ElasticService/ElasticService.csproj) | both | **None.** Used only to pass the dependency transitively to the test projects |
| [DatabaseContext.csproj](../aspnetcore/src/DatabaseContext/DatabaseContext.csproj) | `AutoMapper.Extensions.Microsoft.DependencyInjection` | **None.** Used only to pass the dependency transitively to Repositories, Indexer and Exporter |
| Repositories / Indexer / Exporter | no direct reference (they use the transitive one) | Repositories profiles and `ProjectTo`; Indexer and Exporter use `AddAutoMapper` |

DI registrations:
- [Indexer/Program.cs](../aspnetcore/src/Indexer/Program.cs): `AddAutoMapper(typeof(IUnitOfWork).Assembly)`
- [Interface/Program.cs](../aspnetcore/src/Interface/Program.cs): `AddAutoMapper(typeof(ApiPolicies).Assembly)`
- [Exporter/Program.cs](../aspnetcore/src/Exporter/Program.cs): `AddAutoMapper(typeof(ApiPolicies).Assembly)`

### A. Repositories: EF Core projections (`ProjectTo`), high risk

Profiles in `aspnetcore/src/Repositories/Maps/`:

- `FundingCallProfile`
- `FundingDecisionProfile`
- `InfrastructureProfile`, which also covers `InfrastructureService`
- `OrganizationProfile`
- `PublicationProfile`
- `ResearchDatasetProfile`

`ProjectTo` call sites:
- In both `GetAll` and `GetChunk` of the FundingCall, FundingDecision, Publication, ResearchDataset,
  Infrastructure and InfrastructureService index repositories.
- In `OrganizationCacheRepository.GetAllAsync`.

These are translated to SQL. The replacement must be an `Expression<Func<TEntity, TModel>>` that EF Core
can translate. Implicit AutoMapper behavior that must be reproduced explicitly:

- Nested type maps that are applied automatically, for example:
  - `DimReferencedatum → ReferenceData`
  - `DimPid → PersistentIdentifier`
  - `DimKeyword`, `DimName`
  - organizations, DTOs and contact information
- Automatic collection mapping, often to `List<T>`.
- `ConvertUsing` converters:
  - `DimDate → DateTime?`, where `Id == -1` becomes `null`
  - `DimWebLink → string?`
  - `DimKnownPerson → ORCID`
  - `BrWordsDefineACluster → string`
- `AddTransform<string?>`: blank or whitespace strings become `null`. This applies to many nested maps and to
  Publication at the top level.
- Members with matching names are mapped implicitly. Members marked `Ignore()` keep their default values.
- `AllowNullCollections` and `AllowNullDestinationValues`, plus AutoMapper's null-check wrapping for
  navigations in projections.

Notable business logic in the projections, which must be preserved exactly:

- **FundingCall**
  - `ContinuousApplication = DimDateIdOpen == -1 && DimDateIdDue == -1`.
  - Application and foundation URLs come from `DimWebLinks.SingleOrDefault(type, language)`.
- **FundingDecision**
  - `CallProgrammeParent1..6` follow `DimCallProgrammeId2s.SingleOrDefault(cp => cp.Id != -1)` chains.
  - Keywords use the scheme `"Tutkimusala"`.
  - Identified topics come from `BrWordClusterDimFundingDecisions.SelectMany`.
  - `ParentFundingGroupPerson` comes from the parent decision.
- **Publication**
  - Years become UTC `DateTime` values.
  - `OpenAccess` and `PublisherOpenAccess` exclude `"9"`; License excludes `-1`.
  - `InternationalPublication`: `9` becomes `null`, otherwise `== 1`.
  - Preprint and self-archived values are selected by type.
  - DOI, ISBN and ISSN come from PIDs.
  - Org-publication fields come from `InverseDimPublicationNavigation`: `IsOrgPublication`,
    `IsCoPublication`, `CoPublicationID` and `OrganizationPartsOfCoPublication`.
  - Name ORCID comes from `PidType == "orcid"`.
- **ResearchDataset**
  - Language-specific names and descriptions.
  - `ContributorsHelper` filtering.
  - Schemes: `"Tieteenala2010"`, `"languages"`, `"license"` (`FirstOrDefault`), `"Avainsana"` and `"Theme"`.
  - Dataset relations exclude `"HasVersion"`; `VersionSet` uses `"HasVersion"`.
  - Catalog `SourceId` comes from the URN PID.
  - An identifierless organization gets `Id = null`.
- **Infrastructure / Service**
  - Many type constants.
  - `InfraDate` values are built when the ID is not `-1`.
  - National and international relations are split with `.ToList()`.
  - The responsible organization is `null` when the ID is `-1`.
  - Language variants, contact information and addresses.
- **Organization**
  - PIDs are filtered to BusinessID and PIC.
  - `LocalOrganizationUnitId`: `-1` or empty becomes `null`.
  - `ParentId`: `-1` or `null` becomes `null`.

Volume and runtime constraints:
- Publications and datasets are indexed in chunks of 15,000 records.
- `ApiDbContext` uses split queries and throws on `MultipleCollectionIncludeWarning`.

### B. Interface and Exporter: in-memory mappings (`_mapper.Map`), medium risk

Profiles:
- `aspnetcore/src/Interface/Maps/V1/`: FundingCall, FundingDecision, Infrastructure, InfrastructureService,
  Publication and ResearchDataset.
- `aspnetcore/src/Interface/Maps/V2/ResearchDatasetProfile.cs`.

Consumers:
- V1 services `Services/V1/*Service.cs`, plus `Services/V2/ResearchDatasetService.cs`. They map query
  parameters to search parameters, and service models to API models, for both search results and single
  results.
- [Exporter.cs](../aspnetcore/src/Exporter/Exporter.cs) maps Elasticsearch documents to V1 API models for
  FundingCall, FundingDecision, ResearchDataset and Publication.

Special cases:
- **Publication**
  - `Type → TypeCode`.
  - Publication, reporting and APC years are formatted as `"yyyy"`.
- **FundingDecision**
  - `FundingStartYearFrom` becomes January 1 of that year.
  - `CallProgramme.SourceId → CallProgrammeId`.
  - The same service `Organization` maps to both `Funder` and `Organization`.
- **ResearchDataset V1/V2**
  - Comma-separated languages and fields of science are split with `TrimEntries | RemoveEmptyEntries`.
  - V1 sets `FairDataUrl = "https://etsin.fairdata.fi/dataset/" + Id`.
- `ReferenceData` maps to many `CodeList` subclasses. Infrastructure uses its own reference-data type.
- Null handling:
  - A `null` source returns `null`. This matters for `GetPublication`, `GetInfrastructure` and similar
    methods, because the controllers return 404 when the result is `null`.
  - A `null` collection stays `null`.
- Name matching, flattening and implicit conversions: every API property must be audited.

### C. Tests that depend on AutoMapper

- `test/Indexer.Tests/Maps/*ProfileTest.cs`: `AssertConfigurationIsValid` and `ProjectTo` over in-memory
  `IQueryable`.
  - Covers FundingCall, FundingDecision (3 cases), Infrastructure, InfrastructureService, Publication and
    ResearchDataset.
  - Uses `EntityTestHelpers`.
- `test/Interface.Tests/Maps/V1|V2/*ProfileTest.cs`:
  - FundingCall and Infrastructure only check configuration.
  - The others assert mapping results.
- [FundingCallControllerTest.cs](../aspnetcore/test/Interface.Tests/FundingCallControllerTest.cs) builds a
  mapper for `FundingCallService`.
- `test/Repository.Tests/*IndexRepositoryTest.cs` call constructors with the mapper set to `null`. The
  constructor signatures will change.

## 3. Target design

### 3.1 Repositories: explicit projection expressions

- Create `aspnetcore/src/Repositories/Projections/` with one static class per aggregate, for example:

  ```csharp
  internal static class FundingCallProjections
  {
      public static readonly Expression<Func<DimCallProgramme, FundingCall>> ToFundingCall = e => new FundingCall
      {
          Id = e.Id,
          NameFi = e.NameFi == null || e.NameFi.Trim() == "" ? null : e.NameFi,
          // ...every member explicitly
      };
  }
  ```

- In the repositories, replace `ProjectTo<T>(_mapper.ConfigurationProvider)` with
  `.Select(FundingCallProjections.ToFundingCall)`. Use the same expression in `GetAll` and `GetChunk`.
- Remove `IMapper` from the constructors.
- Nested maps such as reference data, PIDs, dates and organizations:
  - Default: write them inline inside the expression. This is simple and translates reliably.
  - Option: use [LINQKit](https://github.com/scottksmith95/LINQKit) `Invoke()` with `AsExpandable()` or
    `Expand()` to reuse sub-expressions, such as `ReferenceDataProjections.ToReferenceData`. This removes
    duplication but adds a dependency. See the open decisions.
  - A plain C# method call inside an expression would be client-evaluated or fail translation. **Do not use
    one.**
- Write out the "whitespace → null" rule explicitly, for example with a shared pattern that EF can
  translate: `x == null || x.Trim() == "" ? null : x`. Verify that SQL Server translates it to
  `LTRIM(RTRIM())`.
- `DimDate` conversion: `e.DimDateIdOpen == -1 ? null : new DateTime(e.DimDateIdOpenNavigation.Year, ...)`.
  Copy the exact logic of the current `ConvertUsing`.
- After the explicit `Select`, evaluate whether the `.Include(...)` calls before it are redundant. EF ignores
  `Include` when there is a projection. Remove them only if the SQL stays the same.

### 3.2 Interface and Exporter: explicit mapping methods

- Create `aspnetcore/src/Interface/Maps/V1/<Resource>Mappings.cs` and
  `Maps/V2/ResearchDatasetMappings.cs` as static extension methods, for example:

  ```csharp
  public static class PublicationMappings
  {
      [return: NotNullIfNotNull(nameof(source))]
      public static ApiModels.Publication? ToApiModel(this Service.Models.Publication.Publication? source) => source is null ? null : new() { ... };
      public static PublicationSearchParameters ToSearchParameters(this GetPublicationsQueryParameters source) => new() { ... };
  }
  ```

- Shared helpers for reference data, organizations and code lists go in `Maps/Common` or in a version
  folder, so that the `ReferenceData → CodeList` subclass mappings are not duplicated.
- Static methods need no DI registration and do not conflict with the Scrutor conventions. Services and the
  Exporter call them directly.
- Collections: `source.Foo?.Select(x => x.ToApiModel()).ToList()`, which preserves `null`.
- Remove `IMapper` from the service constructors.

### 3.3 Conventions after removal

- Update [AGENTS.md](../AGENTS.md):
  - Data flow: "maps to `ApiModels` via explicit mapping methods".
  - The Conventions section: no AutoMapper; EF projections live in `Repositories/Projections`; API
    mappings live in `Interface/Maps/<Version>/*Mappings.cs`.

## 4. Phases and tasks

The phases are designed so that each PR can be merged and deployed on its own. AutoMapper and the new
mappings can coexist until phase 4.

### Phase 0: Baseline and parity tooling

| # | Task | Dependencies |
|---|---|---|
| 0.1 | Capture a JSON baseline from the test environment for every V1/V2 endpoint, covering lists and single items with several filters and pages. Also capture an Exporter run and a sample of Elasticsearch documents from every index | – |
| 0.2 | Capture the SQL generated by each repository (`ToQueryString()` or EF logging) and its runtime, especially the `GetChunk` queries for Publication and ResearchDataset | – |
| 0.3 | Build a small comparison script or test helper for semantic JSON diffs, ignoring order where order is not meaningful | 0.1 |
| 0.4 | Add test cases to the existing Profile tests that cover the special cases in section 2 (whitespace → null, `-1` dates, null sources). Run them against the AutoMapper implementation **before** the migration, so that they document the current behavior | – |

Acceptance: the baselines are stored outside the repository or in sanitized form, the comparison works,
and the new tests pass on the current code.

### Phase 1: Interface and Exporter mappings, one resource per PR or commit

Order, from simplest to most complex:
1. FundingCall
2. Infrastructure and InfrastructureService
3. ResearchDataset V2
4. ResearchDataset V1
5. FundingDecision
6. Publication

For each resource:

| # | Task |
|---|---|
| 1.x.1 | Write `<Resource>Mappings`: API model and query parameters → search parameters. Audit every property of the target type against the current profile, including implicit name matching |
| 1.x.2 | Switch the service, and for V1 resources also `Exporter.cs`, to the new methods. Remove `IMapper` from that service |
| 1.x.3 | Convert `Interface.Tests/Maps/...ProfileTest` into a `...MappingsTest` with the same assertions. Remove pure configuration checks and replace them with a test that covers all properties, for example a fully populated source object |
| 1.x.4 | Update `FundingCallControllerTest` (when doing FundingCall) |
| 1.x.5 | Compare the API JSON with the baseline |

Phase acceptance: `Interface/Maps` contains no `Profile` classes; Interface and Exporter no longer use
`IMapper`; the JSON comparison shows no differences.

### Phase 2: Repositories projections, one aggregate per PR

Order: Organization (small, used as a cache by other indexes) → FundingCall → Infrastructure and
InfrastructureService → ResearchDataset → FundingDecision → Publication.

For each aggregate:

| # | Task |
|---|---|
| 2.x.1 | Write `<Aggregate>Projections` as an `Expression` and copy the business logic exactly (section 2.A). List the members that AutoMapper mapped implicitly by name, and map them explicitly |
| 2.x.2 | Replace `ProjectTo` in `GetAll`, `GetChunk` and `OrganizationCacheRepository`. Remove the `IMapper` dependency |
| 2.x.3 | Convert `Indexer.Tests/Maps/<X>ProfileTest` to test the new expression in the same way (`AsQueryable().Select(expr)`) with the same fixtures. Update the `Repository.Tests` constructor calls |
| 2.x.4 | **Validate with SQL Server.** Compare `ToQueryString()` with the baseline from 0.2, confirm there is no client evaluation, and check runtime and memory use, especially for chunked queries |
| 2.x.5 | Run the Indexer in the test environment for that index only, and compare the Elasticsearch document sample with the baseline from 0.1 |

Phase acceptance: `Repositories/Maps` has been removed; there are no calls to `ProjectTo`; the indexed
documents match the baseline.

### Phase 3: Clean up dependencies

| # | Task |
|---|---|
| 3.1 | Remove `AddAutoMapper` from the Interface, Indexer and Exporter `Program.cs` files |
| 3.2 | Remove the package references from `Interface.csproj`, `ElasticService.csproj` and `DatabaseContext.csproj`. Add any dependencies that were previously transitive (for example `Microsoft.Extensions.DependencyInjection.Abstractions`) to the projects that actually need them |
| 3.3 | Check that `grep -ri automapper aspnetcore/` returns no results, including tests and `using` statements |
| 3.4 | Update `AGENTS.md` (section 3.3) and record a durable lesson in `/memories/repo/` (for example "EF projection: whitespace→null pattern and nested sub-expression rules") |
| 3.5 | Mark the plan `Implemented`, compact it to a summary and move it to `plans/done/` |

## 5. Acceptance criteria (whole plan)

- The solution contains no AutoMapper packages, `using AutoMapper` statements, `IMapper` usages, `Profile`
  classes or `ProjectTo` calls.
- `dotnet build PublicApi.sln` succeeds with no new nullable warnings, and `dotnet test` passes.
- The API JSON (V1 and V2), Exporter output and Elasticsearch documents match the baseline semantically.
  The only allowed differences are documented and approved.
- The generated SQL is equivalent, or the differences are justified, and the runtime of the indexing chunks
  has not regressed meaningfully (for example by no more than +10%).
- A full Indexer run succeeds in the test environment.
- `AGENTS.md` describes the new mapping conventions.

## 6. Testing strategy

| Level | What | Tool |
|---|---|---|
| Unit: API mappings | Every `Mappings` class: a fully populated source, null source, null collections, special cases (years, splits, URLs) | xUnit + FluentAssertions in `Interface.Tests/Maps` |
| Unit: projections | Expressions over in-memory `IQueryable` with the existing fixtures. Note that LINQ-to-Objects **does not prove** that SQL translation works, and its null semantics differ (a null navigation throws an NRE in memory) | `Indexer.Tests/Maps` |
| Translation | `ToQueryString()` and execution against SQL Server, run manually or as a skipped "system" test with a local connection string | `Repository.Tests` (existing skipped pattern) |
| Integration | Controller and `WebApplicationFactory` tests | `Interface.Tests` |
| Parity | API, Exporter and Elasticsearch comparison with the baseline | Phase 0 script |
| Performance | Indexer chunk runtime compared with the baseline | Logs and a stopwatch from the Indexer run |

## 7. Deployment and rollout

- Phase 1 PRs only change the API layer. Deploy them normally and compare the JSON in the test
  environment before production.
- Phase 2 PRs change indexed content, which only becomes visible after a reindex:
  1. Deploy the Indexer to the test environment and reindex the changed index.
  2. Compare the documents with the baseline.
  3. Deploy to production and run the normal reindex.
- Rollback: each PR can be reverted on its own. The Indexer creates a new index, so the previous index or
  alias stays available until the switch. Check the current alias mechanism in `ElasticService`.
- Do not release phase 3 before phases 1 and 2 are complete in production.

## 8. Risks and mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| EF fails to translate the expression, or switches to client evaluation | Indexer failure or a memory spike | Inline sub-expressions or use LINQKit; check with `ToQueryString()` against SQL Server (2.x.4) |
| Implicit AutoMapper behavior is missed (name matching, transforms, nested maps) | Silent data differences | Audit every property; populated-object tests; baseline comparison |
| Null and empty-collection semantics change | API JSON changes (`null` vs `[]`) | Tests for null sources; JSON diff; `AllowNullCollections` behavior documented per mapping |
| `null` → 404 behavior breaks | `GetSingle` endpoints return 200 or 500 | `NotNullIfNotNull` signature and a unit test for a null source |
| SQL performance of large aggregates (Publication, FundingDecision `CallProgrammeParent1..6`) | Slower indexing | Compare SQL and runtime with the baseline; leave these until last |
| Overlap with [organization-general-migration-plan.md](organization-general-migration-plan.md) | Merge conflicts and double validation | Agree on the order: do phase 2 for the overlapping aggregates either before or after that plan, not at the same time |
| Too large a PR | Review becomes difficult | One resource or aggregate per PR |
| Packages that used to come transitively disappear | Build breaks in phase 3 | Fix by adding explicit references (3.2) |

## 9. Open decisions

1. **Exact parity vs. fixing odd behavior.** Should strange current behaviors be preserved as they are (for
   example `InternationalPublication` 9 → null, or whitespace → null only in some maps)? Recommendation:
   preserve them exactly, and make any fixes in separate PRs.
2. **LINQKit or inline expressions?** LINQKit reduces repetition in nested maps (reference data, PIDs,
   organizations). Recommendation: start inline. Decide after the first aggregate, ResearchDataset or
   Infrastructure, if the duplication grows large.
3. **A source-generated mapper (Mapperly)?** It would reduce code but would bring back a mapping
   dependency, and it does not solve the EF projection side well. Recommendation: no.
4. **Shared code-list helpers** across versions and resources. Recommendation: one shared helper per
   target type.
5. **SQL Server test environment and sanitized fixtures** for the parity comparison. Who provides them, and
   where are they stored? They must not be committed to the repository.
6. **Performance tolerance** (for example +10%) and who approves it.
7. **Sequencing with the organization-general migration plan.**
