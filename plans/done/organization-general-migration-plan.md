Status: Implemented
2026-12-28

# Organization general migration — summary

Updated dataset, publication and infrastructure indexing reads to use
`FactOrganizationGeneral` where organization identities now come through the
bridge. Dataset contributor resolution preserves legacy precedence, recognized
and identifierless organizations, hierarchy and role data. Publication mapping
resolves bridge organization and unit identities, and infrastructure/service
paths include bridge-backed recognized participants while retaining the
identifierless exclusion rule.

Local container verification, focused mapper/repository tests and solution
regression tests passed. The synthetic system test verifies bridge-only
resolution and generated SQL, compares exact indexed `_source` and API/export
baselines, and covers shared V2 behavior. A devel JSON export comparison also
passed after fixing dataset resolution of a recognized parent for identifierless
contributors.

**Deployment follow-up:** deployment, reindexing, production monitoring and
rollback are intentionally handled in a separate process and are not part of
this implementation plan.

**Files touched:**
- `aspnetcore/src/Repositories/Maps/ResearchDatasetProfile.cs`
- `aspnetcore/src/Repositories/ResearchDatasetIndexRepository.cs`
- `aspnetcore/src/Service.Models/ResearchDataset/ContributorHelper.cs`
- `aspnetcore/src/Repositories/Maps/PublicationProfile.cs`
- `aspnetcore/src/Repositories/PublicationIndexRepository.cs`
- `aspnetcore/src/Repositories/Maps/InfrastructureProfile.cs`
- `aspnetcore/src/Repositories/InfrastructureServiceIndexRepository.cs`
- `aspnetcore/test/Indexer.Tests/Maps/ResearchDatasetProfileTest.cs`
- `aspnetcore/test/Repository.Tests/ResearchDatasetIndexRepositoryTest.cs`
- `aspnetcore/test/Indexer.Tests/Maps/PublicationProfileTest.cs`
- `aspnetcore/test/Repository.Tests/PublicationIndexRepositoryTest.cs`
- `aspnetcore/test/Indexer.Tests/Maps/InfrastructureProfileTest.cs`
- `aspnetcore/test/SystemTests/DatasetSystemTest.cs`
- `aspnetcore/test/SystemTests/Fixtures/DatasetFixture.cs`
- `aspnetcore/test/SystemTests/Baselines/dataset-source.json`
- `aspnetcore/test/SystemTests/Baselines/dataset-v1.json`
- `aspnetcore/test/SystemTests/README.md`
