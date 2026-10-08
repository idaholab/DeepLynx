using deeplynx.datalayer.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace deeplynx.datalayer.Migrations
{
    [DbContext(typeof(DeeplynxContext))]
    [Migration("20261007161237_SearchOutboxAndRecordsSync")]
    /// <inheritdoc />
    public partial class SearchOutboxAndRecordsSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1a. Outbox table. Not mapped to an EF entity; the sync worker accesses it with raw SQL.
            migrationBuilder.Sql(@"
                CREATE TABLE deeplynx.search_outbox (
                  id          bigserial   PRIMARY KEY,
                  entity_type text        NOT NULL,
                  entity_id   bigint      NOT NULL,
                  op          char(1)     NOT NULL,
                  created_at  timestamptz NOT NULL DEFAULT now(),
                  attempts    int         NOT NULL DEFAULT 0,
                  last_error  text
                );
            ");

            migrationBuilder.Sql(@"
                CREATE INDEX ix_search_outbox_entity_type_id ON deeplynx.search_outbox (entity_type, id);
            ");

            // 1b. Statement-level trigger function for records and the join tables.
            migrationBuilder.Sql(@"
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
            ");

            // deeplynx.records
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_records_ins AFTER INSERT ON deeplynx.records
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_records_upd AFTER UPDATE ON deeplynx.records
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_records_del AFTER DELETE ON deeplynx.records
                  REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('id', 'record');
            ");

            // deeplynx.record_tags
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_tags_ins AFTER INSERT ON deeplynx.record_tags
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_tags_upd AFTER UPDATE ON deeplynx.record_tags
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_tags_del AFTER DELETE ON deeplynx.record_tags
                  REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");

            // deeplynx.record_labels
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_labels_ins AFTER INSERT ON deeplynx.record_labels
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_labels_upd AFTER UPDATE ON deeplynx.record_labels
                  REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_record_labels_del AFTER DELETE ON deeplynx.record_labels
                  REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT
                  EXECUTE FUNCTION deeplynx.enqueue_search_stmt('record_id', 'record');
            ");

            // 1c. Row-level rename fan-out triggers.
            migrationBuilder.Sql(@"
                CREATE FUNCTION deeplynx.enqueue_search_rename() RETURNS trigger AS $$
                BEGIN
                  INSERT INTO deeplynx.search_outbox (entity_type, entity_id, op)
                  VALUES (TG_ARGV[0], NEW.id, 'U');
                  RETURN NULL;
                END $$ LANGUAGE plpgsql;
            ");

            migrationBuilder.Sql(@"
                CREATE TRIGGER search_classes_rename
                  AFTER UPDATE OF name ON deeplynx.classes
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('class');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_tags_rename
                  AFTER UPDATE OF name ON deeplynx.tags
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('tag');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_sensitivity_labels_rename
                  AFTER UPDATE OF name ON deeplynx.sensitivity_labels
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('sensitivity_label');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_data_sources_rename
                  AFTER UPDATE OF name ON deeplynx.data_sources
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('data_source');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_object_storages_rename
                  AFTER UPDATE OF name ON deeplynx.object_storages
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('object_storage');
            ");
            migrationBuilder.Sql(@"
                CREATE TRIGGER search_projects_rename
                  AFTER UPDATE OF name ON deeplynx.projects
                  FOR EACH ROW WHEN (OLD.name IS DISTINCT FROM NEW.name)
                  EXECUTE FUNCTION deeplynx.enqueue_search_rename('project');
            ");

            // 1d. Search document view.
            migrationBuilder.Sql(@"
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
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP VIEW IF EXISTS deeplynx.search_records;");

            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_projects_rename ON deeplynx.projects;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_object_storages_rename ON deeplynx.object_storages;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_data_sources_rename ON deeplynx.data_sources;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_sensitivity_labels_rename ON deeplynx.sensitivity_labels;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_tags_rename ON deeplynx.tags;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_classes_rename ON deeplynx.classes;");
            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS deeplynx.enqueue_search_rename();");

            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_labels_del ON deeplynx.record_labels;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_labels_upd ON deeplynx.record_labels;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_labels_ins ON deeplynx.record_labels;");

            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_tags_del ON deeplynx.record_tags;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_tags_upd ON deeplynx.record_tags;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_record_tags_ins ON deeplynx.record_tags;");

            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_records_del ON deeplynx.records;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_records_upd ON deeplynx.records;");
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS search_records_ins ON deeplynx.records;");

            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS deeplynx.enqueue_search_stmt();");

            migrationBuilder.Sql(@"DROP INDEX IF EXISTS deeplynx.ix_search_outbox_entity_type_id;");
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS deeplynx.search_outbox;");
        }
    }
}
