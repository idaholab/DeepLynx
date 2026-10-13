using deeplynx.models;

namespace deeplynx.interfaces;

public interface ISearchBusiness
{
    Task<PaginatedResponse<SearchRecordResponseDto>> SearchRecords(
        long currentUserId,
        long organizationId,
        SearchRecordRequestDto search,
        PaginatedRequestDto paginated,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false,
        CancellationToken cancellationToken = default);
}
