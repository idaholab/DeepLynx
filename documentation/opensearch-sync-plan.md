# Plan: OpenSearch sync for DeepLynx records

## Goal

Keep an OpenSearch index of `deeplynx.records` in sync with PostgreSQL, near real time. Expose a search endpoint in the C# API that enforces the same project and sensitivity-label authorization the API already applies.

## Decisions already made

These are settled. Do not revisit them without flagging the reason first.

1. **Transactional outbox, written by Postgres triggers.** No EF interceptor and no dual writes.
   - `records` uses identity-always keys, so new IDs are unknown at `SavingChanges` time.
   - DB-side cascades and `SET NULL`s (for example, class deletion nulling `records.class_id`) are invisible to EF's `ChangeTracker`.
   - The `record_tags` and `record_labels` skip-navigation join entities are awkward to detect in an interceptor.
2. **No UUID column on records.** The trigger approach makes one unnecessary.
3. **Documents are built from current DB state, never from change payloads.** The source is a new dedicated view, `deeplynx.search_records`. Do not modify or depend on `query_records`; it serves the existing query API and must be able to change independently.
4. **Delete-vs-upsert is decided by existence.** If the record ID still exists in `deeplynx.records`, upsert it from the view. Otherwise, delete it from the index. The outbox `op` column is informational only.
   - This makes cascaded join-row deletes for an already-deleted record harmless.
   - It prevents a record from being deleted from the index just because it is missing from a view join.
5. **External versioning uses the outbox ID.** The version is the max outbox `id` collapsed per record. `xmin` is not used because it wraps.
   - This is only correct with a single active worker, enforced by a transaction-scoped advisory lock.
   - Every API instance may host the worker. Only the lock holder processes a batch.
6. **Index access goes through an alias.** Queries and writes target the alias `deeplynx-records`. Physical indexes are named `deeplynx-records-{yyyyMMddHHmmss}`. A full rebuild creates a new index and swaps the alias atomically.
7. **`properties` (user JSONB) is mapped as `flat_object`.** This avoids mapping explosion and type conflicts across records. It requires OpenSearch 2.7 or later.
8. **Clients never query OpenSearch directly.** All search goes through the API, which injects the authorization filters.

## Phase 0: Findings

Discovery is complete. Findings below; anything that changes the plan is called out inline.

- **Projects:** all target net10.0. API is `deeplynx.api`. Business logic is `deeplynx.business` (interfaces in `deeplynx.interfaces`). EF is `deeplynx.datalayer`. Tests are the single project `deeplynx.tests`.
- **Migrations:** live in `deeplynx.datalayer/Migrations/`, named `yyyyMMddHHmmss_Name.cs`. Raw SQL via `migrationBuilder.Sql(...)` is the norm for triggers and views, e.g. `20250911212120_DatabaseTriggers.cs` and `20260902214652_TagsCollectionsTrigger.cs`. Hand-written migrations without a `.Designer.cs` exist (`20260715221000_AllowUnlimitedRecordNames.cs`), which also rebuilds `query_records` via `DROP VIEW`/`CREATE VIEW`.
- **Postgres:** version 18 everywhere (`pgvector/pgvector:0.8.3-pg18` locally; `pgvector/pgvector:pg18` in Testcontainers). Statement-level triggers with transition tables are supported.
- **OpenSearch:** 2.19.1 is already in `docker-compose.yaml` (meets the 2.7+ requirement for `flat_object`), with `OPENSEARCH_URL`, `OPENSEARCH_USERNAME`, and `OPENSEARCH_INITIAL_ADMIN_PASSWORD` already wired to the `server` service. See also `.env_sample`, `kubernetes/opensearch/`, and `documentation/opensearch-local-development.md`. No C# client exists yet.
- **Schema:**
  - `project_id`, `data_source_id`, and `organization_id` on `records` are NOT NULL. `class_id` and `object_storage_id` are nullable. The left joins in `search_records` are therefore behavior-neutral.
  - FK behavior: `class_id` is SET NULL; `project_id`, `data_source_id`, and `organization_id` are CASCADE; `object_storage_id` is NO ACTION (deleting a referenced object storage is blocked by the DB, so no extra fan-out is needed for it beyond renames).
  - Every FK on `record_tags(record_id, tag_id)` and `record_labels(record_id, label_id)` is CASCADE. The label join column is `label_id` (not `sensitivity_label_id`), matching Phase 1d's SQL.
  - `records` already has `update_last_updated_at_records` (BEFORE UPDATE, overwrites `last_updated_at` with `CURRENT_TIMESTAMP` on every update) and `historical_records_trigger`. The join tables have `historical_records_*` triggers. **New triggers must use a `search_` name prefix to avoid collisions.**
  - `last_updated_at` is `timestamp without time zone`. Confirm the DB session timezone is UTC as a Phase 1 check, and serialize the value with a `Z` suffix in the document.
- **Archiving:**
  - `is_archived` is a plain flag set via stored procedures (no `archived_at`).
  - `archive_project` cascades as UPDATEs on `records`, which the new triggers catch.
  - Archiving a class or data source does **not** touch `records`. **Decision: accept this** — search uses only `records.is_archived`, matching the behavior of the existing record/query APIs. No class/data-source archive fan-out is needed.
- **Hosting/config:**
  - No `BackgroundService`, `IOptions`, or `IDbContextFactory` exists yet; the sync worker is the first. DbContext is registered Transient over an `NpgsqlDataSource` (`Program.cs:196-214`).
  - Config is read from env vars via DotNetEnv, not bound options. Feature flags follow `ENABLE_X == "true"` (`Program.cs:360`). Required secrets are validated at `Program.cs:107-117`.
  - Logging is Serilog only; there is no metrics library, so sync metrics are structured log properties, not a `Meter`.
  - `UserContextStorage` (static `AsyncLocal`s) must not be touched by the worker — it has no request context.
- **API:** Asp.Versioning, URL-segment routing, prefix `api/v{version}`, controllers in `Controllers/V2/`. Admin access uses custom `[SysAdmin]`/`[OrgAdmin]`/`[ProjectAdmin]` attributes (`AuthMiddleware.cs:27-91`), not ASP.NET policies. `MaintenanceController` (V2) is already sysadmin-only — the natural home for the reindex endpoint.
- **Tests:** xUnit, Moq, FluentAssertions, Testcontainers 4.14. `IntegrationTestBase.cs` runs everything in one `"Test Suite Collection"` with no Docker `[Trait]`. There's no OpenSearch Testcontainers module — use a generic `ContainerBuilder` in a separate collection so the shared suite doesn't pay for OpenSearch startup.
- **Out-of-scope security gap, flagged not fixed:** `GET /query/multiproject` does not verify project membership — `UserContextMiddleware.cs:220-238` only reads `projectId`/`projectIds`, and `QueryBusiness.cs:743-783` filters by labels only, not membership. The new search endpoint does its own membership check and does not rely on that code path. Track the existing gap as a separate ticket.

### Authorization semantics (binding for Phase 6)

**Project access.** Granted through `ProjectRolePermissionService.cs:52-69`: direct or group membership with a role granting `record`/`read`; archived roles/permissions are excluded. There is no public-project concept.

**Admin bypass.** Sysadmins (`users.is_sys_admin`) and org admins skip the label filter entirely. A project admin skips it only when they are admin on **all** projects in the request's scope (`AdminService.cs:133-148`) — partial admin does not bypass.

**Label rule.** A record is visible if it has no labels, or if **all** of its labels are in the authorized set — not "any" (`RecordQueryExtentions.cs:11-13`, `RecordBusiness.cs:70-90`):
```sql
NOT EXISTS (SELECT 1 FROM record_labels rl WHERE rl.record_id = r.id)
OR NOT EXISTS (SELECT 1 FROM record_labels rl2 WHERE rl2.record_id = r.id
               AND rl2.label_id != ALL(@authorized_label_ids))
```
The authorized set is the **union** across the projects in scope of labels the user can `read record` on, via user or group grant (`SensitivityLabelService.cs:67-94`). A label is in scope if it belongs to the org with `project_id IS NULL`, or to one of the projects in scope. **Decision: reproduce this union behavior exactly** for multi-project search, rather than per-project checks.

**URI.** `records.uri` is only exposed when the user holds `download file` grants for all of a record's labels (`ExposeURIHelper.cs:17-21`). **Decision: do not index or return `uri` from search at all.** Callers fetch the full record through the existing endpoints, which already apply this rule.

## Phase 1: Database migration

Write one EF migration that applies all of the SQL below through `migrationBuilder.Sql(...)`. `Down()` must drop everything in reverse order.

### 1a. Outbox table

```sql
CREATE TABLE deeplynx.search_outbox (
  id          bigserial   PRIMARY KEY,
  entity_type text        NOT NULL,   -- 'record' or a fan-out source: 'class','tag','sensitivity_label','data_source','object_storage','project'
  entity_id   bigint      NOT NULL,
  op          char(1)     NOT NULL,   -- 'U' or 'D' (informational; see decision 4)
  created_at  timestamptz NOT NULL DEFAULT now(),
  attempts    int         NOT NULL DEFAULT 0,
  last_error  text
);
```

Do not map this table to an EF entity in `DeeplynxContext`, unless the existing conventions require it. The worker accesses it with raw SQL.

### 1b. Statement-level trigger for records and the join tables

Statement-level triggers with transition tables give bulk imports one outbox insert per statement, not one per row.

```sql
CREATE FUNCTION deeplynx.enqueue_search_stmt() RETURNS trigger AS $$
DECLARE
  id_col text := TG_ARGV[0];
  etype  text := TG_ARGV[1];
  op     char(1) := CASE WHEN TG_OP = 'DELETE' AND etype = 'record' AND id_col = 'id'
                         THEN 'D' ELSE 'U' END;
BEGIN
  IF TG_OP IN ('INSERT', 'UPDATE') THEN
    EXECUTE format(
      'INSERT INTO deeplynx.search_outbox (entity_type, entity_id, op)
       SELECT DISTINCT $1, (%I)::bigint, $2 FROM new_rows', id_col)
    USING etype, op;
  ELSE
    EXECUTE format(
      'INSERT INTO deeplynx.search_outbox (entity_type, entity_id, op)
       SELECT DISTINCT $1, (%I)::bigint, $2 FROM old_rows', id_col)
    USING etype, op;
  END IF;
  RETURN NULL;
END $$ LANGUAGE plpgsql;
```

Transition tables require one trigger per event. Create the following, with the arguments shown:

| Table | Events | Args |
|---|---|---|
| `deeplynx.records` | INSERT, UPDATE, DELETE | `('id', 'record')` |
| `deeplynx.record_tags` | INSERT, UPDATE, DELETE | `('record_id', 'record')` |
| `deeplynx.record_labels` | INSERT, UPDATE, DELETE | `('record_id', 'record')` |

Each trigger follows this pattern:

```sql
CREATE TRIGGER search_records_ins AFTER INSERT ON deeplynx.records
  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('id', 'record');
-- UPDATE: REFERENCING NEW TABLE AS new_rows
-- DELETE: REFERENCING OLD TABLE AS old_rows
```

All new trigger names use a `search_` prefix (e.g. `search_records_ins`, `search_classes_rename`) because `records` and the join tables already carry `update_last_updated_at_records`, `historical_records_trigger`, and `historical_records_*` triggers — names must not collide with those.

### 1c. Row-level rename fan-out triggers

PostgreSQL does not allow transition tables on triggers with a column list (`UPDATE OF name`). Renames are rare, so row-level triggers are fine here.

```sql
CREATE FUNCTION deeplynx.enqueue_search_rename() RETURNS trigger AS $$
BEGIN
  INSERT INTO deeplynx.search_outbox (entity_type, entity_id, op)
  VALUES (TG_ARGV[0], NEW.id, 'U');
  RETURN NULL;
END $$ LANGUAGE plpgsql;

CREATE TRIGGER search_classes_rename
  AFTER UPDATE OF name ON deeplynx.classes
  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
  EXECUTE FUNCTION deeplynx.enqueue_search_rename('class');
```

Repeat for `tags` ('tag'), `sensitivity_labels` ('sensitivity_label'), `data_sources` ('data_source'), `object_storages` ('object_storage'), and `projects` ('project').

The source tables don't need delete triggers. Their effect on records arrives as `SET NULL` updates on `records`, or as join-row deletes, and the statement triggers above already catch both.

### 1d. Search document view

```sql
CREATE VIEW deeplynx.search_records AS
SELECT r.id, r.properties, r.original_id, r.name, r.description,
       r.class_id, c.name AS class_name,
       r.data_source_id, d.name AS data_source_name,
       r.object_storage_id, o.name AS object_storage_name,
       r.project_id, p.name AS project_name,
       r.organization_id, r.file_type, r.file_size,
       COALESCE(tg.tags, '[]'::jsonb)   AS tags,
       COALESCE(lb.label_ids, '{}')     AS label_ids,
       COALESCE(cardinality(lb.label_ids), 0) AS label_count,
       COALESCE(lb.labels, '[]'::jsonb) AS labels,
       r.last_updated_at AT TIME ZONE 'UTC' AS last_updated_at,
       r.last_updated_by, r.is_archived
FROM deeplynx.records r
LEFT JOIN deeplynx.classes c         ON c.id = r.class_id
LEFT JOIN deeplynx.object_storages o ON o.id = r.object_storage_id
LEFT JOIN deeplynx.data_sources d    ON d.id = r.data_source_id
LEFT JOIN deeplynx.projects p        ON p.id = r.project_id
LEFT JOIN LATERAL (
  SELECT jsonb_agg(jsonb_build_object('id', t.id, 'name', t.name) ORDER BY t.id) AS tags
  FROM deeplynx.record_tags rt
  JOIN deeplynx.tags t ON t.id = rt.tag_id
  WHERE rt.record_id = r.id
) tg ON true
LEFT JOIN LATERAL (
  SELECT array_agg(sl.id ORDER BY sl.id) AS label_ids,
         jsonb_agg(jsonb_build_object('id', sl.id, 'name', sl.name) ORDER BY sl.id) AS labels
  FROM deeplynx.record_labels rl
  JOIN deeplynx.sensitivity_labels sl ON sl.id = rl.label_id
  WHERE rl.record_id = r.id
) lb ON true;
```

- The lateral subqueries avoid the tags × labels row multiplication that `query_records` has.
- The left joins keep every record in the view, even when a name lookup fails.
- Verify with `EXPLAIN` that `WHERE id = ANY(@ids)` uses `records_pkey`.
- `uri` is intentionally excluded (see Authorization semantics above). `label_count` drives the Phase 6 label filter.
- `last_updated_at AT TIME ZONE 'UTC'` assumes the DB session timezone is UTC; confirm this as a Phase 1 check so it agrees with the app's `DateTime.UtcNow`.

## Phase 2: OpenSearch infrastructure

- Add the `OpenSearch.Client` package, which includes the low-level `OpenSearch.Net`. Register a singleton client built from env vars (this codebase has no `IOptions` binding — see Phase 0), read the same way `ConnectionStringsProvider.cs` reads DB config:
  - `ENABLE_SEARCH_SYNC`
  - `OPENSEARCH_URL`, `OPENSEARCH_USERNAME`, `OPENSEARCH_PASSWORD`
  - `OPENSEARCH_INDEX_ALIAS` (default `deeplynx-records`)
  - `OPENSEARCH_REPLICAS`, `SEARCH_SYNC_BATCH_SIZE`, `SEARCH_SYNC_POLL_MS`, `SEARCH_SYNC_MAX_ATTEMPTS`
  - `OPENSEARCH_ALLOW_INVALID_CERT` (local dev only)
  - Wrap these in one small settings record built once in `Program.cs`, rather than scattering `GetEnvironmentVariable` calls through the sync code.
  - When `ENABLE_SEARCH_SYNC=true`, add the OpenSearch URL and credentials to the required-secrets check at `Program.cs:107-117`.
  - Add the new variables to `.env_sample` and the `server` service in `docker-compose.yaml`. The compose file already sets `OPENSEARCH_INITIAL_ADMIN_PASSWORD` for the OpenSearch container itself — map `OPENSEARCH_PASSWORD` to the same value for the app side rather than introducing a second secret.
- Configuration requirements, given FISMA:
  - Require TLS.
  - Never commit credentials. Use the existing secret and config mechanism.
  - Do not disable certificate validation outside of explicit local-dev config.
- Create indexes using the **low-level client with a raw JSON body**, because the high-level mapping API may not support `flat_object`. Keep the mapping as an embedded JSON resource so it is versioned with the code.
- At startup (or through the reindex command), ensure the alias exists. If it doesn't, create the first physical index and point the alias at it. This must be idempotent and safe when several instances start at once: handle "already exists" errors as success.

### Mapping

```json
{
  "settings": { "number_of_shards": 1, "number_of_replicas": 1 },
  "mappings": {
    "dynamic": "strict",
    "properties": {
      "id":                  { "type": "long" },
      "original_id":         { "type": "keyword" },
      "name":                { "type": "text", "fields": { "keyword": { "type": "keyword", "ignore_above": 512 } } },
      "description":         { "type": "text" },
      "properties":          { "type": "flat_object" },
      "class_id":            { "type": "long" },
      "class_name":          { "type": "text", "fields": { "keyword": { "type": "keyword", "ignore_above": 512 } } },
      "data_source_id":      { "type": "long" },
      "data_source_name":    { "type": "text", "fields": { "keyword": { "type": "keyword", "ignore_above": 512 } } },
      "object_storage_id":   { "type": "long" },
      "object_storage_name": { "type": "keyword" },
      "project_id":          { "type": "long" },
      "project_name":        { "type": "text", "fields": { "keyword": { "type": "keyword", "ignore_above": 512 } } },
      "organization_id":     { "type": "long" },
      "file_type":           { "type": "keyword" },
      "file_size":           { "type": "long" },
      "tags":                { "properties": { "id": { "type": "long" }, "name": { "type": "keyword" } } },
      "label_ids":           { "type": "long" },
      "label_count":         { "type": "integer" },
      "labels":              { "properties": { "id": { "type": "long" }, "name": { "type": "keyword" } } },
      "last_updated_at":     { "type": "date" },
      "last_updated_by":     { "type": "long" },
      "is_archived":         { "type": "boolean" }
    }
  }
}
```

- Use `"dynamic": "strict"` so that a document shape drifting away from the mapping fails loudly instead of silently adding fields.
- Adjust the shard and replica counts for the target cluster. Single-node dev needs `number_of_replicas: 0`; drive this from `OPENSEARCH_REPLICAS` per environment.
- `uri` is excluded — see Authorization semantics in Phase 0. `label_count` is required by the Phase 6 label filter.

## Phase 3: Document mapping

- Add a `SearchRecordDocument` class that mirrors the view columns (no `uri`; includes `label_count`), with snake_case JSON names matching the mapping.
- Write a reader that runs `SELECT * FROM deeplynx.search_records WHERE id = ANY(@ids)`. Use Npgsql directly or keyless EF `FromSql`, following existing conventions (e.g. `FromSqlRaw` usage in `QueryBusiness.cs`, `RecordBusiness.cs:205`).
- Pass `properties` through as raw JSON (`JsonElement` or equivalent). Do not round-trip it through dictionaries that lose numeric precision.

## Phase 4: Outbox worker (`SearchSyncWorker : BackgroundService`)

This is the first `BackgroundService`/`IHostedService` in the codebase (see Phase 0 findings). Register it in `Program.cs` only when `ENABLE_SEARCH_SYNC=true`, following the existing `ENABLE_X` flag pattern (`Program.cs:360`). Resolve work through `IServiceScopeFactory` per iteration (the only existing scope-factory usages today are in middleware, not a worker). Get the connection from the registered `NpgsqlDataSource` (`Program.cs:196-214`) rather than the EF `DbContext`, since every step below is raw SQL — do not touch `UserContextStorage`, which has no meaning outside a request.

Each loop iteration:

1. Create a scope and open a connection, then begin a transaction.
2. Run `SELECT pg_try_advisory_xact_lock(hashtext('deeplynx.search_outbox'))`. If it returns false, commit, wait for the poll interval, and continue to the next iteration.
3. **Expand fan-out rows.** Claim up to N non-`record` rows with `FOR UPDATE SKIP LOCKED`. For each one, insert `('record', r.id, 'U')` rows for every affected record, using an `INSERT ... SELECT` keyed on the right FK column (or the join table for tags and labels). Then delete the fan-out row.
   - This keeps a rename inside the user's transaction cheap, and lets the normal path below index the affected records.
4. **Claim record rows.**

   ```sql
   SELECT id, entity_id, attempts FROM deeplynx.search_outbox
   WHERE entity_type = 'record' AND attempts < @maxAttempts
   ORDER BY id LIMIT @batchSize FOR UPDATE SKIP LOCKED
   ```

5. **Collapse** by `entity_id`, keeping `version = max(outbox id)` for each record.
6. **Load** the current documents from `search_records` for the collapsed IDs.
   - IDs that are not returned and do not exist in `records` (confirm with one `SELECT id FROM records WHERE id = ANY(...)`) become deletes.
   - IDs that exist in `records` but are missing from the view would indicate a view bug. Log them as an error, and do not delete them.
7. **Send one `_bulk` request** with `index` and `delete` operations. Use `_id = record id`, `version = collapsed version`, and `version_type = external`, targeting the alias.
8. **Inspect the per-item results.** The overall HTTP status is not sufficient: a bulk call can return 200 while individual items fail.
   - Success, or a 409 `version_conflict_engine_exception` (a newer version is already indexed): delete every outbox row for that record from this batch.
   - A delete returning 404: treat it as success.
   - Any other failure: increment `attempts` and set `last_error` on those rows.
9. Commit. If the batch was full, loop immediately. Otherwise, wait for the poll interval.

Requirements:

- If the OpenSearch call throws (network error or timeout), roll back the transaction so the rows are untouched, back off exponentially with a cap, and log the error. Keep the bulk request timeout well below any DB statement or transaction timeouts.
- Honor the `CancellationToken` throughout, so shutdown never leaves a transaction half-finished.
- Rows that reach `maxAttempts` stay in the table as a dead letter. There is no metrics library in this codebase (Serilog only) — log the outbox depth, the oldest pending `created_at` (sync lag), and the dead-letter count as structured log properties on a fixed interval, rather than integrating a `Meter`.
- Make enabling the worker a config flag (`ENABLE_SEARCH_SYNC`), so environments without OpenSearch still run.

## Phase 5: Full reindex

There is no CLI/admin-console project in this codebase (see Phase 0) — admin tasks are sysadmin HTTP endpoints. Add this as a sysadmin-only endpoint on the existing `Controllers/V2/MaintenanceController.cs` (already `[SysAdmin]`-gated):
- `POST maintenance/search/reindex` — starts a rebuild.
- `DELETE maintenance/search/indexes/{name}` — removes an old physical index, as a separate explicit operation (see step 6 below).

Run the reindex fire-and-forget behind an in-memory guard so only one reindex runs per instance; the advisory lock below prevents concurrent reindexes across instances. Honor the request's `CancellationToken` for a clean early stop, but let the rebuild continue past request completion once started.

1. Snapshot `v0 = COALESCE(max(id), 0)` from `search_outbox`.
2. Create a new physical index from the mapping resource. Set `refresh_interval: -1` and `number_of_replicas: 0` during the load.
3. Page through `search_records` with keyset pagination on `id` (`WHERE id > @last ORDER BY id LIMIT @page`). Bulk-index each page with `version = v0`, `version_type = external`.
4. Restore the refresh and replica settings, then refresh the index.
5. Atomically swap the alias using `_aliases` with remove and add actions in a single request.
6. Keep the previous physical index for rollback. Deleting it is a separate, explicit operation.

While a rebuild is running, the live worker keeps writing to the old index through the alias. After the swap, any outbox rows newer than `v0` win on the new index because their version is higher. Make sure the worker is not paused during the swap, or else replay is still safe because of external versioning. Document which behavior was chosen.

## Phase 6: Search endpoint

- Add `Controllers/V2/SearchController.cs` at route `organizations/{organizationId}/search/records`, with a new `ISearchBusiness`/`SearchBusiness` pair in `deeplynx.interfaces`/`deeplynx.business`, following the existing folder-per-version layout.
- The request supports free text (over `name`, `description`, `class_name`, `properties`), filters (project, class, data source, tags, file type, archived), paging, and sort.
- **Project scope**, computed server-side, never trusted from the request:
  - The request may carry optional `projectIds`.
  - The server computes the accessible set: all org projects for sysadmins/org admins, otherwise the projects where the user has `record`/`read` via `ProjectRolePermissionService.cs:52-69`.
  - It intersects the requested IDs with that set. No request IDs means the full accessible set is used.
  - An empty intersection returns an empty result — it never falls back to org-wide results.
- **Authorization filters are mandatory and server-side**, added as `bool.filter` clauses that the caller cannot override:
  - `term organization_id`, `terms project_id` (the computed scope above).
  - **Label access reproduces the existing all-or-nothing rule exactly** (see Phase 0 Authorization semantics): a record is visible only if it has no labels, or every one of its labels is in the authorized union across the scoped projects. Admin bypass applies per the same rule as the existing code (sysadmin/org admin always; project admin only if admin on every project in scope). Expressed in OpenSearch as a `bool.should` of `term label_count: 0` and `terms_set label_ids` with `terms` set to the authorized union and `minimum_should_match_field: label_count`, `minimum_should_match: 1`.
  - Exclude `is_archived = true` by default, unless the caller explicitly asks for archived records (`includeArchived=true`, permitted for any reader — matches `RecordController`'s existing behavior, not an extra permission).
- **Response:** IDs and display fields only — no `uri` (never indexed) and no raw `properties`. Callers fetch full records through existing endpoints when needed, so `ExposeURIHelper` and the rest of the existing authorization still apply there.
- **Free text:** `multi_match` over `name`, `description`, `class_name`, plus a `match` on the `properties` flat_object root field.
- **Paging cap:** `from + size` capped at 10k; use `search_after` for deep paging.

## Phase 7: Tests

- **Unit tests:** collapse logic, bulk-response parsing (success, 409, 404, other errors), the existence-based delete decision, and authorization filter construction, including:
  - A record with no labels (visible).
  - A record whose labels are a subset of the authorized set (visible).
  - A record whose labels are only partly authorized (hidden — this is the case a naive "any" implementation gets wrong).
  - Sysadmin/org admin bypass.
  - A project admin who is admin on only some of the projects in scope (must **not** bypass).
  - The union-across-projects behavior for multi-project requests.
- **Integration tests.** This codebase has no Docker `[Trait]` separation (see Phase 0) — put OpenSearch tests in their own xUnit collection with their own fixture that starts OpenSearch 2.19.1 via a generic `ContainerBuilder` (no official Testcontainers OpenSearch module exists) with security disabled, separate from the existing `"Test Suite Collection"` in `IntegrationTestBase.cs` so the shared Postgres-only suite doesn't pay OpenSearch startup cost. Reuse `IntegrationTestBase.cs`'s Postgres setup pattern.
  - Create, update, and delete a record, and check that the index reflects each change.
  - Add and remove tags and labels, and check that the document updates.
  - Rename a class or tag, and check that every affected document updates.
  - Delete a class (`SET NULL`), and check that the documents are updated, not removed.
  - Bulk-insert many records, and check that one outbox row is created per record (with no duplicates per statement) and that all of them get indexed.
  - Out-of-order and duplicate processing does not overwrite newer state.
  - Run two worker instances, and check that only one processes a given batch.
  - Run a full reindex while writes continue, then swap the alias, and check that no updates are lost.
  - **Security:** a user without a label grant cannot retrieve a labeled record, and a user outside a project gets no results from that project.
- The migration applies, and `Down()` reverts it cleanly.

## Constraints for implementation

- Follow existing architecture, naming, DI, and package versions. Prefer targeted edits over rewriting files.
- No placeholders or TODOs. Every phase is implemented in full.
- Do not change `query_records` or the existing query API behavior.
- Flag any security concern, or any contradiction with Phase 0 findings, before working around it.

## Resolved in Phase 0

- **Label-grant semantics:** all-or-nothing — every label on a record must be authorized, not any. See Phase 0 Authorization semantics and Phase 6.
- **Archived records:** indexed and filtered out via `records.is_archived` only, matching existing APIs. Class/data-source archive does not cascade to records, and search does not try to reproduce a cascade that doesn't exist upstream.
- **OpenSearch version:** 2.19.1, already deployed in `docker-compose.yaml` and `kubernetes/opensearch/`.
- **`last_updated_at`:** set by a DB trigger (`update_last_updated_at_records`) on every update, not solely by app code. Safe to use for sorting once the UTC-serialization check in Phase 1d passes.

## Follow-ups, outside this feature

- `GET /query/multiproject` does not verify project membership (`UserContextMiddleware.cs:220-238`, `QueryBusiness.cs:743-783`) — the new search endpoint does its own check and does not share this gap, but the existing endpoint should get its own ticket.
- `GET /query/records` defaults to including archived records when `hideArchived` is omitted (`V2/QueryController.cs:55`) — worth confirming whether that's intentional.
- The authorized-labels cache key (`authorizedsensitivitylabels:{project}:{user}:{action}`) is written and invalidated but never read (`SensitivityLabelService.cs:99-102, 200-254`) — every call hits the DB regardless.
