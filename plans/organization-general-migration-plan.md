# Organization general migration plan

Status: In Progress
2026-12-21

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
  parent, are non-nullable integers. A SQL Server check confirmed that `-1`
  marks an absent row. Each organization bridge row has exactly one real
  organization reference: either `DimOrganizationId` or
  `DimIdentifierlessOrganizationId` is `-1`, but not both. All roots use
  `ParentOrgGeneralId = -1`, and parent cycles do not exist.
- [`FactContribution`](../aspnetcore/src/DatabaseContext/Entities/FactContribution.cs)
  currently exposes all three links: recognized organization, legacy
  [`DimIdentifierlessDatum`](../aspnetcore/src/DatabaseContext/Entities/DimIdentifierlessDatum.cs),
  and the new bridge. For migrated organization reads, the new bridge is the
  target source for affected reads.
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
| Publication organizations and authors | [`PublicationProfile`](../aspnetcore/src/Repositories/Maps/PublicationProfile.cs) projects `DimOrganizationId`, including contributions from organization parts of co-publications. [`PublicationIndexRepository`](../aspnetcore/src/Repositories/PublicationIndexRepository.cs) resolves these IDs through the cache and groups units by `ParentId`; some unit paths assume a parent exists. Bridge-only links can be missed or fail. | Map bridge identities and parent paths to the existing organization, department, author affiliation and co-publication outputs. Preserve organization and unit identifiers and existing inclusion behavior. |
| Organization lookup and hierarchy | [`OrganizationCacheRepository`](../aspnetcore/src/Repositories/OrganizationCacheRepository.cs) reads recognized organizations for the indexer cache; [`OrganizationProfile`](../aspnetcore/src/Repositories/Maps/OrganizationProfile.cs) derives `ParentId` from `DimOrganizationBroader`. [`Indexer`](../aspnetcore/src/Indexer/Indexer.cs) preloads this projection into a cache keyed by recognized organization ID. | Determine whether the legacy hierarchy remains valid and whether separate bridge-keyed lookup is needed. Avoid mixing bridge IDs and dimension IDs. Check cache population and its consumers. |
| Infrastructure participants | [`InfrastructureProfile`](../aspnetcore/src/Repositories/Maps/InfrastructureProfile.cs) selects participant contributions only when `DimOrganizationId != -1`. [`InfrastructureServiceIndexRepository`](../aspnetcore/src/Repositories/InfrastructureServiceIndexRepository.cs) separately selects recognized IDs from contributions. [`InfrastructureIndexRepository`](../aspnetcore/src/Repositories/InfrastructureIndexRepository.cs) enriches organizations using the cache. | Update infrastructure and embedded infrastructure-on-service participant paths to use the bridge while preserving current inclusion and recognized PIDs. Do not newly expose identifierless participants. Leave the separate direct responsible-organization reference unchanged. |

### Conditional or downstream impact

- Funding calls and decisions use direct organization relationships rather than
  the new contribution bridge:
  [`FundingCallIndexRepository`](../aspnetcore/src/Repositories/FundingCallIndexRepository.cs),
  [`FundingCallProfile`](../aspnetcore/src/Repositories/Maps/FundingCallProfile.cs),
  [`FundingDecisionProfile`](../aspnetcore/src/Repositories/Maps/FundingDecisionProfile.cs),
  and [`FundingDecisionIndexRepository`](../aspnetcore/src/Repositories/FundingDecisionIndexRepository.cs).
  Leave these relationships unchanged. They depend on the recognized-organization
  cache and must be regression-checked if cache identity or source changes.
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

## Decisions and answers

### Missing links and roots

`FactOrganizationGeneral` has non-nullable integer references to both
`DimOrganization` and `DimIdentifierlessOrganization`, as well as a non-nullable
`ParentOrgGeneralId`. The database check confirmed `-1` marks an absent row.
Exactly one of the two organization references is real and the other is `-1`:
both cannot be real, and both cannot be `-1`. All roots use
`ParentOrgGeneralId = -1`, and parent cycles do not exist. For example:

| Bridge row | `DimOrganizationId` | `DimIdentifierlessOrganizationId` | `ParentOrgGeneralId` |
| --- | --- | --- | --- |
| `FactOrganizationGeneral.Id = 100` | `10` | `-1` | `-1` (no parent) |
| `FactOrganizationGeneral.Id = 101` | `-1` | `20` | `100` |

IDs other than `-1` are illustrative.

### Contributor consistency during transition

The bridge linked by a `FactContribution` describes the same contributor as
its old organization links during the transition. For example, when a dataset
contribution has `DimOrganizationId = 10` and `FactOrganizationGeneralId = 100`,
bridge `100` describes the same contributor as the old links.

Bridge links will be populated for every relevant dataset, publication and
infrastructure contribution before the application switches.

Database data may be assumed consistent: the new representation provides
exactly the same information as the old one, including which translations are
present or missing. Preserve existing output for missing translations; detecting
or reporting data anomalies is outside this plan.

### Recognized organization bridge contexts

Two `FactOrganizationGeneral` rows cannot reference the same `DimOrganization`
with different parents or sources. For example, rows `100` and `200` cannot both
reference `DimOrganization.Id = 10` with different parents or sources.

### Hierarchy combinations and depth

Either a parent or a child can be identifierless. There is no defined maximum
hierarchy depth: most cases are expected to have two levels, with four or five
possible in extreme cases. These estimates are not a limit to enforce.

### Publication hierarchy

For publication output, assume the existing two-level organization and
department hierarchy. The new representation does not introduce additional
levels for these publications; preserve the existing organization, unit and
author affiliation output.

### Organization logic boundaries

Keep bridge-specific queries, projections and output shaping in the repositories
that own each indexing path. Dataset contributors, publication organizations and
units, and infrastructure participants have different identity and inclusion
rules, so a general organization service or bridge resolver is not planned.
Extract a small shared helper only if implementation reveals substantial
duplicated bridge-resolution or hierarchy logic; keep EF-translatable query
logic in the owning projections. The duplicated infrastructure PID-enrichment
method may be a candidate for a narrow helper, but it is separate from bridge
resolution and is not required for this migration.

### Identifierless organization names

The new fields correspond to the legacy fields as follows:

| `DimIdentifierlessDatum` | `DimIdentifierlessOrganization` |
| --- | --- |
| `ValueFi` | `NameFi` |
| `ValueEn` | `NameEn` |
| `ValueSv` | `NameSv` |
| `ValueUnd` | `NameUnd` |

The current dataset projection maps `ValueUnd` to `NameVariants`; preserve
that API behavior using `NameUnd`.

### Recognized organization fields

A recognized bridge row references the same `DimOrganization` as before.
Only the route to that object changes; continue using the same fields and
mapping them as before.

### Other organization relationships

The current database model remains valid. Organization relationships outside
`FactContribution`, such as funding call organizations linked through
`br_organizations_fund_call_programmes`, remain unchanged; they should not be
migrated to the new organization bridge. Existing cache consumers must continue
to work.

### Transition verification

Testing is done with the local container-based system test described below,
not with live or devel data. Its deterministic fixtures encode the confirmed
database rules in this section, with both representations populated
equivalently, and replace obtaining representative live rows. The devel
environment is used for deployment and reindexing, not as the verification
baseline. Switchover timing is outside the scope of this plan.

## Decisions needed before implementation

No open items currently. Record any new questions here and move their answers
to the preceding section when resolved.

## Implementation phases
### Progress summary

- [x] **1. Confirm data migration rules.** Schema and rule confirmation is
  complete:
  - [x] Reviewed the scaffolded bridge entities and foreign-key relationships.
  - [x] Confirmed `-1` sentinel behavior for organization and parent references.
  - [x] Confirmed recognized and identifierless bridge combinations and parent
    sentinel/uniqueness rules.
  - [x] Resolved bridge consistency during transition, hierarchy combinations,
    publication depth and identifierless name-field mappings.
  - [x] Identified the affected dataset, publication and infrastructure reads,
    conditional cache/funding consumers and public API boundaries.
  - [x] Documented preservation rules for existing V1 output and shared V2
    dataset behavior.
  - [x] Representative data is supplied by synthetic system-test fixtures
    built from these rules, not by live rows (see
    [Transition verification](#transition-verification)).
- [~] **2. Prepare the model and baseline.** Partially prepared:
  - [x] Scaffolded `FactOrganizationGeneral`, `DimIdentifierlessOrganization`
    and `FactContribution.FactOrganizationGeneralId` entities are present.
  - [ ] Review a regenerated scaffold against the actual deployed schema. The
    container schema is generated from the scaffold, so it must be current.
  - [ ] Complete supported-runtime verification of the local Docker and
    Podman system-test setup. The expanded fixture passed on macOS ARM64 with
    emulated x86-64 SQL Server; native x86-64 Docker and rootless Podman remain
    unverified (see the [system-test README](../aspnetcore/test/SystemTests/README.md)).
  - [x] Seed representative synthetic fixtures and capture indexed source,
    legacy API V1/export and shared V2 dataset baselines before switching
    organization reads. The fixture also contains a bridge-only EF SQL check;
    it does not prove that production repository reads use the bridge.
- [ ] **3. Switch affected reads.** Not started. Repository searches confirm that
  dataset, publication and infrastructure paths still use legacy organization
  IDs or old identifierless data; no production repository currently consumes
  `FactOrganizationGeneral` for these reads.
- [ ] **4. Validate and deploy.** Not started.

1. **Confirm data migration rules.** Resolve the decisions above, identify
   affected reads, and document how existing outputs are preserved. These
   rules define the synthetic system-test fixtures.
2. **Prepare the model and baseline.** Review any regenerated scaffold against
   the actual schema. Complete supported-runtime verification of the container
   setup, seed fixtures populated in both representations, and capture current
   API V1 output, export and search results, plus shared V2 dataset output,
   before changing the reads.
3. **Switch affected reads.** Update dataset contribution
   projection and resolution, publication lookup/hierarchy and infrastructure
   participant paths as applicable to read the new representation. Keep identity
   namespaces explicit; avoid duplicate indexing and preserve person/role
   information. Use the new representation for affected reads. Retain unrelated
   uses of the old tables and review direct-FK/cache consumers for regressions.
4. **Validate and deploy.** Run focused tests, the container system test and
   the relevant project/solution build and tests. In the system test, compare
   indexed documents, API V1 responses, search filters and exports against the
   legacy baseline, verify shared V2 dataset responses and search behavior, and
   confirm the affected reads use the new representation. Then deploy and
   reindex in devel and production, monitoring indexing counts, errors and
   duration.
   Leave old tables in place; their eventual removal is a separate task.

Phases are sequential; phase 1 is a prerequisite for implementation.

## Local system test with Docker or Podman

Run the dataset spike using the [local system test README](../aspnetcore/test/SystemTests/README.md).

**Feasibility:** no database dump is needed. The SQL Server provider can
generate tables, indexes and foreign keys from the scaffolded
[`ApiDbContext`](../aspnetcore/src/DatabaseContext/ApiDbContext.cs). It cannot
reconstruct database behavior that is not represented in the model. Start
with `Database.EnsureCreatedAsync()` in a new disposable database; use
`Database.GenerateCreateScript()` to inspect the generated DDL if setup fails.
Add only test-owned SQL required by an exercised path (for example, inserts
for keyless tables that cannot be tracked by EF). Keep foreign keys enabled,
do not modify the scaffold, and do not treat this database as a production
schema replica.

Keep the setup in a dedicated `aspnetcore/test/SystemTests/` project, separate
from the production containers under `aspnetcore/openshift/`:

```text
aspnetcore/test/SystemTests/
├── SystemTests.csproj
├── compose/
│   ├── compose.yaml
│   └── .env.example
├── Fixtures/
├── Baselines/
└── README.md
```

Keep the project opt-in so ordinary test runs do not require a container
runtime. Do not execute it in GitHub workflows. Keep `SystemTests.csproj` out of
[`PublicApi.sln`](../aspnetcore/PublicApi.sln), because the
[.NET workflow](../.github/workflows/dotnet.yml) runs solution-wide
`dotnet test` from `aspnetcore/`; run it locally by explicit project path.
Because the solution build will not compile it, run it before merging changes
to code or fixtures it covers. Use fully qualified, pinned official SQL Server and Elasticsearch
image references directly from Compose to avoid registry resolution differences;
add a Dockerfile only if a tested image customization becomes necessary.
Ignore the project-local `compose/.env` file and supply local credentials at
runtime; commit placeholders only in `.env.example`. The README should give
one repeatable setup, run, comparison and teardown entry point. If Compose
later becomes a general local-development dependency, reconsider moving it
to `aspnetcore/compose/` rather than coupling that broader use to the test
project.

Use a single `compose.yaml` with both `docker compose` and `podman compose`.
Podman delegates Compose commands to an external provider, so document which
provider and version were verified and how to select it if multiple providers
are installed. Let the test entry point select the runtime explicitly. Use
project-scoped named volumes and loopback-only published ports; avoid
privileged containers, mounting the runtime socket, and provider-specific
flags. Use the same host-side SQL and Elasticsearch readiness checks for both
runtimes instead of relying on Compose-specific wait behavior. Document
rootless Podman and Podman Machine prerequisites, including where to check
Elasticsearch host settings when the containers run in a VM.

### Phase 2a: Prove one path before expanding

1. Add the opt-in Compose setup for SQL Server and Elasticsearch;
   run .NET on the host. Pin versions verified against the deployed SQL
   Server and the [NEST client](../aspnetcore/src/ElasticService/ElasticService.csproj)
   rather than using `latest`. Wait for a SQL query and for Elasticsearch to
   become ready, with bounded timeouts. Use a unique Compose project and
   database per run, loopback-only ports, and an untracked local SQL password
   supplied at runtime. Reject non-test targets before schema or index work.
   Verify SQL Server on the developers' CPU architecture first: official
   SQL Server Linux containers target x86-64; Apple Silicon emulation may
   be unreliable and is not supported by Microsoft. If it cannot run
   reliably, use a local or self-managed x86-64 machine for the same setup, not SQLite.
2. Seed one dataset with a small deterministic fixture: recognized and
   identifierless contributions and a no-organization case. Use fixed IDs,
   timestamps and translations, realistic dimension and relationship rows,
   and the required `-1` sentinel rows. Seed principal rows before dependents;
   for roots, insert a valid `-1` parent row before real bridge rows rather
   than building an EF navigation cycle. Where the scaffold generates an
   identity key, set explicit fixture keys with targeted
   `IDENTITY_INSERT` SQL if needed. Keep both organization representations
   equivalent and ensure the fixture passes the real repository filters.
3. Run the production [`Indexer`](../aspnetcore/src/Indexer/Indexer.cs) and
   assert that the expected alias and exact documents exist, then explicitly
   refresh the index before reading it. Keep `dataset` and `publication` in
   the applicable test index names: the indexer currently uses those names to
   select its chunked path. Keep application errors and bulk failures visible
   and fail the run on them; a successful process exit does not prove that
   indexing succeeded. Query the actual Interface over HTTP using the
   `WebApplicationFactory` pattern and test-only authentication, with the
   Elasticsearch URL and aliases scoped to the test host. Do not require
   Keycloak or change production authorization.

**Spike acceptance:** run the same fixture and assertions from a clean start
on Docker Compose and rootless Podman Compose on a supported architecture.
Both runs must produce the same expected nonempty dataset index and V1/V2
responses and tear down only their own services and data. Verify that a
missing expected document or indexing error fails the run. Document the
tested runtime and provider versions; treat any untested combination as
unverified.

### Phase 2b: Capture a reusable baseline before switching reads

- [x] Make the fixture the representative data set for the confirmed rules:
  recognized and identifierless bridge rows, each with the other reference
  set to `-1`; roots using parent `-1`; recognized and identifierless parents
  and children; at least one hierarchy deeper than two levels where an
  affected path reads parents; contributions without an organization; and
  equivalent old/new links and translations. Do not encode a maximum depth.
- [x] Extend the fixture to cover a publication organization and department,
  author affiliation, and co-publications if affected; add infrastructure
  and embedded service participants, including identifierless exclusion.
  Add a representative funding record if recognized-cache behavior changes.
  Include missing translations/name variants and an unaffected record for
  filter or paging checks where useful. Use a few intentional records, not
  bulk random data.
- [x] Capture indexed `_source` documents keyed by stable application ID, plus
  actual API V1/V2 JSON for representative reads, organization filters and
  exports. Record the legacy commit and fixture version. Compare exact ID
  sets, counts, fields and null versus missing versus empty values; preserve
  observable array and page order. Ignore only identified volatile metadata
  (such as Elasticsearch timing), not contributor or organization fields.
  Store small, reviewed synthetic expectations for ongoing regression tests;
  never regenerate the expected output from the candidate automatically.
- [x] Document one repeatable entry point for setup, comparison and teardown.
  The opt-in system test remains outside the solution and GitHub workflows;
  ordinary runs remove only their own Compose project and volumes.
- [x] Verify bridge-only fixture resolution independently with an EF query
  whose legacy organization, identifierless-data and person references are
  all `-1`; assert generated SQL references `fact_organization_general` and
  the recognized and identifierless child identities resolve as expected.
  This is fixture-level evidence only, not proof of production bridge use.
- [ ] After switching production reads, compare side-by-side runs by running
  the pre-switch commit and candidate in separate
  checkouts against the same seeded database, with isolated index aliases
  and matching API configuration for each. The indexer switches aliases and
  can delete the previous backing index, so do not reuse aliases across
  revisions. Assert that the production affected queries use the bridge;
  identical output from dual-populated data does not prove the candidate
  switched reads.

**Migration gate:** the candidate matches the synthetic legacy baseline and
proves bridge use. This is the verification gate for rollout. The fixture
assumes the confirmed data rules hold; it does not measure production query
performance or indexing throughput, which are monitored during reindexing.

## Focused test proposal

Keep the initial automated additions to these three focused test groups; extend
only where confirmed behavior demands it. Reuse existing test files and fixtures
where practical.

1. **Dataset contribution resolution**, a parameterized set in the existing
   projection/repository tests: recognized bridge, identifierless bridge and
   absent/sentinel bridge. Use `-1` for the unused organization reference in
   each real bridge row. Assert final
   organization ID/names, person/role preservation, no empty phantom
   organization and legacy-equivalent output using consistent old/new values.
   Verify that the query reads the bridge, so the existing filter is addressed.
2. **Publication hierarchy**, a small repository/projection test covering a
   recognized main organization with a bridge-backed child corresponding to an
   existing unit, including the single-item indexing path and an absent parent.
   Compare legacy and bridge-backed main/unit and author output, including
   identifiers and inclusion, with no crash or unintended duplicates. Add
   co-publication coverage only if its contribution handling changes.
3. **Relational coverage** from the local system test above. Exercise the
   actual `ProjectTo`/repository query and post-processing for recognized and
   identifierless dataset contributions, including a parent if used. Verify
   bridge use as well as output parity. In-memory
   `AsQueryable()` tests cannot verify SQL Server translation or sentinel joins.
   Do not rely on production data or introduce a new test framework by default;
   if SQL Server is unavailable, record this as an explicit release blocker.

Add one focused regression case for both infrastructure and service participant
paths, ideally parameterized/reusing fixtures. Add a focused V1 search/filter
regression assertion for affected organization IDs or names and verify the shared
V2 dataset path against its existing baseline; reuse existing mapping tests where
possible. Existing funding and infrastructure tests should continue to pass.

## Rollout, risks and acceptance

- Keep both representations populated until rollout and rollback are complete.
  Verify in the system test that hierarchy joins do not multiply records;
  monitor query size, cache memory and indexing duration during reindexing.
- Rebuild all affected Elasticsearch indices after database and indexer changes.
  Validate counts and representative documents and filters before exposing the
  result. Index switching can remove old indices; arrange an independently
  retained snapshot or a proven rebuild path before rollout, and document how to
  restore both compatible database/indexer versions and indices if rollback is
  needed. Do not assume the old index remains available.
- **Acceptance:** for equivalent data, API V1 responses, identifiers, null/empty
  values, hierarchy, search/filter results, ordering, pagination and exports
  match the pre-migration baseline, with no lost, added or duplicated
  contributors or newly exposed fields. The container system test verifies that
  affected organization reads use the new representation while both are
  populated; shared V2 dataset behavior and unrelated consumers remain
  unchanged. Focused tests, the container system test, build and relevant
  regression tests pass;
  reindex and rollback procedures are verified. No old tables are dropped as
  part of this plan.
