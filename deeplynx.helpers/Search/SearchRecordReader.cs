using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace deeplynx.helpers.Search;

/// <summary>
/// Reads <see cref="SearchRecordDocument"/>s directly from the `deeplynx.search_records` view
/// via raw SQL, bypassing EF change tracking. `properties` is read as raw JSON text and parsed
/// into a <see cref="JsonElement"/> so numeric precision isn't lost by round-tripping through
/// a dictionary.
/// </summary>
public static class SearchRecordReader
{
    private const string Sql = "SELECT * FROM deeplynx.search_records WHERE id = ANY(@ids)";

    /// <summary>
    /// Loads the documents for the given record ids. Ids with no matching row (e.g. the record
    /// was deleted) are simply absent from the result.
    /// </summary>
    public static async Task<List<SearchRecordDocument>> ReadAsync(
        NpgsqlConnection connection,
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default)
    {
        var results = new List<SearchRecordDocument>(ids.Count);
        if (ids.Count == 0) return results;

        await using var cmd = new NpgsqlCommand(Sql, connection);
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint)
        {
            Value = ids.ToArray()
        });

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

        var iId = reader.GetOrdinal("id");
        var iOriginalId = reader.GetOrdinal("original_id");
        var iName = reader.GetOrdinal("name");
        var iDescription = reader.GetOrdinal("description");
        var iProperties = reader.GetOrdinal("properties");
        var iClassId = reader.GetOrdinal("class_id");
        var iClassName = reader.GetOrdinal("class_name");
        var iDataSourceId = reader.GetOrdinal("data_source_id");
        var iDataSourceName = reader.GetOrdinal("data_source_name");
        var iObjectStorageId = reader.GetOrdinal("object_storage_id");
        var iObjectStorageName = reader.GetOrdinal("object_storage_name");
        var iProjectId = reader.GetOrdinal("project_id");
        var iProjectName = reader.GetOrdinal("project_name");
        var iOrganizationId = reader.GetOrdinal("organization_id");
        var iFileType = reader.GetOrdinal("file_type");
        var iFileSize = reader.GetOrdinal("file_size");
        var iTags = reader.GetOrdinal("tags");
        var iLabelIds = reader.GetOrdinal("label_ids");
        var iLabelCount = reader.GetOrdinal("label_count");
        var iLabels = reader.GetOrdinal("labels");
        var iLastUpdatedAt = reader.GetOrdinal("last_updated_at");
        var iLastUpdatedBy = reader.GetOrdinal("last_updated_by");
        var iIsArchived = reader.GetOrdinal("is_archived");

        while (await reader.ReadAsync(cancellationToken))
        {
            var doc = new SearchRecordDocument
            {
                Id = reader.GetInt64(iId),
                OriginalId = reader.IsDBNull(iOriginalId) ? null : reader.GetString(iOriginalId),
                Name = reader.IsDBNull(iName) ? null : reader.GetString(iName),
                Description = reader.IsDBNull(iDescription) ? null : reader.GetString(iDescription),
                Properties = JsonDocument.Parse(reader.GetString(iProperties)).RootElement,
                ClassId = reader.IsDBNull(iClassId) ? null : reader.GetInt64(iClassId),
                ClassName = reader.IsDBNull(iClassName) ? null : reader.GetString(iClassName),
                DataSourceId = reader.GetInt64(iDataSourceId),
                DataSourceName = reader.GetString(iDataSourceName),
                ObjectStorageId = reader.IsDBNull(iObjectStorageId) ? null : reader.GetInt64(iObjectStorageId),
                ObjectStorageName = reader.IsDBNull(iObjectStorageName) ? null : reader.GetString(iObjectStorageName),
                ProjectId = reader.GetInt64(iProjectId),
                ProjectName = reader.GetString(iProjectName),
                OrganizationId = reader.GetInt64(iOrganizationId),
                FileType = reader.IsDBNull(iFileType) ? null : reader.GetString(iFileType),
                FileSize = reader.IsDBNull(iFileSize) ? null : reader.GetInt64(iFileSize),
                Tags = ParseRefs(reader.GetString(iTags)),
                LabelIds = (long[])reader.GetValue(iLabelIds),
                LabelCount = reader.GetInt32(iLabelCount),
                Labels = ParseRefs(reader.GetString(iLabels)),
                LastUpdatedAt = DateTime.SpecifyKind(reader.GetDateTime(iLastUpdatedAt), DateTimeKind.Utc),
                LastUpdatedBy = reader.IsDBNull(iLastUpdatedBy) ? null : reader.GetInt64(iLastUpdatedBy),
                IsArchived = reader.GetBoolean(iIsArchived)
            };

            results.Add(doc);
        }

        return results;
    }

    private static List<SearchRecordRef> ParseRefs(string json)
        => JsonSerializer.Deserialize<List<SearchRecordRef>>(json) ?? [];
}
