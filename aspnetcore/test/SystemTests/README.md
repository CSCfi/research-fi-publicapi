# Local dataset system test

This is the dataset spike from the [organization migration plan](../../../plans/organization-general-migration-plan.md). It is outside `PublicApi.sln` and CI. It uses synthetic data only: SQL Server → production Indexer → Elasticsearch → the real Interface with test-only authentication. No production configuration, database dump, or Keycloak is needed.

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

The test compares the exact document ID and `_source`, V1/V2 list responses, V1 organization ID/name filters (including a no-match filter), and V1 export JSON against checked-in synthetic expectations. V2 currently returns a summary; contributors are checked in `_source` and V1. The baselines use fixture version `system-test-v1` and the production code at legacy commit `4cce69b6cdba897b91cb8f28b0356aa1f47d3ef7`. JSON object property order is ignored; array order and missing vs. null vs. empty values are preserved. Baselines are read-only during a run. Review any intended fixture changes against the legacy revision before updating them.

## Teardown and troubleshooting

Ordinary runs remove only their own Compose project and volumes, even on assertion failure. For inspection, explicitly set `SYSTEM_TEST_KEEP_STACK=1` as well as a local SQL password you can reuse. The detailed test output shows the project name and published ports. After inspection or an interrupted run, pass the **exact** `publicapi-st-...` project name from that run to:

```sh
cd aspnetcore/test/SystemTests/compose
SYSTEM_TEST_PROJECT='publicapi-st-<run-id>' SYSTEM_TEST_SQL_PASSWORD=unused-for-teardown \
  docker compose -f compose.yaml -p 'publicapi-st-<run-id>' down --volumes
```

Replace the entire `publicapi-st-<run-id>` placeholder in both places. Use `podman compose` if that runtime started the project. The password value is only needed for interpolation on teardown; it is not used to connect to SQL Server. Use the same `-f` and `-p` with `logs sql elasticsearch` to inspect a retained stack.

## Scope and compatibility

The fixture uses the EF scaffold to create a disposable schema, not a production schema replica. SQL Server checks all fixture relationships. The one mandatory organization/data-source FK cycle needs a transactional sentinel bootstrap: that FK is re-created with `WITH CHECK` before the fixture or application can use the database. The positive publication and funding rows satisfy the production indexer's preflight; they are not indexed or asserted here.

The fixture populates equivalent legacy and bridge links, so the dataset output check is not proof of bridge use. Publication, infrastructure/service and any affected funding baselines, plus a bridge-use assertion for the switched reads, remain follow-up migration gates.

The deployed Elasticsearch series is 8.19. Compose pins 8.19.22 for repeatable test runs against that series; this does not imply the deployment uses the same patch version. The application uses NEST 7.17.5 compatibility mode. Compose also pins SQL Server 2022 CU27; the deployed SQL Server version still needs confirmation.

The dataset test passed on macOS ARM64 with Docker Engine 29.10.2, Docker Compose v5.8.1 and emulated x86-64 SQL Server. Removing the indexed fixture document failed the count assertion, and a bulk timeout failed the test even though the indexer exited with code 0. This is a feasibility result, not a supported-platform acceptance run. Native x86-64 Docker and rootless Podman/provider runs are unverified.
