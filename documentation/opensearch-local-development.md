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

### Typo tolerance

Free-text search tolerates minor typos and transpositions (`Hydrualic`, `Seimens`-style swaps,
a dropped or doubled letter). `BuildFreeTextMustClause` in `SearchBusiness.cs` wraps the exact
`multi_match` as `bool.should[exact, fuzzyOnly]`, where `fuzzyOnly` is a fuzzy `multi_match`
that excludes anything the exact clause already matches. Exact matches therefore keep their
original scores, and fuzzy only adds records that would otherwise be missed, boosted below 1.
Facet aggregations use the same clause, so facet counts match the hits.

Settings live in `SearchFuzzyOptions.Default` (`deeplynx.business/SearchFuzzyOptions.cs`):
`AUTO:4,8` fuzziness, `prefix_length` 1, transpositions on, boost 0.5, fields `name`,
`description` and `class_name`. It is query-time only, so no mapping change or reindex is
needed to enable or roll it back.

Known limitations, by design:

- `original_id` and `properties_text` are not fuzzed. Serial numbers and codes such as
  `FT-4001` and `FT-4002` are one edit apart but are different records, so a typo in a
  property value (for example a manufacturer name) is not corrected.
- Terms of 3 characters or fewer are never fuzzed, and 4 to 7 character terms allow one edit.
- Tags are `keyword` fields, so a misspelled tag name does not match.

Add misspelled queries to `deeplynx.tests/Search/Relevance/misspelled-queries.json` in the same
shape as `queries.json`, plus a `category`. Categories `short-term`, `multi-edit` and
`properties-text` are reported but not asserted. Locked thresholds (2026-10-19, 30-record
corpus, 15 asserted single-edit queries): hit@N 100% and MRR 1.00 measured, asserted at 95% and
0.95. Correctly spelled queries must keep the same top-1 result and MRR with fuzzy on and off.

### Highlighting

When `UserQuery` is set, the request carries an OpenSearch `highlight` block for `name`,
`description` and `class_name`, and each result has a `Highlight` object with the matched words
wrapped in U+E000 (start) and U+E001 (end). `name` and `class_name` come back as full values.
`description` comes back as one snippet (about 200 characters) around the best match, not the
start of the text; the UI adds ellipses where the snippet is cut. A description snippet with no
match is dropped, so the card shows the plain description. These are private-use
characters, not HTML, so record text is never treated as markup; the UI splits on them and
renders `<mark>` elements in React. Typo (fuzzy) and stemmed matches are highlighted because
the block sets `require_field_match: false`. `max_analyzer_offset` caps analysis of very long
text so one large description cannot fail the search. The server strips U+E000/U+E001 from
returned field text, and drops the highlight for a field whose source contained them, so a
record cannot forge a highlight. It is query-time only, so no mapping change or reindex is
needed. Pages served by the Postgres fallback have no server highlight and the UI falls back
to its substring highlight.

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
