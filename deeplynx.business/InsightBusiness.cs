using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using deeplynx.datalayer.Models;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace deeplynx.business;

public class InsightBusiness : IInsightBusiness
{
    /// <summary>
    ///     File types supported for embedding by the Insight service.
    /// </summary>
    public static readonly IReadOnlySet<string> SupportedFileTypes = new HashSet<string>
    {
        "pdf", "txt", "html", "htm",
        "png", "jpg", "jpeg", "webp",
        "docx"
    };

    private readonly DeeplynxContext _context;
    private readonly InsightServiceClient _insightServiceClient;
    private readonly IAiModelConfigBusiness _aiModelConfigBusiness;
    private readonly IProvenanceBusiness _provenanceBusiness;
    private readonly ILogger<InsightBusiness> _logger;
    private readonly IMessagePublisher _messageBus;

    private readonly ISensitivityLabelService _sensitivityLabelService;

    public InsightBusiness(
        DeeplynxContext context,
        InsightServiceClient insightServiceClient,
        IAiModelConfigBusiness aiModelConfigBusiness,
        IProvenanceBusiness provenanceBusiness,
        ILogger<InsightBusiness> logger,
        ISensitivityLabelService sensitivityLabelService,
        IMessagePublisher messageBus)
    {
        _context = context;
        _insightServiceClient = insightServiceClient;
        _aiModelConfigBusiness = aiModelConfigBusiness;
        _provenanceBusiness = provenanceBusiness;
        _logger = logger;
        _sensitivityLabelService = sensitivityLabelService;
        _messageBus = messageBus;
    }

    /// <summary>
    ///     Fires an upload request to Insight and returns immediately.
    ///     Insight manages its own RabbitMQ queue internally, so embedding progress
    ///     can be tracked via <see cref="FetchInsightIngestionStatus"/> without blocking the caller.
    ///     Maps to POST /upload.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request. Used to resolve model tokens when required.</param>
    /// <param name="organizationId">The ID of the organization. Used to scope model config resolution.</param>
    /// <param name="projectId">The ID of the project. Project-level model config defaults are preferred over org-level defaults.</param>
    /// <param name="vlmModelConfigId">
    ///     Optional explicit VLM model config ID. If null, the default VLM config for the org/project is used.
    /// </param>
    /// <param name="embeddingModelConfigId">
    ///     Optional explicit embedding model config ID. If null, the default embedding config for the org/project is used.
    /// </param>
    /// <param name="payload">Upload dto from the caller containing file IDs and URIs.</param>
    /// <param name="userJwt">The requesting user's JWT used for forwarding to Insight</param>
    /// <param name="isAdmin">Determines if the requesting user is admin in the system, org, or project scope</param>
    /// <exception cref="InvalidOperationException">Thrown when Insight returns a non-success status, or when a required token is missing.</exception>
    /// <exception cref="KeyNotFoundException">Thrown when a specified or default model config cannot be found.</exception>
    public async Task QueueInsightUpload(
        long currentUserId,
        long organizationId,
        long projectId,
        long? vlmModelConfigId,
        long? embeddingModelConfigId,
        InsightUploadApiRequestDto payload,
        string? userJwt = null,
        bool isAdmin = false)
    {
        if (payload.FileInfo.Count == 0)
            throw new InvalidOperationException("Select at least one document to queue for Insight indexing.");

        var vlmConfig = await ResolveModelConfig(currentUserId, organizationId, projectId, vlmModelConfigId, "vlm");
        var embeddingConfig = await ResolveModelConfig(currentUserId, organizationId, projectId, embeddingModelConfigId, "embedding");

        var recordIds = payload.FileInfo.Select(f => f.FileId).ToList();
        var authorizedIds = await _sensitivityLabelService
            .FilterAuthorizedRecordIds(currentUserId, organizationId, projectId, recordIds, _context, isAdmin);

        var authorizedFileInfo = payload.FileInfo
            .Where(f => authorizedIds.Contains(f.FileId))
            .ToList();

        if (authorizedFileInfo.Count == 0)
            throw new InvalidOperationException("No authorized documents were available to queue for Insight indexing.");

        var request = new InsightUploadRequestDto
        {
            FileInfo = authorizedFileInfo.Select(f => new InsightUploadRequestDto.FileInfoDto
            {
                FileId = f.FileId,
                FileUri = NormalizeFileUri(f.FileUri)
            }).ToList(),
            VlmServerUrl = vlmConfig.ServerUrl,
            VlmName = vlmConfig.ModelName,
            VlmToken = vlmConfig.Token,
            EmbeddingServerUrl = embeddingConfig.ServerUrl,
            EmbeddingModelName = embeddingConfig.ModelName,
            EmbeddingModelToken = embeddingConfig.Token,
            Overwrite = false, // this endpoint will never be used for updates
            UserJwt = userJwt
        };

        await _insightServiceClient.Upload(request);

        await PublishInsightUploadRequest(request);
    }

    /// <summary>
    ///     Fire-and-forget wrapper around <see cref="QueueInsightUpload"/>.
    ///     Errors are logged rather than propagated so the caller is not blocked.
    ///     Intended for use after file uploads and updates where embedding should
    ///     happen asynchronously without affecting the response to the caller.
    /// </summary>
    /// <param name="projectId">The ID of the project.</param>
    /// <param name="recordId">The ID of the record to embed.</param>
    /// <param name="uri">The URI of the file to embed.</param>
    /// <param name="currentUserId">The ID of the user making the request.</param>
    /// <param name="vlmConfig">Optional explicit VLM model config ID. If null, the project/org default is used.</param>
    /// <param name="embeddingConfig">Optional explicit embedding model config ID. If null, the project/org default is used.</param>
    /// <param name="userJwt">The requesting user's JWT used for forwarding to Insight</param>
    /// <param name="overwrite">Whether to overwrite an existing embedding for this record.</param>
    public void TriggerEmbedding(
        long projectId,
        long recordId,
        string uri,
        long currentUserId,
        AiModelConfigResponseDto.WithToken vlmConfig,
        AiModelConfigResponseDto.WithToken embeddingConfig,
        string? userJwt = null,
        bool overwrite = false)
    {
        var request = new InsightUploadRequestDto
        {
            FileInfo = [new() { FileId = recordId, FileUri = NormalizeFileUri(uri) }],
            Overwrite = overwrite,
            VlmServerUrl = vlmConfig.ServerUrl,
            VlmName = vlmConfig.ModelName,
            VlmToken = vlmConfig.Token,
            EmbeddingServerUrl = embeddingConfig.ServerUrl,
            EmbeddingModelName = embeddingConfig.ModelName,
            EmbeddingModelToken = embeddingConfig.Token,
            UserJwt = userJwt
        };

        _ = _insightServiceClient.Upload(request)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                    _logger.LogError(t.Exception,
                        "Insight enqueue failed for record {RecordId} in project {ProjectId}",
                        recordId, projectId);
            }, TaskContinuationOptions.None);

        _ = PublishInsightUploadRequest(request);

        _ = _provenanceBusiness.CreateProvenanceRecord(recordId, "request-embedding", currentUserId, embeddingConfig.Id)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                    _logger.LogError(t.Exception,
                        "Provenance record creation threw for embedding trigger on record {RecordId}", recordId);
                else if (!t.Result)
                    _logger.LogWarning(
                        "Failed to create provenance record for embedding trigger on record {RecordId}", recordId);
            }, TaskContinuationOptions.None);
    }

    /// <summary>
    ///     Publishes the <see cref="InsightUploadRequestDto"/> sent to Insight onto the message bus.
    ///     Failures are logged rather than propagated so they never block embedding.
    /// </summary>
    /// <param name="request">The upload request that was sent to Insight.</param>
    private async Task PublishInsightUploadRequest(InsightUploadRequestDto request)
    {
        try
        {
            await _messageBus.PublishAsync(request);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish insight upload request for {FileCount} file(s)",
                request.FileInfo.Count);
        }
    }

    /// <summary>
    ///     Streams a RAG query response from the Insight API chunk by chunk.
    ///     Maps to POST /query. Language model type can be LLM or VLM.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request. Used to resolve model tokens when required.</param>
    /// <param name="organizationId">The ID of the organization. Used to scope model config resolution.</param>
    /// <param name="projectId">The ID of the project. Project-level model config defaults are preferred over org-level defaults.</param>
    /// <param name="languageModelConfigId">
    ///     Optional explicit LLM model config ID. If null, the default LLM config is used,
    ///     falling back to the default VLM config if no LLM is configured.
    /// </param>
    /// <param name="embeddingModelConfigId">
    ///     Optional explicit embedding model config ID. If null, the default embedding config for the org/project is used.
    /// </param>
    /// <param name="payload">Query payload containing the question, file IDs, and sampling parameters.</param>
    /// <param name="cancellationToken">Token to cancel the streaming operation.</param>
    /// <returns>
    ///     An async enumerable of string chunks as they stream from Insight.
    ///     Forward these directly to the HTTP response stream in your controller.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when Insight returns a non-success status, or when a required token is missing.</exception>
    /// <exception cref="KeyNotFoundException">Thrown when a specified or default model config cannot be found.</exception>
    public async IAsyncEnumerable<string> StreamInsightQuery(
        long currentUserId,
        long organizationId,
        long projectId,
        long? languageModelConfigId,
        long? embeddingModelConfigId,
        InsightQueryApiRequestDto payload,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var llmConfig = await ResolveModelConfig(currentUserId, organizationId, projectId, languageModelConfigId, "llm");
        var embeddingConfig = await ResolveModelConfig(currentUserId, organizationId, projectId, embeddingModelConfigId, "embedding");

        var authorizedIds = await _sensitivityLabelService
            .FilterAuthorizedRecordIds(currentUserId, organizationId, projectId, payload.FileIds, _context);

        payload.FileIds = payload.FileIds
            .Where(id => authorizedIds.Contains(id))
            .ToArray();

        await foreach (var chunk in StreamInsightQueryCore(llmConfig, embeddingConfig, payload, cancellationToken))
            yield return chunk;
    }

    /// <summary>
    ///     Emits a message using the message bus that the file was deleted
    /// </summary>
    /// <param name="message">The delete message dto</param>
    public async Task EmitFileDeletedMessage(FileDeletedMessage message)
    {
        await _messageBus.PublishAsync(message);
    }

    /// <summary>
    ///     Fetches the ingestion status of a previously queued document from Insight.
    ///     Maps to GET /ingestion_status/{recordId}.
    /// </summary>
    /// <param name="recordId">The Insight file ID to check.</param>
    /// <returns>The parsed ingestion status from Insight.</returns>
    /// <exception cref="InvalidOperationException">Thrown when Insight returns a non-success status.</exception>
    public Task<InsightIngestionStatusResponseDto> FetchInsightIngestionStatus(long recordId)
    {
        return _insightServiceClient.GetIngestionStatus(recordId);
    }

    /// <summary>
    ///     Applies an embedding-completed event published by Insight by marking the record as embedded.
    ///     Safe to redeliver. Events missing an org/project, unknown records and org/project mismatches are
    ///     logged and dropped rather than thrown, since throwing would make the bus retry a message that can
    ///     never succeed.
    /// </summary>
    /// <param name="embeddingCompleted">The completed event. OrganizationId and ProjectId are required and must match the record.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task HandleEmbeddingCompleted(EmbeddingCompletedEvent embeddingCompleted, CancellationToken cancellationToken = default)
    {
        // TODO: push the completed status to everyone viewing this project over SignalR (see the hubs in
        // deeplynx.helpers/Hubs) so open pages showing the record update without a refresh.

        if (embeddingCompleted.OrganizationId is not { } organizationId || embeddingCompleted.ProjectId is not { } projectId)
        {
            _logger.LogWarning(
                "Embedding completed event for job {JobId} record {RecordId} is missing OrganizationId/ProjectId; ignoring",
                embeddingCompleted.JobId, embeddingCompleted.RecordId);
            return;
        }

        var record = await _context.Records
            .Where(r => r.Id == embeddingCompleted.RecordId
                        && r.OrganizationId == organizationId
                        && r.ProjectId == projectId)
            .Select(r => new { r.Embedded })
            .FirstOrDefaultAsync(cancellationToken);

        if (record is null)
        {
            _logger.LogWarning(
                "Embedding completed event for job {JobId} has no record {RecordId} in org {OrganizationId} / project {ProjectId}; ignoring",
                embeddingCompleted.JobId, embeddingCompleted.RecordId, organizationId, projectId);
            return;
        }

        if (record.Embedded) return;

        await _context.Records
            .Where(r => r.Id == embeddingCompleted.RecordId
                        && r.OrganizationId == organizationId
                        && r.ProjectId == projectId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Embedded, true), cancellationToken);
    }

    /// <summary>
    ///     Fetches the persistent upload pipeline status for a record from Insight
    ///     after validating that the record belongs to the requested organization/project
    ///     and that the current user is authorized to read it.
    ///     Maps to GET /pipeline_status/{recordId}.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request.</param>
    /// <param name="organizationId">The ID of the organization to which the record belongs.</param>
    /// <param name="projectId">The ID of the project to which the record belongs.</param>
    /// <param name="recordId">The Insight file ID to check.</param>
    /// <returns>The parsed pipeline status from Insight.</returns>
    /// <exception cref="KeyNotFoundException">Thrown when the record is not found in the requested organization/project or is archived.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the current user is not authorized to read the record.</exception>
    /// <exception cref="InsightServiceException">Thrown when Insight returns a non-success status.</exception>
    public async Task<InsightPipelineStatusResponseDto> FetchInsightPipelineStatus(
        long currentUserId,
        long organizationId,
        long projectId,
        long recordId)
    {
        var recordExists = await _context.Records.AnyAsync(r =>
            r.Id == recordId &&
            r.OrganizationId == organizationId &&
            r.ProjectId == projectId &&
            !r.IsArchived);

        if (!recordExists)
            throw new KeyNotFoundException($"Record with id {recordId} not found");

        var authorizedIds = await _sensitivityLabelService.FilterAuthorizedRecordIds(
            currentUserId,
            organizationId,
            projectId,
            [recordId],
            _context);

        if (!authorizedIds.Contains(recordId))
            throw new UnauthorizedAccessException($"User is not authorized to access record {recordId}");

        return await _insightServiceClient.GetPipelineStatus(recordId);
    }

    /// <summary>
    ///     Checks the health of the requested model endpoint using the resolved model configuration.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request. Used to resolve model tokens when required.</param>
    /// <param name="organizationId">The ID of the organization. Used to scope model configuration resolution.</param>
    /// <param name="projectId">The ID of the project. Project-level model configurations take priority over organization-level defaults.</param>
    /// <param name="modelConfigId">Optional model configuration ID. When null, the default config for modelType is resolved.</param>
    /// <param name="modelType">The model type string used when falling back to the default (e.g. "llm", "vlm", or "embedding").</param>
    /// <returns>
    ///     Returns the endpoint health result, including endpoint reachability,
    ///     model availability, latency, optional model metadata, and
    ///     details returned by the Insight service.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when the specified model type is invalid.</exception>
    public async Task<InsightEndpointHealthResponseDto> CheckEndpointHealth(
        long currentUserId,
        long organizationId,
        long projectId,
        long? modelConfigId,
        string modelType)
    {
        var normalizedModelType = modelType.Trim().ToLowerInvariant();

        if (normalizedModelType is not ("llm" or "vlm" or "embedding"))
            throw new InvalidOperationException(
                "modelType must be one of: llm, vlm, embedding.");

        var config = await ResolveModelConfig(
            currentUserId,
            organizationId,
            projectId,
            modelConfigId,
            normalizedModelType);

        var isAllowedLlmCompatibleModel =
            normalizedModelType == "llm" &&
            string.Equals(config.ModelType, "vlm", StringComparison.OrdinalIgnoreCase);

        if (!isAllowedLlmCompatibleModel &&
            !string.Equals(config.ModelType, normalizedModelType, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Model configuration {config.Id} is type '{config.ModelType}' but '{normalizedModelType}' was requested.");
        }

        var request = new InsightEndpointHealthRequestDto
        {
            ServerUrl = config.ServerUrl,
            ModelName = config.ModelName,
            AuthToken = config.Token
        };

        return await _insightServiceClient.EndpointHealth(request);
    }

    /// <summary>
    ///     Returns whether the given file type is supported for embedding by Insight.
    ///     Check is case-insensitive.
    /// </summary>
    /// <param name="fileType">File extension without the leading dot (e.g. "pdf", "txt").</param>
    public bool IsSupportedFile(string fileType) =>
        SupportedFileTypes.Contains(fileType, StringComparer.OrdinalIgnoreCase);

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    /// <summary>
    ///     Resolves a model configuration by explicit ID or falls back to the org/project default for the given model type.
    ///     Throws if the model requires a token but none is stored for the user.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request.</param>
    /// <param name="organizationId">The organization scope for the lookup.</param>
    /// <param name="projectId">The project scope. Project-level defaults take priority over org-level.</param>
    /// <param name="modelConfigId">
    ///     An explicit model config ID to look up. When null, the default config for
    ///     <paramref name="modelType"/> is resolved instead.
    /// </param>
    /// <param name="modelType">The model type string used when falling back to the default (e.g. "llm", "vlm", or "embedding").</param>
    /// <returns>The resolved <see cref="AiModelConfigResponseDto"/>, with <c>Token</c> populated if applicable.</returns>
    /// <exception cref="KeyNotFoundException">Thrown when the config or its default cannot be found.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a token is required but not found for the user.</exception>
    public async Task<AiModelConfigResponseDto.WithToken> ResolveModelConfig(
        long currentUserId,
        long organizationId,
        long projectId,
        long? modelConfigId,
        string modelType)
    {
        AiModelConfigResponseDto.WithToken config;

        if (!modelConfigId.HasValue && modelType == "llm")
        {
            try
            {
                config = await _aiModelConfigBusiness.GetDefaultAiModelConfigWithToken(
                    currentUserId, organizationId, projectId, "llm");
            }
            catch (KeyNotFoundException)
            {
                config = await _aiModelConfigBusiness.GetDefaultAiModelConfigWithToken(
                    currentUserId, organizationId, projectId, "vlm");
            }
        }
        else
        {
            config = modelConfigId.HasValue
                ? await _aiModelConfigBusiness.GetAiModelConfigWithToken(currentUserId, organizationId, projectId,
                    modelConfigId.Value)
                : await _aiModelConfigBusiness.GetDefaultAiModelConfigWithToken(currentUserId, organizationId, projectId,
                    modelType);
        }

        if (config.RequiresToken == true && string.IsNullOrWhiteSpace(config.Token))
            throw new InvalidOperationException(
                $"The {modelType} model configuration (ID: {config.Id}) requires an API token, " +
                $"but none was found for user {currentUserId}. Please add a token for this model.");

        return config;
    }

    /// <summary>
    ///     Queues embedding jobs for all class and relationship descriptions in the project.
    ///     Fetches descriptions from the database, publishes each as an OntologyMessage to Insight's
    ///     RabbitMQ ontology_queue, and returns immediately. Maps to POST /embed_strings.
    /// </summary>
    /// <param name="currentUserId">The ID of the user making the request. Used to resolve model tokens when required.</param>
    /// <param name="organizationId">The ID of the organization. Used to scope model config resolution.</param>
    /// <param name="projectId">The ID of the project whose class and relationship descriptions will be embedded.</param>
    /// <param name="embeddingModelConfigId">
    ///     Optional explicit embedding model config ID. If null, the project/org default is used.
    ///     If no default is configured, Insight falls back to its own environment defaults.
    /// </param>
    /// <exception cref="InvalidOperationException">Thrown when a required model token is missing.</exception>
    public async Task QueueInsightEmbedStrings(
        long currentUserId,
        long organizationId,
        long projectId,
        long? embeddingModelConfigId)
    {
        string? serverUrl = null;
        string? modelName = null;
        string? token = null;

        try
        {
            var embeddingConfig = await ResolveModelConfig(currentUserId, organizationId, projectId, embeddingModelConfigId, "embedding");
            serverUrl = embeddingConfig.ServerUrl;
            modelName = embeddingConfig.ModelName;
            token = embeddingConfig.Token;
        }
        catch (KeyNotFoundException)
        {
            // No default configured — Insight will fall back to its own ENV vars
        }

        var classEmbeds = await _context.Classes
            .Where(c => c.ProjectId == projectId && !c.IsArchived)
            .Select(c => new InsightEmbedStringRequestDto.EmbedStringDto
            {
                ClassId = c.Id,
                Text = string.IsNullOrEmpty(c.Description) ? c.Name : c.Description
            })
            .ToListAsync();

        var relationshipEmbeds = await _context.Relationships
            .Where(r => r.ProjectId == projectId && !r.IsArchived)
            .Select(r => new InsightEmbedStringRequestDto.EmbedStringDto
            {
                RelationshipId = r.Id,
                Text = string.IsNullOrEmpty(r.Description) ? r.Name : r.Description
            })
            .ToListAsync();

        var validationErrors = new List<string>();

        if (classEmbeds.Count == 0)
        {
            validationErrors.Add("Define at least one class before queueing data schema embeddings.");
        }

        if (relationshipEmbeds.Count == 0)
        {
            validationErrors.Add("Define at least one relationship before queueing data schema embeddings.");
        }

        if (validationErrors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", validationErrors));
        }

        var request = new InsightEmbedStringRequestDto
        {
            EmbedStringInfo = classEmbeds.Concat(relationshipEmbeds).ToList(),
            EmbeddingServerUrl = serverUrl,
            EmbeddingModelName = modelName,
            EmbeddingModelToken = token,
        };

        _logger.LogInformation(
            "Queueing ontology embeddings for project {ProjectId}: {ClassCount} classes, {RelationshipCount} relationships",
            projectId, classEmbeds.Count, relationshipEmbeds.Count);

        await _insightServiceClient.EmbedStrings(request);
    }

    private async IAsyncEnumerable<string> StreamInsightQueryCore(
        AiModelConfigResponseDto.WithToken llmConfig,
        AiModelConfigResponseDto.WithToken embeddingConfig,
        InsightQueryApiRequestDto payload,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var sp = payload.SamplingParameters;
        var request = new InsightQueryRequestDto
        {
            Question = payload.Question,
            FileIds = payload.FileIds,
            SamplingParameters = new InsightSamplingParametersDto
            {
                Temperature = sp?.Temperature ?? 0.7,
                MaxTokens = sp?.MaxTokens ?? 1024,
                TopP = sp?.TopP ?? 0.9
            },
            LlmServerUrl = llmConfig.ServerUrl,
            LlmName = llmConfig.ModelName,
            LlmToken = llmConfig.Token,
            EmbeddingServerUrl = embeddingConfig.ServerUrl,
            EmbeddingModelName = embeddingConfig.ModelName,
            EmbeddingModelToken = embeddingConfig.Token
        };

        var stream = await _insightServiceClient.Query(request);

        using var reader = new StreamReader(stream);
        var buffer = new char[4096];

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var charsRead = await reader.ReadAsync(buffer, cancellationToken);
            if (charsRead == 0) break;
            yield return new string(buffer, 0, charsRead);
        }
    }

    /// <summary>
    ///     Ensures URIs are either fully-qualified (http/https/etc.) or rooted at /data/.
    /// </summary>
    private static string NormalizeFileUri(string fileUri)
    {
        var trimmed = fileUri.Trim();
        if (string.IsNullOrEmpty(trimmed)) return trimmed;

        if (Regex.IsMatch(trimmed, @"^[a-z][a-z0-9+.\-]*:\/\/", RegexOptions.IgnoreCase))
            return trimmed;

        if (trimmed.StartsWith("/data/"))
            return trimmed;

        if (trimmed.StartsWith("org_"))
            return $"/data/{trimmed}";

        var orgIdx = trimmed.IndexOf("/org_", StringComparison.Ordinal);
        if (orgIdx >= 0)
            return $"/data{trimmed[orgIdx..]}";

        return trimmed;
    }
}
