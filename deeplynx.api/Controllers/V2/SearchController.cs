using Asp.Versioning;
using deeplynx.helpers;
using deeplynx.helpers.Context;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;

namespace deeplynx.api.Controllers.V2;

/// <summary>
///     Controller for searching records across projects via OpenSearch.
/// </summary>
[ApiController]
[ApiVersion(2)]
[Route("organizations/{organizationId:long}/search")]
[Authorize]
[Tags("Search")]
public class SearchController : ControllerBase
{
    private readonly ISearchBusiness _searchBusiness;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SearchController" /> class.
    /// </summary>
    /// <param name="searchBusiness">The business logic interface for executing record searches.</param>
    public SearchController(ISearchBusiness searchBusiness)
    {
        _searchBusiness = searchBusiness;
    }

    /// <summary>
    ///     Searches records across the organization's accessible projects.
    /// </summary>
    /// <remarks>
    ///     Project scope is computed server-side from the caller's access and never trusted from
    ///     the request. The sensitivity label all-or-nothing rule and admin bypass match the
    ///     existing record authorization exactly. Results are display fields only — no `uri` and
    ///     no raw `properties`.
    /// </remarks>
    [HttpGet("records", Name = "api_search_records")]
    [Badge("V2", BadgePosition.Before, "#72e6a1")]
    [OrgMember]
    public async Task<ActionResult<PaginatedResponse<SearchRecordResponseDto>>> SearchRecords(
        long organizationId,
        [FromQuery] SearchRecordRequestDto search,
        [FromQuery] PaginatedRequestDto? paginated,
        CancellationToken cancellationToken)
    {
        paginated ??= new PaginatedRequestDto();

        var currentUserId = UserContextStorage.UserId;
        var isSysAdmin = UserContextStorage.IsSysAdmin;
        var isOrgAdmin = UserContextStorage.IsOrgAdmin;
        var isProjectAdmin = UserContextStorage.IsProjectAdmin;

        var result = await _searchBusiness.SearchRecords(
            currentUserId,
            organizationId,
            search,
            paginated,
            isSysAdmin,
            isOrgAdmin,
            isProjectAdmin,
            cancellationToken);

        return Ok(result);
    }
}
