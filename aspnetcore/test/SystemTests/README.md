# Local system test

This is the opt-in synthetic baseline test from the [organization migration plan](../../../plans/organization-general-migration-plan.md). It is outside `PublicApi.sln` and CI. It uses synthetic data only: SQL Server → production Indexer → Elasticsearch → the real Interface with test-only authentication. No production configuration, database dump, or Keycloak is needed.

## Run and compare

Install the .NET 10 SDK and start a local Docker Engine or rootless Podman with a Compose provider. Run from the repository root:

```sh
SYSTEM_TEST_RUNTIME=docker dotnet test aspnetcore/test/SystemTests/SystemTests.csproj --logger "console;verbosity=detailed"
# Or:
SYSTEM_TEST_RUNTIME=podman dotnet test aspnetcore/test/SystemTests/SystemTests.csproj --logger "console;verbosity=detailed"
```

In PowerShell, set `$env:SYSTEM_TEST_RUNTIME = 'docker'` (or `'podman'`) before `dotnet test`. Without that setting, direct project runs skip the system test. Set it per run; there is no need to change your application environment.

Use an x86-64 Linux container host or VM for supported SQL Server execution. Apple Silicon emulation may not work and is not supported by Microsoft; if it fails, run the **whole command**, including .NET, on a local or self-managed x86-64 machine. Do not substitute SQLite. Allow at least 2 GB for SQL Server and additional memory for Elasticsearch and .NET. Allow several GB of free disk space in the container VM. The test cluster uses smaller absolute free-space watermarks suited to its tiny index. If Elasticsearch reports `vm.max_map_count` is too low, check it on the **Linux container host** (inside the VM for Docker Desktop or Podman Machine), not on macOS or Windows.

For Podman, use rootless Podman on Linux or start a Podman Machine on macOS/Windows. Install a Compose provider and check `podman compose version`. If several providers are installed, select one explicitly, e.g. `PODMAN_COMPOSE_PROVIDER=podman-compose` or `PODMAN_COMPOSE_PROVIDER=docker-compose`. The setup uses the same Compose file and host-side readiness probes with either provider; it does not rely on provider-specific wait flags.

The test generates a disposable SQL password for each run. To supply one instead, set `SYSTEM_TEST_SQL_PASSWORD` or copy [`.env.example`](compose/.env.example) to `compose/.env` and replace the placeholder with a plain, unquoted value. Never use a real database password. A fresh Compose project gets its own database, Elasticsearch alias, named volumes and dynamic loopback ports. SQL and Elasticsearch must report the project's identity before the runner does any schema or index work.

The test compares stable application IDs and exact `_source` for datasets, publications, infrastructures and services; API V1 list responses and exports for datasets, publications and infrastructures; and the service V1 response. It also checks dataset V1/V2 responses, dataset organization ID/name filters (including a recognized parent of an identifierless contributor and a no-match filter), publication organization/unit filters (including a no-match filter), and an infrastructure acronym filter. Infrastructure and service source baselines use `ExportSortId` as their stable application key because Elasticsearch assigns their internal document IDs. V2 currently returns a summary; dataset contributors are checked in `_source` and V1. The baselines use fixture version `system-test-v3` and the production code at legacy commit `4cce69b6cdba897b91cb8f28b0356aa1f47d3ef7`. To regenerate them, run this test project in a temporary worktree whose `aspnetcore/src` is checked out from that commit, with `AssertBaseline` and `AssertIndexSourceBaselineAsync` temporarily writing actual output instead of comparing, and stop before the bridge-only probes. Never commit that capture patch or capture from the candidate code. Use a worktree path without symlinks (on macOS, not `/tmp`), or project references may fail to resolve. JSON object property order is ignored; array order and missing vs. null vs. empty values are preserved. Baselines are read-only during a run. Review any intended fixture changes against the legacy revision before updating them.

## Teardown and troubleshooting

Ordinary runs remove only their own Compose project and volumes, even on assertion failure. For inspection, explicitly set `SYSTEM_TEST_KEEP_STACK=1` as well as a local SQL password you can reuse. The detailed test output shows the project name and published ports. After inspection or an interrupted run, pass the **exact** `publicapi-st-...` project name from that run to:

```sh
cd aspnetcore/test/SystemTests/compose
SYSTEM_TEST_PROJECT='publicapi-st-<run-id>' SYSTEM_TEST_SQL_PASSWORD=unused-for-teardown \
  docker compose -f compose.yaml -p 'publicapi-st-<run-id>' down --volumes
```

Replace the entire `publicapi-st-<run-id>` placeholder in both places. Use `podman compose` if that runtime started the project. The password value is only needed for interpolation on teardown; it is not used to connect to SQL Server. Use the same `-f` and `-p` with `logs sql elasticsearch` to inspect a retained stack.

## Scope and compatibility

The fixture uses the EF scaffold to create a disposable schema, not a production schema replica. SQL Server checks all fixture relationships. The one mandatory organization/data-source FK cycle needs a transactional sentinel bootstrap: that FK is re-created with `WITH CHECK` before the fixture or application can use the database. Positive publication rows are indexed and asserted; positive funding rows only satisfy the production indexer's preflight.

The expanded fixture covers recognized and identifierless bridge rows, a mixed three-level parent chain, publication organization/unit and author affiliations, a co-publication, and infrastructure/service participants. After all index and API baseline checks, it seeds isolated probe rows and invokes the real dataset, publication, infrastructure and service repositories, including their in-memory processing. Before indexing and again after the probes, it asserts that legacy organization references and bridge rows describe the same organizations and recognized parents, as migrated data does; a fixture where they disagree can hide a lost parent. It checks bridge-only output, identifierless participant exclusion and captures the SQL executed by each affected repository to verify bridge use. The separate EF query also verifies fixture-level bridge resolution and SQL Server translation. Probe rows are added after baseline comparisons so they cannot affect the legacy indexed/API baselines.

The deployed Elasticsearch series is 8.19. Compose pins 8.19.22 for repeatable test runs against that series; this does not imply the deployment uses the same patch version. The application uses NEST 7.17.5 compatibility mode. Compose also pins SQL Server 2022 CU27; the deployed SQL Server version still needs confirmation.

The expanded test passed on macOS ARM64 with Docker Engine 29.10.2, Docker Compose v5.8.1 and emulated x86-64 SQL Server. Earlier negative checks confirmed that removing the indexed fixture document fails the count assertion and a bulk timeout fails the test even when the indexer exits with code 0. This satisfies the local environment check but does not establish Microsoft support for emulation. Native x86-64 Docker and Podman remain unverified and are not required for this gate.
