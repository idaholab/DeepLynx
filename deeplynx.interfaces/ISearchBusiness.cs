using deeplynx.models;

namespace deeplynx.interfaces;

public interface ISearchBusiness
{
    Task<SearchSuggestionsResponseDto> SearchSuggestions(
        long currentUserId,
        long organizationId,
        SearchRecordRequestDto search,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false,
        CancellationToken cancellationToken = default);

    Task<SearchRecordSearchResponseDto> SearchRecords(
        long currentUserId,
        long organizationId,
        SearchRecordRequestDto search,
        PaginatedRequestDto paginated,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false,
        CancellationToken cancellationToken = default);
}
