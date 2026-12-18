# Organization general migration plan

Status: Draft
2026-12-16

## Goal and scope

Prepare the public API's indexing pipeline for organizations represented through
`fact_organization_general`, including recognized and identifierless organizations
and their parent relationships. During the transition, organization data will
exist in both the current and new representations simultaneously. This plan
covers switching the application's affected organization reads to the new
representation and verifying that it works; dropping old tables or removing
other uses of them is out of scope.

This update changes API V1 under the hood only:
**there must be no changes visible to API users**. Database transition details
remain to be confirmed; public behavior is not an open design decision.

For equivalent logical data before and after the database migration, preserve
response fields and values, identifiers, localized names, null/empty behavior,
organization and contributor inclusion, hierarchy as presented, search/filter
results, ordering, pagination and exports. Do not expose new identifiers, names,
organization types or hierarchy levels merely because the new schema supports
them. Shared indexing changes must also leave V2 dataset behavior unchanged.
Internal representations may change only as needed to maintain these results.
If the new data cannot reproduce existing behavior, treat that as a blocker to
resolve with the database owners, not as permission to alter the API.

The current flow is SQL Server -> EF Core projections and repository
post-processing -> Elasticsearch -> API and JSON exports. A database change will
not appear in API responses until the affected indices have been rebuilt.

## Observed database model

- [`FactOrganizationGeneral`](../aspnetcore/src/DatabaseContext/Entities/FactOrganizationGeneral.cs)
  references both [`DimOrganization`](../aspnetcore/src/DatabaseContext/Entities/DimOrganization.cs)
  and [`DimIdentifierlessOrganization`](../aspnetcore/src/DatabaseContext/Entities/DimIdentifierlessOrganization.cs),
  and has a self-referencing parent. The scaffolded foreign keys, including the
  parent, are non-nullable integers. This alone does **not** establish which
  values mean absent, how the two organization references interact, or whether
  one recognized organization can have several bridge rows.
- [`FactContribution`](../aspnetcore/src/DatabaseContext/Entities/FactContribution.cs)
  currently exposes all three links: recognized organization, legacy
  [`DimIdentifierlessDatum`](../aspnetcore/src/DatabaseContext/Entities/DimIdentifierlessDatum.cs),
  and the new bridge. For migrated organization reads, the new bridge is the
  target source; confirm its population and semantics before switching.
- The legacy identifierless table also has other uses, including field values;
  do not assume the whole table is obsolete. Consent entities reference the new
  bridge, but no production reader outside generated entities/context was found
  for those relationships; the profile API delegates to its backend. Confirm
  ownership before proposing changes there.

## Affected areas

### Directly exposed to the change

| Area | Current behavior and risk | Investigation / likely work |
| --- | --- | --- |
| Research datasets | [`ResearchDatasetProfile`](../aspnetcore/src/Repositories/Maps/ResearchDatasetProfile.cs) filters and projects contributions using legacy IDs. [`ResearchDatasetIndexRepository`](../aspnetcore/src/Repositories/ResearchDatasetIndexRepository.cs) picks direct recognized organization, then a recognized organization linked from legacy identifierless data, then the legacy name. A bridge-only contribution can be filtered out. | Map both new organization types to reproduce the current precedence and output for equivalent data, preserving person, role, IDs, language variants and empty/sentinel handling. Review [`ContributorHelper`](../aspnetcore/src/Service.Models/ResearchDataset/ContributorHelper.cs) if still needed. |
| Publication organizations and authors | [`PublicationProfile`](../aspnetcore/src/Repositories/Maps/PublicationProfile.cs) projects `DimOrganizationId`, including contributions from organization parts of co-publications. [`PublicationIndexRepository`](../aspnetcore/src/Repositories/PublicationIndexRepository.cs) resolves these IDs through the cache and groups units by `ParentId`; some unit paths assume a parent exists. Bridge-only links or different hierarchy shapes can be missed or fail. | Map bridge identities and parent paths to the existing main organization, unit, author affiliation and co-publication outputs. Preserve recognized organization and unit identifiers and existing inclusion behavior; investigate missing parents and multiple levels without introducing new visible hierarchy. |
| Organization lookup and hierarchy | [`OrganizationCacheRepository`](../aspnetcore/src/Repositories/OrganizationCacheRepository.cs) reads recognized organizations for the indexer cache; [`OrganizationProfile`](../aspnetcore/src/Repositories/Maps/OrganizationProfile.cs) derives `ParentId` from `DimOrganizationBroader`. [`Indexer`](../aspnetcore/src/Indexer/Indexer.cs) preloads this projection into a cache keyed by recognized organization ID. | Determine whether the legacy hierarchy remains valid and whether separate bridge-keyed lookup is needed. Avoid mixing bridge IDs and dimension IDs or silently collapsing distinct bridge rows. Check cache population and its consumers. |
| Infrastructure participants | [`InfrastructureProfile`](../aspnetcore/src/Repositories/Maps/InfrastructureProfile.cs) selects participant contributions only when `DimOrganizationId != -1`. [`InfrastructureServiceIndexRepository`](../aspnetcore/src/Repositories/InfrastructureServiceIndexRepository.cs) separately selects recognized IDs from contributions. [`InfrastructureIndexRepository`](../aspnetcore/src/Repositories/InfrastructureIndexRepository.cs) enriches organizations using the cache. | Confirm whether these contribution types migrate. If so, update both infrastructure and embedded infrastructure-on-service paths to preserve current participant inclusion and recognized PIDs. Do not newly expose identifierless participants. Responsible organizations currently use a separate direct reference: change only if its source changes. |

### Conditional or downstream impact

- Funding calls and decisions use direct organization relationships rather than
  the new contribution bridge:
  [`FundingCallIndexRepository`](../aspnetcore/src/Repositories/FundingCallIndexRepository.cs),
  [`FundingCallProfile`](../aspnetcore/src/Repositories/Maps/FundingCallProfile.cs),
  [`FundingDecisionProfile`](../aspnetcore/src/Repositories/Maps/FundingDecisionProfile.cs),
  and [`FundingDecisionIndexRepository`](../aspnetcore/src/Repositories/FundingDecisionIndexRepository.cs).
  They depend on the recognized-organization cache and must be regression-checked
  if cache identity or source changes. Migrate their relationships only if the
  database owners confirm they change.
- Public shapes have different capabilities:
  [`dataset organization`](../aspnetcore/src/ApiModels/Common/ResearchDataset/Organization.cs)
  has nullable ID and names, while
  [`publication organization`](../aspnetcore/src/ApiModels/V1/Publication/Organization.cs)
  exposes a main organization and units. Preserve their current representation
  and inclusion rules; do not invent public identifiers or expose deeper structures.
- Preserve search semantics when indexed values change: dataset organization
  name/ID filters in
  [`ResearchDatasetQueryGenerator`](../aspnetcore/src/ElasticService/ElasticSearchQueryGenerators/ResearchDatasetQueryGenerator.cs),
  publication organization/unit filters in
  [`PublicationQueryGenerator`](../aspnetcore/src/ElasticService/ElasticSearchQueryGenerators/PublicationQueryGenerator.cs),
  and infrastructure participant identifier filters in
  [`InfrastructureQueryGenerator`](../aspnetcore/src/ElasticService/ElasticSearchQueryGenerators/InfrastructureQueryGenerator.cs).
  Review API mapping, Elasticsearch mappings and exports for unintended changes
  if internal indexed data changes. Public shapes and ID meanings must not change.
- [`DatabasePreflightCheck`](../aspnetcore/src/Indexer/DatabasePreflightCheck.cs)
  counts publication contribution references, not organization links. It can
  pass even if organization resolution breaks. Assess a targeted operational
  check after the new data rules and expected population are known.
- EF entities and [`ApiDbContext`](../aspnetcore/src/DatabaseContext/ApiDbContext.cs)
  are generated. If the deployed schema differs from the current scaffold,
  have the schema owner regenerate and review them using the documented
  [scaffolding process](../aspnetcore/src/DatabaseContext/readme.md); do not
  hand-edit generated files or assume schema changes are complete.

## Coverage assessment

Existing coverage is **not sufficient for this migration**:

- [`ResearchDatasetProfileTest`](../aspnetcore/test/Indexer.Tests/Maps/ResearchDatasetProfileTest.cs)
  projects an in-memory entity with both a recognized and legacy identifierless
  organization and verifies the helper projection. It does not exercise the new
  bridge, SQL translation, or final contributor selection.
  [`ResearchDatasetIndexRepositoryTest`](../aspnetcore/test/Repository.Tests/ResearchDatasetIndexRepositoryTest.cs)
  covers empty contributor cleanup, not the three-way selection.
- [`PublicationProfileTest`](../aspnetcore/test/Indexer.Tests/Maps/PublicationProfileTest.cs)
  checks direct contribution IDs; [`PublicationIndexRepositoryTest`](../aspnetcore/test/Repository.Tests/PublicationIndexRepositoryTest.cs)
  checks a recognized main organization and unit using manually preloaded cache
  entries. Neither tests bridge resolution or cache population from the database.
  The indexer processes publications/datasets one at a time; the existing
  publication repository test exercises the batch method.
- [`InfrastructureProfileTest`](../aspnetcore/test/Indexer.Tests/Maps/InfrastructureProfileTest.cs)
  covers recognized participant projection, not bridge-backed participants.
  There is no dedicated repository test of the infrastructure-service
  participant lookup. No tests reference the new bridge entities.
- [`ResearchDatasetSystemTest`](../aspnetcore/test/Interface.Tests/ResearchDatasetSystemTest.cs)
  queries Elasticsearch and is skipped; it does not prove database-to-index
  mapping. Existing V1/V2 API mapping tests check output
  shapes from already constructed service models.
- The existing [historical coverage report](../aspnetcore/TestResults/final-baseline/coverage-summary.md)
  records no coverage for the organization projection constructor or the
  infrastructure-service lookup and excludes generated entities. It is not a
  fresh measurement or evidence of SQL translation.

## Decisions needed before implementation

The examples below are hypothetical: IDs are illustrative, and `absent` means
the database's not-yet-confirmed representation of a missing relationship, not
a literal database value. These questions concern how to preserve the **existing**
API output, not whether to change it.

### 1. How are missing links and roots represented?

`FactOrganizationGeneral` has non-nullable integer references to both
`DimOrganization` and `DimIdentifierlessOrganization`, as well as a non-nullable
`ParentOrgGeneralId`. For example:

| Bridge row | Recognized organization | Identifierless organization | Parent |
| --- | --- | --- | --- |
| `FactOrganizationGeneral.Id = 100` | `DimOrganization.Id = 10` | absent | absent |
| `FactOrganizationGeneral.Id = 101` | absent | `DimIdentifierlessOrganization.Id = 20` | bridge `100` |

What actual FK values represent `absent`? Are there sentinel rows (and, if so,
which values), or another convention? Can both organization references point to
real rows, or can neither? For a root, does the parent point to a sentinel or
itself? Can other cycles exist? The legacy code checks `-1` in some places; do
not assume that convention also applies to the new links.

### 2. Which reads switch, and how do we detect inconsistent data?

For example, a dataset's `FactContribution` may currently have
`DimOrganizationId = 10` and also have `FactOrganizationGeneralId = 100`.
During the transition, does bridge `100` always describe the same contributor
as the old links? Are bridge links populated for every relevant dataset,
publication and infrastructure contribution before the application switches?
Which other organization relationships need the new path?

If the legacy link points to organization `10`, but bridge `100` points to a
different organization or is missing, how should that discrepancy be detected
and reported to operators? What stops rollout until the data is corrected?
The new representation is the target for affected reads; a silent fallback to
the old link must not make an incomplete migration look successful.

### 3. Can a single organization have multiple bridge contexts?

For example, suppose bridge rows `100` and `200` both point to
`DimOrganization.Id = 10`, but have different parents or sources. Can this
occur, and if so, which parent should a `FactContribution` referencing row
`200` use? Can either parent or child be identifierless, and how many levels
can occur?

The current cache is keyed by `DimOrganization.Id`, so both rows would otherwise
share key `10`. How can each bridge context be retained without collisions or
duplicating a public organization? Which existing public organization or unit
ID corresponds to each context?

### 4. How do new fields reproduce existing names and identifiers?

For example, a legacy identifierless dataset contributor may use
`DimIdentifierlessDatum.ValueFi = "Example institute"` and
`ValueUnd = "Example Institute"`; the current dataset projection maps these to
`NameFi` and `NameVariants`, respectively. Which
`DimIdentifierlessOrganization` fields contain those same values? If both a
recognized and an identifierless record have names, which values reproduce the
current output? What if a translation is missing?

Can the existing ID, name and name-variant search results and exports be
reproduced from the new representation? `UnlinkedIdentifier` and `WeblinkUrl`
must not be newly exposed simply because they are available. Confirm that all
fields needed for existing output are populated.

### 5. How does a bridge hierarchy reproduce publication output?

For example, a publication currently shows a recognized university as its
organization and a department as one of its units, using the existing
organization and local unit IDs. Suppose the bridge instead represents
university -> faculty -> department, or has an identifierless node between
the university and department. Which bridge nodes correspond to that same
existing organization and unit? How can the same author affiliations and
organization/unit filters be preserved without exposing an extra level?

If the new data cannot recover the existing IDs or relationships, what data
must be supplied or corrected before rollout? Do not resolve the mismatch by
changing the API representation.

### 6. How will the switch be verified and rolled back?

For example, can the database team provide sanitized rows for the same dataset
contributor and publication unit in both representations at the same time?
Which environment has a representative SQL Server database for comparing the
current indexed/API results with results produced from the new links?

When will both representations be complete and kept in sync, who confirms
discrepancies are resolved, and what is the rollback window? If validation
fails after reindexing, can the previous application and indices be restored
while the old data is still populated? Dropping old tables is outside this plan.

Record answers and representative examples in this plan before selecting the
final mapping and cutover details.

## Implementation phases

1. **Confirm data migration rules.** Obtain schema/data examples covering both
   organization types, parent relationships, sentinel values and simultaneously
   populated old/new representations. Resolve the decisions above, identify
   affected reads, and document how existing outputs and internal error reporting
   are preserved.
2. **Prepare the model and baseline.** Review any regenerated scaffold against
   the actual schema. Capture representative current API V1 output, export
   and search results, plus shared V2 dataset output, against data populated in
   both representations. Confirm the SQL Server validation environment and
   current test baseline.
3. **Switch affected reads.** Update dataset contribution
   projection and resolution, publication lookup/hierarchy and infrastructure
   participant paths as applicable to read the new representation. Keep identity
   namespaces explicit; avoid duplicate indexing and preserve person/role
   information. Do not silently fall back to legacy organization reads in a way
   that hides missing or incorrect new data. Retain unrelated uses of the old
   tables and review direct-FK/cache consumers for regressions.
4. **Validate and deploy.** Run focused tests and a real SQL Server query check,
   then the relevant project/solution build and tests. While both representations
   are populated, compare representative indexed documents, API V1 responses,
   search filters and exports against the original baseline for equivalent data,
   and verify shared V2 dataset responses and search behavior. Confirm the
   affected reads actually use the new representation, then deploy and reindex.
   Monitor discrepancies, missing links, counts, errors and indexing duration.
   Leave old tables in place; their eventual removal is a separate task.

Phases are sequential; phase 1 is a prerequisite for implementation.
Timing and ownership are to be agreed after schema and rollout details are known.

## Focused test proposal

Keep the initial automated additions to these three focused test groups; extend
only where confirmed behavior demands it. Reuse existing test files and fixtures
where practical.

1. **Dataset contribution resolution**, a parameterized set in the existing
   projection/repository tests: recognized bridge, identifierless bridge and
   absent/sentinel bridge. Assert final
   organization ID/names, person/role preservation, no empty phantom
   organization and legacy-equivalent output. Include simultaneous old/new
   values and a distinguishing mismatch or absent legacy link to prove the new
   source is read, and a bridge-only contribution to catch the existing filter.
2. **Publication hierarchy**, a small repository/projection test covering a
   recognized main organization with a bridge-backed child corresponding to an
   existing unit, including the single-item indexing path and an absent parent.
   Compare legacy and bridge-backed main/unit and author output, including
   identifiers and inclusion, with no crash or unintended duplicates. Add
   co-publication coverage only if its contribution handling changes.
3. **Relational smoke test**, against a disposable or explicitly provisioned
   SQL Server test database with minimal representative bridge fixtures. Exercise
   the actual `ProjectTo`/repository query and post-processing for recognized
   and identifierless dataset contributions, including a parent if used;
   compare resulting public V1 output with the equivalent legacy baseline,
   while both representations are populated. Also verify the actual query uses
   the bridge rather than succeeding through legacy data. In-memory
   `AsQueryable()` tests cannot verify SQL Server translation or sentinel joins.
   Do not rely on production data or introduce a new test framework by default;
   if SQL Server is unavailable, record this as an explicit release blocker.

If infrastructure participant contributions are confirmed to migrate, add
one focused regression case for both infrastructure and service participant
paths, ideally parameterized/reusing fixtures. Add a focused V1 search/filter
regression assertion for affected organization IDs or names and verify the shared
V2 dataset path against its existing baseline; reuse existing mapping tests where
possible. Existing funding and infrastructure tests should continue to pass.

## Rollout, risks and acceptance

- Verify new data is complete and consistent with the old representation before
  switching readers. Keep both representations populated during validation and
  rollback; surface discrepancies rather than masking them with legacy fallback.
  Benchmark representative query size, cache memory and indexing duration;
  hierarchy joins must not multiply records.
- Rebuild all affected Elasticsearch indices after database and indexer changes.
  Validate counts and representative documents and filters before exposing the
  result. Index switching can remove old indices; arrange an independently
  retained snapshot or a proven rebuild path before rollout, and document how to
  restore both compatible database/indexer versions and indices if rollback is
  needed. Do not assume the old index remains available.
- **Acceptance:** for equivalent data, API V1 responses, identifiers, null/empty
  values, hierarchy, search/filter results, ordering, pagination and exports
  match the pre-migration baseline, with no lost, added or duplicated
  contributors or newly exposed fields. Affected organization reads are verified
  to use the new representation while both are populated; shared V2 dataset
  behavior and unrelated consumers remain unchanged. Absent links are handled
  without changing public behavior and reported internally as appropriate;
  focused tests, SQL Server validation, build and relevant regression tests pass;
  reindex and rollback procedures are verified. No old tables are dropped as
  part of this plan.
