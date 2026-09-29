import { CreateTokenDto } from "@/shared/types/requestDTOs";
import { PaginatedResponse, TokenResponseDto } from "@/shared/types/responseDTOs";
import api from "@/core/api/api";


/**
 * Create a JWT token
 * @param tokenDto - Token creation request with API key, secret, and optional expiration
 * @returns Promise with JWT token string
 */
export async function createToken(tokenDto: CreateTokenDto): Promise<string> {
  try {
    const res = await api.post(
      `/oauth/tokens`,
      tokenDto,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error("Error creating token:", error);
    throw error;
  }
}

/**
 * Create an API key and secret
 * @param clientId - Optional OAuth client ID to associate with the API key
 * @returns Promise with API key and secret (secret only returned once)
 */
export async function createApiKey(clientId?: string): Promise<{ apiKey: string; apiSecret: string }> {
  try {
    const res = await api.post(
      `/oauth/keys`,
      null,
      {
        params: { clientId },
        headers: { "Content-Type": "application/json" }
      }
    );
    return res.data;
  } catch (error) {
    console.error("Error creating API key:", error);
    throw error;
  }
}

/**
 * Create an API key and secret for a project service account
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param serviceAccountId - The ID of the service account to generate credentials for
 * @returns Promise with API key and secret (secret only returned once)
 */
export async function createServiceAccountApiKey(
  organizationId: number,
  projectId: number,
  serviceAccountId: number
): Promise<TokenResponseDto> {
  try {
    const res = await api.post(
      `/oauth/organizations/${organizationId}/projects/${projectId}/keys/service/${serviceAccountId}`,
      null,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error(`Error creating API key for service account ${serviceAccountId}:`, error);
    throw error;
  }
}

/**
 * Get all API keys for a service account. 
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param serviceAccountId - The ID of the service account
 */
export async function getServiceAccountApiKeys(
  organizationId: number,
  projectId: number,
  serviceAccountId: number
): Promise<string[]> {
  try {
    const res = await api.get<PaginatedResponse<string>>(
      `/oauth/organizations/${organizationId}/projects/${projectId}/service/${serviceAccountId}/keys`,
      { params: { pageSize: -1 } }
    );
    return res.data.items;
  } catch (error) {
    console.error(`Error fetching API keys for service account ${serviceAccountId}:`, error);
    throw error;
  }
}

/**
 * Delete a single API key belonging to a service account.
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param serviceAccountId - The ID of the service account
 * @param key - The value of the API key to delete
 */
export async function deleteServiceAccountApiKey(
  organizationId: number,
  projectId: number,
  serviceAccountId: number,
  key: string
): Promise<boolean> {
  try {
    const res = await api.delete(
      `/oauth/organizations/${organizationId}/projects/${projectId}/keys/service/${serviceAccountId}/${encodeURIComponent(key)}`
    );
    return res.data;
  } catch (error) {
    console.error(`Error deleting API key for service account ${serviceAccountId}:`, error);
    throw error;
  }
}

/**
 * Delete an API key
 * @param key - API key to be deleted
 * @returns Promise with success message
 */
export async function deleteApiKey(key: string): Promise<{ message: string }> {
  try {
    const res = await api.delete(
      `/oauth/keys/${key}`,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error(`Error deleting API key ${key}:`, error);
    throw error;
  }
}

/**
 * Get all API keys associated with the current user
 * @returns Promise with array of API key strings (secrets are never returned)
 */
export async function getAllKeysByUser(): Promise<string[]> {
  try {
    const res = await api.get<PaginatedResponse<string>>("/oauth/keys", {
      params: { pageSize: -1 },
    });

    return res.data.items;
  } catch (err) {
    console.error("Error fetching API keys:", err);
    throw err;
  }
}

/**
 * Revoke all active tokens for the current user
 * @returns Promise with message and count of revoked tokens
 */
export async function revokeAllUserTokens(): Promise<{ message: string; revokedCount: number }> {
  try {
    const res = await api.delete(
      `/oauth/tokens/revoke`,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error("Error revoking all user tokens:", error);
    throw error;
  }
}