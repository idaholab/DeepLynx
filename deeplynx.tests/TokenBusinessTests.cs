// TokenBusinessTests.cs

using System.IdentityModel.Tokens.Jwt;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Context;
using deeplynx.helpers.Hubs;
using deeplynx.models;
using deeplynx.interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Microsoft.Extensions.Logging;

namespace deeplynx.tests
{
    [Collection("Test Suite Collection")]
    public class TokenBusinessTests : IntegrationTestBase
    {
        private TokenBusiness _tokenBusiness;

        private long uid1;
        private long uid2;
        private string userEmail;
        private string clientId;
        private long applicationId;
        private string apiKey1;
        private string plaintextSecret1;
        private string hashedSecret1;
        private long serviceAccountId;
        private long orgId;
        private long projectId;

        public TokenBusinessTests(TestSuiteFixture fixture) : base(fixture)
        {
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _tokenBusiness = new TokenBusiness(Context);
        }

        #region CreateToken Tests

        [Fact]
        public async Task CreateToken_ReturnsJwt_WhenVerifySucceeds_AndSecretExists()
        {
            // Act - Pass the PLAINTEXT secret to CreateToken
            var jwt = await _tokenBusiness.CreateToken(apiKey1, plaintextSecret1, expiration: 5);

            // Assert
            Assert.False(string.IsNullOrWhiteSpace(jwt));
            var handler = new JwtSecurityTokenHandler();
            var parsed = handler.ReadJwtToken(jwt);
            Assert.Equal(apiKey1, parsed.Claims.First(c => c.Type == "apiKey").Value);
            Assert.True(parsed.ValidTo > DateTime.UtcNow);

            // Verify token was saved to database
            var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            var tokenHash = HashToken(jti);
            var savedToken = Context.OauthTokens.FirstOrDefault(t => t.TokenHash == tokenHash);
            Assert.NotNull(savedToken);
            Assert.Equal(uid1, savedToken!.UserId);
            Assert.Equal(applicationId, savedToken.ApplicationId);
            Assert.False(savedToken.Revoked);

            var tokenUser = await Context.Users.FindAsync(uid1);
            Assert.NotNull(tokenUser);
            Assert.NotNull(tokenUser!.LastLogin);
        }

        [Fact]
        public async Task CreateToken_Throws_WhenVerifyFails()
        {
            // Pass wrong plaintext secret
            var wrongSecret = "wrong-secret";

            // Act & Assert
            var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _tokenBusiness.CreateToken(apiKey1, wrongSecret, expiration: 5));
            Assert.Contains("Invalid API credentials", ex.Message);
        }

        [Fact]
        public async Task CreateToken_Throws_WhenApiKeyNotFound()
        {
            // Arrange
            var nonExistentApiKey = "does-not-exist";
            var someSecret = "any-secret";

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.CreateToken(nonExistentApiKey, plaintextSecret1, expiration: 5));
            Assert.Contains("API key not found", ex.Message);
        }

        [Fact]
        public async Task CreateToken_Throws_WhenApplicationArchived()
        {
            // Arrange TODO fix
            UserContextStorage.Email = userEmail;

            // Archive the application
            var app = Context.OauthApplications.Find(applicationId);
            app!.IsArchived = true;
            await Context.SaveChangesAsync();

            Context.ApiKeys.Add(new ApiKey
            {
                Key = "archived-key",
                Secret = hashedSecret1,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _tokenBusiness.CreateToken(apiKey1, plaintextSecret1, expiration: 5));
            Assert.Contains("archived", ex.Message);
        }

        #endregion

        #region RevokeToken Tests

        [Fact]
        public async Task RevokeToken_Success_WhenTokenExists()
        {
            // Arrange
            var apiKey = "revoke-test-key";
            var plaintextSecret = "revoke-secret";
            var hashedSecret = _tokenBusiness.HashApiSecret(plaintextSecret);

            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = hashedSecret,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            var jwt = await _tokenBusiness.CreateToken(apiKey, plaintextSecret, expiration: 5);
            var handler = new JwtSecurityTokenHandler();
            var parsed = handler.ReadJwtToken(jwt);
            var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

            // Act
            var result = await _tokenBusiness.RevokeToken(jti);

            // Assert
            Assert.True(result);
            var isRevoked = await _tokenBusiness.IsTokenRevoked(jti);
            Assert.True(isRevoked);
        }

        [Fact]
        public async Task RevokeToken_ReturnsFalse_WhenAlreadyRevoked()
        {
            // Arrange
            var apiKey = "already-revoked-key";
            var plaintextSecret = "already-revoked-secret";
            var hashedSecret = _tokenBusiness.HashApiSecret(plaintextSecret);

            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = hashedSecret,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            var jwt = await _tokenBusiness.CreateToken(apiKey, plaintextSecret, expiration: 5);
            var handler = new JwtSecurityTokenHandler();
            var parsed = handler.ReadJwtToken(jwt);
            var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

            await _tokenBusiness.RevokeToken(jti);

            // Act
            var result = await _tokenBusiness.RevokeToken(jti);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task RevokeToken_Throws_WhenTokenNotFound()
        {
            // Arrange
            var nonExistentJti = Guid.NewGuid().ToString();

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.RevokeToken(nonExistentJti));
        }

        #endregion

        #region IsTokenRevoked Tests

        [Fact]
        public async Task IsTokenRevoked_ReturnsFalse_WhenTokenNotRevoked()
        {
            // Arrange
            var apiKey = "check-revoked-key";
            var plaintextSecret = "check-revoked-secret";
            var hashedSecret = _tokenBusiness.HashApiSecret(plaintextSecret);

            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = hashedSecret,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            var jwt = await _tokenBusiness.CreateToken(apiKey, plaintextSecret, expiration: 5);
            var handler = new JwtSecurityTokenHandler();
            var parsed = handler.ReadJwtToken(jwt);
            var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

            // Act
            var isRevoked = await _tokenBusiness.IsTokenRevoked(jti);

            // Assert
            Assert.False(isRevoked);
        }

        [Fact]
        public async Task IsTokenRevoked_ReturnsTrue_WhenTokenRevoked()
        {
            // Arrange
            var apiKey = "revoked-check-key";
            var plaintextSecret = "revoked-check-secret";
            var hashedSecret = _tokenBusiness.HashApiSecret(plaintextSecret);

            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = hashedSecret,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            var jwt = await _tokenBusiness.CreateToken(apiKey, plaintextSecret, expiration: 5);
            var handler = new JwtSecurityTokenHandler();
            var parsed = handler.ReadJwtToken(jwt);
            var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;

            await _tokenBusiness.RevokeToken(jti);

            // Act
            var isRevoked = await _tokenBusiness.IsTokenRevoked(jti);

            // Assert
            Assert.True(isRevoked);
        }
        #endregion

        #region RevokeAllUserTokens Tests

        [Fact]
        public async Task RevokeAllUserTokens_RevokesAllTokensForUser()
        {
            // Create multiple tokens for the user
            var tokens = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var apiKey = $"bulk-revoke-key-{i}";
                var plaintextSecret = $"bulk-revoke-secret-{i}";
                var hashedSecret = _tokenBusiness.HashApiSecret(plaintextSecret);

                Context.ApiKeys.Add(new ApiKey
                {
                    Key = apiKey,
                    Secret = hashedSecret,
                    UserId = uid1,
                    ApplicationId = applicationId
                });
                Context.SaveChanges();

                var jwt = await _tokenBusiness.CreateToken(apiKey, plaintextSecret, expiration: 5);
                tokens.Add(jwt);
            }

            // Act
            var count = await _tokenBusiness.RevokeAllUserTokens(uid1);

            // Assert
            Assert.Equal(3, count);

            foreach (var jwt in tokens)
            {
                var handler = new JwtSecurityTokenHandler();
                var parsed = handler.ReadJwtToken(jwt);
                var jti = parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
                var isRevoked = await _tokenBusiness.IsTokenRevoked(jti);
                Assert.True(isRevoked);
            }
        }

        [Fact]
        public async Task RevokeAllUserTokens_DoesNotAffectOtherUsers()
        {
            // Create token for first user
            var apiKey = "user1-key";
            var secret1 = "user1-secret";
            var hashedSecret1 = _tokenBusiness.HashApiSecret(secret1);
            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = hashedSecret1,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();
            var jwt1 = await _tokenBusiness.CreateToken(apiKey, secret1, expiration: 5);

            // Create token for other user
            var apiKey2 = "user2-key";
            var secret2 = "user2-secret";
            var hashedSecret2 = _tokenBusiness.HashApiSecret(secret2);
            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey2,
                Secret = hashedSecret2,
                UserId = uid2,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();
            var jwt2 = await _tokenBusiness.CreateToken(apiKey2, secret2, expiration: 5);

            // Act
            await _tokenBusiness.RevokeAllUserTokens(uid1);

            // Assert
            var handler = new JwtSecurityTokenHandler();

            var parsed1 = handler.ReadJwtToken(jwt1);
            var jti1 = parsed1.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            Assert.True(await _tokenBusiness.IsTokenRevoked(jti1));

            var parsed2 = handler.ReadJwtToken(jwt2);
            var jti2 = parsed2.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value;
            Assert.False(await _tokenBusiness.IsTokenRevoked(jti2));
        }

        #endregion

        #region GetApiKey Tests

        [Fact]
        public async Task GetApiKey_ReturnsKey_WhenExists()
        {
            var apiKey = "findMe";
            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey,
                Secret = "hashMe",
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            // Act
            var found = await _tokenBusiness.GetApiKey(apiKey);

            // Assert
            Assert.NotNull(found);
            Assert.Equal(apiKey, found!.Key);
            Assert.Equal(uid1, found.UserId);
        }

        public async Task GetApiKey_Fails_WhenNotExists()
        {
            var apiKey = "cantFindMe";

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.GetApiKey(apiKey));
            Assert.Contains("Api Keypair with key", ex.Message);
        }

        #endregion

        #region CreateApiKey Tests

        [Fact]
        public async Task CreateApiKey_PersistsRow_And_ReturnsDto_WithVerifiableHash()
        {
            // Act
            TokenResponseDto dto = await _tokenBusiness.CreateApiKey(uid1, clientId);

            // Assert - DTO populated
            Assert.False(string.IsNullOrWhiteSpace(dto.apiKey));
            Assert.False(string.IsNullOrWhiteSpace(dto.apiSecret));

            // Assert - Persisted row (secret is stored as HASH)
            var saved = Context.ApiKeys.SingleOrDefault(k => k.Key == dto.apiKey && k.UserId == uid1);
            Assert.NotNull(saved);
            Assert.False(string.IsNullOrWhiteSpace(saved!.Secret));
            Assert.Equal(applicationId, saved.ApplicationId);

            Assert.True(_tokenBusiness.VerifyApiSecret(dto.apiSecret, saved.Secret));

            // Verify they are NOT the same (one is plaintext, one is hash)
            Assert.NotEqual(dto.apiSecret, saved.Secret);
        }

        [Fact]
        public async Task CreateApiKey_Throws_WhenUserNotFound()
        {
            // Arrange
            UserContextStorage.Email = "nouser@example.com";

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.CreateApiKey(99999, clientId));
            Assert.Contains("User with id", ex.Message);
        }

        [Fact]
        public async Task CreateApiKey_Throws_WhenApplicationNotFound()
        {
            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.CreateApiKey(uid1, "nonexistent-client-id"));
            Assert.Contains("OAuth application", ex.Message);
        }

        [Fact]
        public async Task CreateApiKey_Throws_WhenApplicationArchived()
        {
            var app = Context.OauthApplications.Find(applicationId);
            app!.IsArchived = true;
            await Context.SaveChangesAsync();

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.CreateApiKey(uid1, clientId));
            Assert.Contains("archived", ex.Message);
        }

        #endregion

        #region GenerateServiceAccountApiKey Tests

        [Fact]
        public async Task GenerateServiceAccountApiKey_ReturnsKey_WhenAccountInOrgAndProject()
        {
            // Act
            var dto = await _tokenBusiness.GenerateServiceAccountApiKey(
                uid1, orgId, projectId, serviceAccountId);

            // Assert - DTO populated
            Assert.False(string.IsNullOrWhiteSpace(dto.apiKey));
            Assert.False(string.IsNullOrWhiteSpace(dto.apiSecret));

            // Assert - key persisted against the SERVICE ACCOUNT, not the caller
            var saved = Context.ApiKeys.SingleOrDefault(k => k.Key == dto.apiKey);
            Assert.NotNull(saved);
            Assert.Equal(serviceAccountId, saved!.UserId);
            Assert.True(_tokenBusiness.VerifyApiSecret(dto.apiSecret, saved.Secret));
        }

        [Fact]
        public async Task GenerateServiceAccountApiKey_Throws_WhenAccountNotInProject()
        {
            // Arrange - a project the service account is NOT a member of
            var otherProject = new Project { Name = "Other Project", OrganizationId = orgId };
            Context.Projects.Add(otherProject);
            await Context.SaveChangesAsync();

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.GenerateServiceAccountApiKey(
                    uid1, orgId, otherProject.Id, serviceAccountId));
            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerateServiceAccountApiKey_Throws_WhenAccountNotInOrganization()
        {
            // Arrange - an org the service account is NOT a member of
            var otherOrg = new Organization { Name = "Other Org" };
            Context.Organizations.Add(otherOrg);
            await Context.SaveChangesAsync();

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.GenerateServiceAccountApiKey(
                    uid1, otherOrg.Id, projectId, serviceAccountId));
        }

        [Fact]
        public async Task GenerateServiceAccountApiKey_Throws_WhenAccountIsNotServiceType()
        {
            // Arrange - a regular user with valid org/project memberships
            var regularUser = new User
            {
                Email = "regular@example.com",
                Name = "Regular User",
                AccountType = AccountType.Standard
            };
            Context.Users.Add(regularUser);
            await Context.SaveChangesAsync();

            Context.OrganizationUsers.Add(new OrganizationUser
            {
                OrganizationId = orgId,
                UserId = regularUser.Id
            });
            Context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = projectId,
                UserId = regularUser.Id
            });
            await Context.SaveChangesAsync();

            // Act & Assert - memberships are valid, but it's not a service account
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.GenerateServiceAccountApiKey(
                    uid1, orgId, projectId, regularUser.Id));
        }

        [Fact]
        public async Task GenerateServiceAccountApiKey_Throws_WhenAccountDoesNotExist()
        {
            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.GenerateServiceAccountApiKey(
                    uid1, orgId, projectId, serviceAccountId: 99999));
        }

        #endregion

        #region DeleteApiKey Tests

        [Fact]
        public async Task DeleteApiKey_RemovesRow_And_ReturnsTrue()
        {
            var key = "delete-me";
            Context.ApiKeys.Add(new ApiKey
            {
                Key = key,
                Secret = "sec",
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            // Act
            var ok = await _tokenBusiness.DeleteApiKey(uid1, key);

            // Assert
            Assert.True(ok);
            Assert.False(await Context.ApiKeys.AnyAsync(k => k.Key == key && k.UserId == uid1));
        }

        [Fact]
        public async Task DeleteApiKey_Throws_WhenNotFound()
        {
            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteApiKey(uid1, "nope"));

            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region DeleteServiceAccountApiKey Tests

        [Fact]
        public async Task DeleteServiceAccountApiKey_RemovesRow_And_ReturnsTrue()
        {
            // Arrange
            var key = "delete-service-key";
            Context.ApiKeys.Add(new ApiKey
            {
                Key = key,
                Secret = "sec",
                UserId = serviceAccountId
            });
            await Context.SaveChangesAsync();

            // Act
            var ok = await _tokenBusiness.DeleteServiceAccountApiKey(
                uid1, orgId, projectId, serviceAccountId, key);

            // Assert
            Assert.True(ok);
            Assert.False(await Context.ApiKeys.AnyAsync(k => k.Key == key && k.UserId == serviceAccountId));
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_DoesNotRemove_KeyBelongingToDifferentUser()
        {
            // Arrange - a key with the same value scoped to a different user should not be deletable here
            var key = "shared-key-name";
            Context.ApiKeys.Add(new ApiKey
            {
                Key = key,
                Secret = "sec",
                UserId = uid1
            });
            await Context.SaveChangesAsync();

            // Act & Assert - the key exists, but not on the service account, so it's "not found" from this method's view
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(uid1, orgId, projectId, serviceAccountId, key));
            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);

            Assert.True(await Context.ApiKeys.AnyAsync(k => k.Key == key && k.UserId == uid1));
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_Throws_WhenKeyNotFound()
        {
            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(uid1, orgId, projectId, serviceAccountId, "nope"));
            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_Throws_WhenAccountNotInProject()
        {
            // Arrange - a project the service account is NOT a member of
            var otherProject = new Project { Name = "Other Project", OrganizationId = orgId };
            Context.Projects.Add(otherProject);
            await Context.SaveChangesAsync();

            var key = "orphan-project-key";
            Context.ApiKeys.Add(new ApiKey { Key = key, Secret = "sec", UserId = serviceAccountId });
            await Context.SaveChangesAsync();

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(
                    uid1, orgId, otherProject.Id, serviceAccountId, key));
            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_Throws_WhenAccountNotInOrganization()
        {
            // Arrange - an org the service account is NOT a member of
            var otherOrg = new Organization { Name = "Other Org" };
            Context.Organizations.Add(otherOrg);
            await Context.SaveChangesAsync();

            var key = "orphan-org-key";
            Context.ApiKeys.Add(new ApiKey { Key = key, Secret = "sec", UserId = serviceAccountId });
            await Context.SaveChangesAsync();

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(
                    uid1, otherOrg.Id, projectId, serviceAccountId, key));
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_Throws_WhenAccountIsNotServiceType()
        {
            // Arrange - a regular user with valid org/project memberships
            var regularUser = new User
            {
                Email = "regular-delete@example.com",
                Name = "Regular User",
                AccountType = AccountType.Standard
            };
            Context.Users.Add(regularUser);
            await Context.SaveChangesAsync();

            Context.OrganizationUsers.Add(new OrganizationUser
            {
                OrganizationId = orgId,
                UserId = regularUser.Id
            });
            Context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = projectId,
                UserId = regularUser.Id
            });

            var key = "regular-user-key";
            Context.ApiKeys.Add(new ApiKey { Key = key, Secret = "sec", UserId = regularUser.Id });
            await Context.SaveChangesAsync();

            // Act & Assert - memberships are valid, but it's not a service account
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(
                    uid1, orgId, projectId, regularUser.Id, key));
        }

        [Fact]
        public async Task DeleteServiceAccountApiKey_Throws_WhenAccountDoesNotExist()
        {
            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _tokenBusiness.DeleteServiceAccountApiKey(
                    uid1, orgId, projectId, serviceAccountId: 99999, key: "whatever"));
        }

        #endregion

        #region Hash/Verify Tests

        [Fact]
        public async Task HashApiSecret_And_VerifyApiSecret_RoundTrip()
        {
            // Arrange
            var apiKey = "roundtrip-key";

            // Act
            var hash = _tokenBusiness.HashApiSecret(apiKey);

            // Assert
            Assert.True(_tokenBusiness.VerifyApiSecret(apiKey, hash));
            Assert.False(_tokenBusiness.VerifyApiSecret("wrong", hash));
        }

        #endregion

        #region GetAllUserKeys (V1 / Legacy) Tests

        [Fact]
        public async Task GetAllUserKeys_ReturnsOnlyKeys_ForUser()
        {
            Context.ApiKeys.AddRange(
                new ApiKey
                {
                    Key = "K1",
                    Secret = "s1",
                    UserId = uid1,
                    ApplicationId = applicationId
                },
                new ApiKey
                {
                    Key = "K2",
                    Secret = "s2",
                    UserId = uid1,
                    ApplicationId = applicationId
                },
                new ApiKey
                {
                    Key = "Z9",
                    Secret = "s9",
                    UserId = uid2,
                    ApplicationId = applicationId
                }
            );
            await Context.SaveChangesAsync();

            // Act
            var keys = await ((interfaces.ITokenBusiness)_tokenBusiness).GetAllUserKeys(uid1);

            // Assert
            Assert.Equal(3, keys.Count);
            Assert.Contains("K1", keys);
            Assert.Contains("K2", keys);
            Assert.Contains("api-key-123", keys); // application key
            Assert.DoesNotContain("Z9", keys);
        }

        #endregion

        #region GetAllUserKeysPaginated Tests

        private static PaginatedRequestDto DefaultPagination(int pageNumber = 1, int pageSize = 100)
        {
            return new PaginatedRequestDto
            {
                PageNumber = pageNumber,
                PageSize = pageSize
            };
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_ReturnsOnlyKeys_ForUser()
        {
            // Arrange
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "K1", Secret = "s1", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "K2", Secret = "s2", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "Z9", Secret = "s9", UserId = uid2, ApplicationId = applicationId }
            );
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, DefaultPagination());

            // Assert - baseline "api-key-123" + K1 + K2 = 3, Z9 belongs to uid2
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(3, result.Items.Count);
            Assert.Contains("K1", result.Items);
            Assert.Contains("K2", result.Items);
            Assert.Contains("api-key-123", result.Items);
            Assert.DoesNotContain("Z9", result.Items);
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_NeverReturnsSecret()
        {
            // Arrange
            Context.ApiKeys.Add(
                new ApiKey { Key = "K1", Secret = "super-secret-value", UserId = uid1, ApplicationId = applicationId });
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, DefaultPagination());

            // Assert - Items is List<string> of keys only; secret values must never surface
            Assert.All(result.Items, key => Assert.DoesNotContain("secret", key, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_NoKeysForUser_ReturnsEmptyPaginatedResponse()
        {
            // Act - uid2 has no keys in this test's arrange
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid2, DefaultPagination());

            // Assert
            Assert.NotNull(result);
            Assert.Empty(result.Items);
            Assert.Equal(0, result.TotalCount);
            Assert.Equal(1, result.PageNumber);
            Assert.Equal(100, result.PageSize);
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_Paginates_Correctly()
        {
            // Arrange - baseline "api-key-123" + K1..K3 = 4 total for uid1
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "K1", Secret = "s1", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "K2", Secret = "s2", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "K3", Secret = "s3", UserId = uid1, ApplicationId = applicationId }
            );
            await Context.SaveChangesAsync();

            var pageOne = DefaultPagination(pageNumber: 1, pageSize: 3);
            var pageTwo = DefaultPagination(pageNumber: 2, pageSize: 3);

            // Act
            var firstPage = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, pageOne);
            var secondPage = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, pageTwo);

            // Assert
            Assert.Equal(4, firstPage.TotalCount);
            Assert.Equal(3, firstPage.Items.Count);
            Assert.Equal(4, secondPage.TotalCount);
            Assert.Single(secondPage.Items);

            // No overlap between pages
            var firstPageSet = firstPage.Items.ToHashSet();
            var secondPageSet = secondPage.Items.ToHashSet();
            Assert.Empty(firstPageSet.Intersect(secondPageSet));
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_PageSizeNegativeOne_ReturnsAllKeys_IgnoringPageNumber()
        {
            // Arrange - baseline "api-key-123" + K1, K2 = 3 total for uid1
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "K1", Secret = "s1", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "K2", Secret = "s2", UserId = uid1, ApplicationId = applicationId }
            );
            await Context.SaveChangesAsync();

            var sentinel = DefaultPagination(pageNumber: 5, pageSize: -1);

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, sentinel);

            // Assert - PageNumber is ignored entirely, every matching key comes back on "page 1"
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(3, result.Items.Count);
            Assert.Equal(1, result.PageNumber);
            Assert.Equal(3, result.PageSize);
            Assert.Contains("K1", result.Items);
            Assert.Contains("K2", result.Items);
        }

        [Fact]
        public async Task GetAllUserKeysPaginated_PageSizeZero_ReturnsEmptyItems_ButAccurateTotalCount()
        {
            // Arrange - baseline "api-key-123" + K1, K2 = 3 total for uid1
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "K1", Secret = "s1", UserId = uid1, ApplicationId = applicationId },
                new ApiKey { Key = "K2", Secret = "s2", UserId = uid1, ApplicationId = applicationId }
            );
            await Context.SaveChangesAsync();

            var zeroSize = DefaultPagination(pageNumber: 1, pageSize: 0);

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllUserKeysPaginated(uid1, zeroSize);

            // Assert
            Assert.Empty(result.Items);
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(1, result.PageNumber);
            Assert.Equal(0, result.PageSize);
        }

        #endregion

        #region GetAllServiceAccountKeysPaginated Tests

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_ReturnsOnlyKeys_ForThatServiceAccount()
        {
            // Arrange - keys on the target service account, plus a key on a different user, both in the DB
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "SA1", Secret = "s1", UserId = serviceAccountId },
                new ApiKey { Key = "SA2", Secret = "s2", UserId = serviceAccountId }
            );
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, DefaultPagination());

            // Assert - only the target service account's keys come back; uid1's baseline "api-key-123" is excluded
            Assert.Equal(2, result.TotalCount);
            Assert.Contains("SA1", result.Items);
            Assert.Contains("SA2", result.Items);
            Assert.DoesNotContain("api-key-123", result.Items);
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_ExcludesKeys_BelongingToOtherServiceAccounts()
        {
            // Arrange - a second service account in the same org/project, with its own key
            var otherServiceAccount = new User
            {
                Email = "svc2@example.com",
                Name = "Other Service Account",
                AccountType = AccountType.Service
            };
            Context.Users.Add(otherServiceAccount);
            await Context.SaveChangesAsync();

            Context.OrganizationUsers.Add(new OrganizationUser { OrganizationId = orgId, UserId = otherServiceAccount.Id });
            Context.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = otherServiceAccount.Id });
            Context.ApiKeys.Add(new ApiKey { Key = "OTHER-SA", Secret = "s1", UserId = otherServiceAccount.Id });
            Context.ApiKeys.Add(new ApiKey { Key = "SA1", Secret = "s2", UserId = serviceAccountId });
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, DefaultPagination());

            // Assert - only the requested service account's key, not the sibling account's
            Assert.Equal(1, result.TotalCount);
            Assert.Contains("SA1", result.Items);
            Assert.DoesNotContain("OTHER-SA", result.Items);
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_NeverReturnsSecret()
        {
            // Arrange
            Context.ApiKeys.Add(
                new ApiKey { Key = "SA1", Secret = "super-secret-value", UserId = serviceAccountId });
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, DefaultPagination());

            // Assert - Items is List<string> of keys only; secret values must never surface
            Assert.All(result.Items, key => Assert.DoesNotContain("secret", key, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_Throws_WhenAccountNotInProject()
        {
            // Arrange - a project the service account is NOT a member of
            var otherProject = new Project { Name = "Other Project", OrganizationId = orgId };
            Context.Projects.Add(otherProject);
            await Context.SaveChangesAsync();

            // Act & Assert
            var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                ((interfaces.ITokenBusiness)_tokenBusiness).GetAllServiceAccountKeysPaginated(
                    orgId, otherProject.Id, serviceAccountId, DefaultPagination()));
            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_Throws_WhenAccountNotInOrganization()
        {
            // Arrange - an org the service account is NOT a member of
            var otherOrg = new Organization { Name = "Other Org" };
            Context.Organizations.Add(otherOrg);
            await Context.SaveChangesAsync();

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                ((interfaces.ITokenBusiness)_tokenBusiness).GetAllServiceAccountKeysPaginated(
                    otherOrg.Id, projectId, serviceAccountId, DefaultPagination()));
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_Throws_WhenAccountIsNotServiceType()
        {
            // Arrange - a regular user with valid org/project memberships
            var regularUser = new User
            {
                Email = "regular-getall@example.com",
                Name = "Regular User",
                AccountType = AccountType.Standard
            };
            Context.Users.Add(regularUser);
            await Context.SaveChangesAsync();

            Context.OrganizationUsers.Add(new OrganizationUser
            {
                OrganizationId = orgId,
                UserId = regularUser.Id
            });
            Context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = projectId,
                UserId = regularUser.Id
            });
            await Context.SaveChangesAsync();

            // Act & Assert - memberships are valid, but it's not a service account
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                ((interfaces.ITokenBusiness)_tokenBusiness).GetAllServiceAccountKeysPaginated(
                    orgId, projectId, regularUser.Id, DefaultPagination()));
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_Throws_WhenAccountDoesNotExist()
        {
            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                ((interfaces.ITokenBusiness)_tokenBusiness).GetAllServiceAccountKeysPaginated(
                    orgId, projectId, serviceAccountId: 99999, paginatedRequestDto: DefaultPagination()));
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_NoKeys_ReturnsEmptyPaginatedResponse()
        {
            // Act - the seeded service account has no keys in this test's arrange
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, DefaultPagination());

            // Assert
            Assert.NotNull(result);
            Assert.Empty(result.Items);
            Assert.Equal(0, result.TotalCount);
            Assert.Equal(1, result.PageNumber);
            Assert.Equal(100, result.PageSize);
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_Paginates_Correctly()
        {
            // Arrange - 4 keys total for the seeded service account
            Context.ApiKeys.AddRange(
                new ApiKey { Key = "SA1", Secret = "s1", UserId = serviceAccountId },
                new ApiKey { Key = "SA2", Secret = "s2", UserId = serviceAccountId },
                new ApiKey { Key = "SA3", Secret = "s3", UserId = serviceAccountId },
                new ApiKey { Key = "SA4", Secret = "s4", UserId = serviceAccountId }
            );
            await Context.SaveChangesAsync();

            var pageOne = DefaultPagination(pageNumber: 1, pageSize: 3);
            var pageTwo = DefaultPagination(pageNumber: 2, pageSize: 3);

            // Act
            var firstPage = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, pageOne);
            var secondPage = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, pageTwo);

            // Assert
            Assert.Equal(4, firstPage.TotalCount);
            Assert.Equal(3, firstPage.Items.Count);
            Assert.Equal(4, secondPage.TotalCount);
            Assert.Single(secondPage.Items);

            // No overlap between pages
            var firstPageSet = firstPage.Items.ToHashSet();
            var secondPageSet = secondPage.Items.ToHashSet();
            Assert.Empty(firstPageSet.Intersect(secondPageSet));
        }

        [Fact]
        public async Task GetAllServiceAccountKeysPaginated_OrdersByAscendingId()
        {
            // Arrange - add keys out of Id order isn't possible directly, but insertion order == Id order here;
            // assert the returned order matches ascending Id rather than insertion/string order.
            var third = new ApiKey { Key = "SA-C", Secret = "s3", UserId = serviceAccountId };
            var first = new ApiKey { Key = "SA-A", Secret = "s1", UserId = serviceAccountId };
            var second = new ApiKey { Key = "SA-B", Secret = "s2", UserId = serviceAccountId };
            Context.ApiKeys.Add(third);
            await Context.SaveChangesAsync();
            Context.ApiKeys.Add(first);
            await Context.SaveChangesAsync();
            Context.ApiKeys.Add(second);
            await Context.SaveChangesAsync();

            // Act
            var result = await ((interfaces.ITokenBusiness)_tokenBusiness)
                .GetAllServiceAccountKeysPaginated(orgId, projectId, serviceAccountId, DefaultPagination());

            // Assert - ordered by Id ascending (insertion order), not by key string
            var expectedOrder = new[] { third.Key, first.Key, second.Key };
            Assert.Equal(expectedOrder, result.Items);
        }

        #endregion

        # region Helper Methods

        // Helper methods (copied directly from OauthApplicationBusiness)
        private string GenerateClientId()
        {
            var bytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            var base64 = Convert.ToBase64String(bytes);
            return base64.Replace("+", "-").Replace("/", "_").Replace("=", "");
        }

        private string GenerateClientSecret()
        {
            var bytes = new byte[64];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            var base64 = Convert.ToBase64String(bytes);
            return base64.Replace("+", "-").Replace("/", "_").Replace("=", "");
        }

        private string HashSecret(string secret)
        {
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                var salt = new byte[32];
                rng.GetBytes(salt);

                using (var pbkdf2 = new System.Security.Cryptography.Rfc2898DeriveBytes(
                   secret,
                   salt,
                   100000,
                   System.Security.Cryptography.HashAlgorithmName.SHA256))
                {
                    var hash = pbkdf2.GetBytes(32);
                    var saltBase64 = Convert.ToBase64String(salt);
                    var hashBase64 = Convert.ToBase64String(hash);
                    return $"{saltBase64}:{hashBase64}";
                }
            }
        }

        // Helpers copied from TokenBusiness
        private string HashToken(string jti)
        {
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashBytes = sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(jti));
            return Convert.ToBase64String(hashBytes);
        }

        public string HashApiSecret(string apiKey)
        {
            return BCrypt.Net.BCrypt.HashPassword(apiKey, workFactor: 12);
        }

        #endregion

        protected override async Task SeedTestDataAsync()
        {
            await base.SeedTestDataAsync();

            // Create test users
            var user = new User
            {
                Email = "tester@example.com",
                Name = "Test User"
            };
            Context.Users.Add(user);

            var otherUser = new User
            {
                Email = "other@example.com",
                Name = "Other User"
            };
            Context.Users.Add(otherUser);
            await Context.SaveChangesAsync();

            uid1 = user.Id;
            uid2 = otherUser.Id;
            userEmail = user.Email;
            UserContextStorage.Email = userEmail;

            // Create OAuth application DIRECTLY (copied logic from OauthApplicationBusiness)
            clientId = GenerateClientId();
            var clientSecret = GenerateClientSecret();
            var clientSecretHash = HashSecret(clientSecret);

            var oauthApp = new OauthApplication
            {
                Name = "Test OAuth Application",
                Description = "Test application for token tests",
                ClientId = clientId,
                ClientSecretHash = clientSecretHash,
                CallbackUrl = "https://example.com/callback",
                BaseUrl = "https://example.com",
                AppOwnerEmail = userEmail,
                LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
                LastUpdatedBy = uid1,
                IsArchived = false
            };

            Context.OauthApplications.Add(oauthApp);
            await Context.SaveChangesAsync();
            applicationId = oauthApp.Id;

            // Create API Key and Secret
            apiKey1 = "api-key-123";
            plaintextSecret1 = "my-plaintext-secret";

            // Store the HASHED secret in the database
            hashedSecret1 = HashApiSecret(plaintextSecret1);
            Context.ApiKeys.Add(new ApiKey
            {
                Key = apiKey1,
                Secret = hashedSecret1,
                UserId = uid1,
                ApplicationId = applicationId
            });
            await Context.SaveChangesAsync();

            // --- Service account test data ---

            // Create org and project
            var org = new Organization { Name = "SA Test Org" };
            Context.Organizations.Add(org);
            await Context.SaveChangesAsync();
            orgId = org.Id;

            var project = new Project { Name = "SA Test Project", OrganizationId = orgId };
            Context.Projects.Add(project);
            await Context.SaveChangesAsync();
            projectId = project.Id;

            // Create service account user
            var serviceAccount = new User
            {
                Email = "svc@example.com",
                Name = "Service Account",
                AccountType = AccountType.Service
            };
            Context.Users.Add(serviceAccount);
            await Context.SaveChangesAsync();
            serviceAccountId = serviceAccount.Id;

            // Add memberships to org and project
            Context.OrganizationUsers.Add(new OrganizationUser
            {
                OrganizationId = orgId,
                UserId = serviceAccountId
            });
            Context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = projectId,
                UserId = serviceAccountId
            });
            await Context.SaveChangesAsync();

            // Set the JWT signing secret environment variable
            Environment.SetEnvironmentVariable("JWT_SECRET_KEY", "test-jwt-secret-key-min-32-chars");
        }
    }
}
