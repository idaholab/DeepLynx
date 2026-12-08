using deeplynx.datalayer.Models;
using deeplynx.helpers.Clients;
using deeplynx.helpers.Search;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenSearch.Net;
using Pgvector.Npgsql;
using Testcontainers.OpenSearch;
using Testcontainers.PostgreSql;

namespace deeplynx.tests.Search.Relevance;

/// <summary>
/// Stands up a real OpenSearch container (built from the same embedded mapping resource the
/// app uses) plus a Postgres container for the org/project rows the search authorization path
/// needs, in a collection separate from "Test Suite Collection" so other suites don't pay for
/// container startup here.
/// </summary>
public class OpenSearchRelevanceFixture : IAsyncLifetime
{
    private readonly OpenSearchContainer _openSearchContainer;
    private readonly PostgreSqlContainer _postgresContainer;

    public OpenSearchRelevanceFixture()
    {
        _openSearchContainer = new OpenSearchBuilder()
            .WithImage("opensearchproject/opensearch:2.19.1")
            .WithEnvironment("discovery.type", "single-node")
            .WithPassword("Relevance-Test1!")
            .Build();

        _postgresContainer = new PostgreSqlBuilder()
            .WithImage("pgvector/pgvector:pg18")
            .Build();
    }

    public OpenSearchSettings Settings { get; private set; } = null!;
    public IOpenSearchLowLevelClient Client { get; private set; } = null!;
    public DeeplynxContext Context { get; private set; } = null!;
    public string PostgresConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        try
        {
            await _openSearchContainer.StartAsync();
            await _postgresContainer.StartAsync();

            Settings = new OpenSearchSettings(
                Enabled: true,
                Url: _openSearchContainer.GetConnectionString(),
                Username: "admin",
                Password: "Relevance-Test1!",
                IndexAlias: "deeplynx-records-relevance-test",
                Replicas: 0,
                SyncBatchSize: 200,
                SyncPollMs: 2000,
                SyncMaxAttempts: 10,
                AllowInvalidCert: true,
                SearchTimeoutMs: 2000);

            Client = OpenSearchClientFactory.Create(Settings);

            var indexManager = new SearchIndexManager(Client, Settings);
            await indexManager.EnsureAliasExistsAsync();

            PostgresConnectionString = _postgresContainer.GetConnectionString();
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(PostgresConnectionString);
            dataSourceBuilder.UseVector();
            var dataSource = dataSourceBuilder.Build();

            var contextOptions = new DbContextOptionsBuilder<DeeplynxContext>()
                .UseNpgsql(dataSource, o => o.UseVector())
                .Options;
            Context = new DeeplynxContext(contextOptions);
            await Context.Database.MigrateAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (Context != null) await Context.DisposeAsync();
        await _openSearchContainer.DisposeAsync();
        await _postgresContainer.DisposeAsync();
    }
}

[CollectionDefinition("Search Relevance Collection", DisableParallelization = true)]
public class SearchRelevanceCollection : ICollectionFixture<OpenSearchRelevanceFixture>
{
}
