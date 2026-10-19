# OpenSearch local development

The local Docker Compose stack includes a single-node OpenSearch instance and
OpenSearch Dashboards. This follows the tutorial's development setup while
keeping the service on the existing `nexus-network` network.

## Start OpenSearch

Prerequisites:

- Docker Desktop or another Docker Engine with Compose support
- At least 2GiB of memory available to Docker

From the repository root, create the local environment file if it does not
already exist:

```bash
cp .env_sample .env
```

Do not overwrite an existing `.env` file if it contains other local settings.
Edit `.env` and set `OPENSEARCH_INITIAL_ADMIN_PASSWORD` before starting the
containers.

Start only OpenSearch and Dashboards while validating the search runtime:

```bash
docker compose up -d opensearch opensearch-dashboards
```

Do not use a project name or a committed example password. Generate a strong
value locally, for example:

```bash
printf 'A!9%s' "$(openssl rand -hex 24)"
```

The password must be at least eight characters and include the character
classes required by OpenSearch.

OpenSearch uses the demo security configuration and is available at
`https://localhost:9200`. The development certificate is self-signed, so use
`-k` with curl:

```bash
curl -k -u admin:"$OPENSEARCH_INITIAL_ADMIN_PASSWORD" https://localhost:9200
curl -k -u admin:"$OPENSEARCH_INITIAL_ADMIN_PASSWORD" https://localhost:9200/_cluster/health
```

Dashboards is available at `http://localhost:5601`; sign in with the same
`admin` credentials.

## Application connection

Containers on `nexus-network` should use `https://opensearch:9200`, not
`localhost`. The API container receives this value through `OPENSEARCH_URL`,
along with `OPENSEARCH_USERNAME` and `OPENSEARCH_INITIAL_ADMIN_PASSWORD`.

The existing Nexus query endpoints remain PostgreSQL-backed. This change
provides the OpenSearch runtime required for adding an indexed search path
without exposing OpenSearch credentials to the browser or bypassing Nexus
organization and project authorization.

## Stop and reset

```bash
docker compose down
docker compose down -v  # also removes the local OpenSearch data volume
```

## Search relevance

`SearchBusiness.BuildQuery` ranks free-text search (`UserQuery`) with a
weighted `multi_match` plus a phrase bonus. Field weights and matching
thresholds are grouped as `private const` fields at the top of
`deeplynx.business/SearchBusiness.cs` (`MatchFieldsSpec`, `PhraseFieldsSpec`,
`MinimumShouldMatch`, `TieBreaker`, `PhraseSlop`, `PhraseBoost`), so tuning is
a one-line change. `name` and its stemmed `name.english` subfield are
weighted highest, followed by `original_id`, `class_name`, `tags.name`,
`description`, and `properties_text` (the flattened, analyzed copy of each
record's property values).

Results sort by `_score desc, id asc` by default whenever `UserQuery` is set;
an explicit `SortField` of `name`, `id`, or `last_updated_at` overrides this.

### Running the relevance suite

The relevance and performance tests run against a real OpenSearch container
(not the mocked client `SearchBusinessTests` uses), so they need Docker:

```bash
dotnet test --filter "FullyQualifiedName~SearchRelevance"
```

This seeds the corpus in `deeplynx.tests/Search/Relevance/corpus.json` into a
disposable Postgres + OpenSearch container pair, runs every query in
`queries.json` through the real `SearchBusiness.SearchRecords`, and asserts:

- hit@N (the expected record appears in the top N) is at least 90% across the query set
- mean reciprocal rank (MRR) is at least 0.80
- p95 OpenSearch `took` time is at most 300ms

On a hit@N or MRR failure, the test prints a per-query table of what was
expected versus what came back, which is the starting point for retuning
field weights.

### Adding queries

Add an entry to `queries.json` with the free-text query, the `expectedIds`
(the `id` values from `corpus.json`, not the database record IDs — the test
maps between them), and `topN` (how far down the results the match must
appear). Add corresponding records to `corpus.json` first if the query needs
a new distractor or target.

### Reindexing after a mapping change

This feature added `properties_text` and `.english` subfields to the mapping.
`SearchIndexManager.EnsureAliasExistsAsync` pushes new mapping fields to the
live index automatically on startup, but existing documents are not
backfilled until you call the app's `POST maintenance/search/reindex`
endpoint, which rebuilds every document (including `properties_text`) from
the current mapping.
