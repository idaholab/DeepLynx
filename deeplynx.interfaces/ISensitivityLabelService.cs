using deeplynx.datalayer.Models;

namespace deeplynx.interfaces;

public interface ISensitivityLabelService
{

    Task<List<long>> GetAuthorizedSensitivityLabels(
        long userId,
        long organizationId,
        long projectIds,
        string action,
        CancellationToken cancellationToken = default);

    Task<List<long>> GetAuthorizedSensitivityLabels(
        long userId,
        long organizationId,
        long[] projectIds,
        string action,
        CancellationToken cancellationToken = default);

    Task<bool> IsSensitivityLabelRequired(
        long organizationId,
        long? projectId);

    Task<List<long>> GetRecordSensitivityLabels(long recordId);

    Task<List<long>> GetRecordCollectionSensitivityLabels(long recordCollectionId);

    Task<HashSet<long>> FilterAuthorizedRecordIds(
        long currentUserId,
        long organizationId,
        long projectId,
        ICollection<long> candidateIds,
        DeeplynxContext context,
        bool isAdmin = false);

    Task InvalidateAuthorizedLabelsCache(long labelId, long? userId = null);
}