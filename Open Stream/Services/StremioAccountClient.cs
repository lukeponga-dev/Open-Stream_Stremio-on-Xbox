using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Open_Stream.Models;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Open_Stream.Services;

/// <summary>Handles Stremio account authentication, profile requests, and add-on collection sync.</summary>
/// <remarks>Session secrets are kept in the Windows credential vault; only the account email is stored in local settings.</remarks>
public sealed class StremioAccountClient
{
    private const string CredentialResource = "StremioXboxPrototype.Session";
    private const string AccountEmailKey = "StremioAccountEmail";
    private static readonly Uri ApiRoot = new("https://api.strem.io/api/");
    private static readonly Uri StremioWebRoot = new("https://www.strem.io/");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>
    /// Authenticate the account using the supplied credentials.
    /// </summary>
    public async Task<StremioLoginResult> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var request = new StremioLoginRequest { Email = email.Trim(), Password = password, Facebook = false };
        return await AuthenticateAsync(request, cancellationToken);
    }

    /// <summary>
    /// Create facebook login attempt.
    /// </summary>
    public StremioFacebookLoginAttempt CreateFacebookLoginAttempt()
    {
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        return new StremioFacebookLoginAttempt(state, new Uri(StremioWebRoot, $"login-fb/{state}"));
    }

    /// <summary>
    /// Complete facebook login asynchronously.
    /// </summary>
    public async Task<StremioLoginResult> CompleteFacebookLoginAsync(string state,
        CancellationToken cancellationToken = default)
    {
        if (state.Length != 32 || state.Any(character => !Uri.IsHexDigit(character)))
            throw new ArgumentException("Invalid Facebook login state.", nameof(state));

        var credentialsUri = new Uri(StremioWebRoot, $"login-fb-get-acc/{state}");
        for (var attempt = 0; attempt < 120; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await Http.GetAsync(credentialsUri, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
                    var envelope = JsonSerializer.Deserialize(responseJson,
                        StremioJsonContext.Default.StremioFacebookCredentialsEnvelope);
                    if (!string.IsNullOrWhiteSpace(envelope?.User?.Email) &&
                        !string.IsNullOrWhiteSpace(envelope.User.LoginToken))
                    {
                        var request = new StremioLoginRequest
                        {
                            Email = envelope.User.Email,
                            Password = envelope.User.LoginToken,
                            Facebook = true
                        };
                        return await AuthenticateAsync(request, cancellationToken);
                    }
                }
            }
            catch (HttpRequestException) when (attempt < 119)
            {
                // The official flow treats an unavailable credential response as
                // pending while the user finishes Facebook authentication.
            }
            catch (JsonException) when (attempt < 119)
            {
                // The endpoint may not return its final user payload until ready.
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        throw new TimeoutException("Facebook sign-in was not completed within two minutes.");
    }

    /// <summary>
    /// Authenticate asynchronously.
    /// </summary>
    private static async Task<StremioLoginResult> AuthenticateAsync(StremioLoginRequest request,
        CancellationToken cancellationToken)
    {
        var envelope = await PostAsync("login", request, StremioJsonContext.Default.StremioLoginRequest,
            StremioJsonContext.Default.StremioLoginEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
        if (envelope.Result is null || string.IsNullOrWhiteSpace(envelope.Result.AuthKey))
            throw new InvalidDataException("Stremio login returned no session.");
        SaveSession(envelope.Result.User?.Email ?? request.Email, envelope.Result.AuthKey);
        return envelope.Result;
    }

    /// <summary>
    /// Get user asynchronously.
    /// </summary>
    public async Task<StremioUser> GetUserAsync(string authKey, CancellationToken cancellationToken = default)
    {
        var request = new StremioAuthenticatedRequest { AuthKey = authKey };
        var envelope = await PostAsync("getUser", request, StremioJsonContext.Default.StremioAuthenticatedRequest,
            StremioJsonContext.Default.StremioUserEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
        if (envelope.Result is null || string.IsNullOrWhiteSpace(envelope.Result.Id))
            throw new InvalidDataException("Stremio returned an invalid user profile.");
        return envelope.Result;
    }

    /// <summary>
    /// Attempt to restore a previously saved account session.
    /// </summary>
    public async Task<StremioAccountSession?> RestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        var session = TryGetSession();
        if (session is null) return null;

        try
        {
            var user = await GetUserAsync(session.AuthKey, cancellationToken);
            var email = string.IsNullOrWhiteSpace(user.Email) ? session.Email : user.Email;
            if (!string.Equals(email, session.Email, StringComparison.OrdinalIgnoreCase))
                SaveSession(email, session.AuthKey);
            return new StremioAccountSession(email, session.AuthKey, user);
        }
        catch (StremioApiException exception) when (exception.IsAuthenticationFailure)
        {
            ClearSession();
            return null;
        }
    }

    /// <summary>
    /// Get addon collection asynchronously.
    /// </summary>
    public async Task<IReadOnlyList<StremioAddonDescriptor>> GetAddonCollectionAsync(string authKey, CancellationToken cancellationToken = default)
    {
        var request = new StremioAddonCollectionRequest { AuthKey = authKey };
        var envelope = await PostAsync("addonCollectionGet", request,
            StremioJsonContext.Default.StremioAddonCollectionRequest,
            StremioJsonContext.Default.StremioAddonCollectionEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
        if (envelope.Result is null) throw new InvalidDataException("Stremio add-on collection returned no result.");
        return envelope.Result.Addons;
    }

    /// <summary>
    /// Set addon collection asynchronously.
    /// </summary>
    public async Task SetAddonCollectionAsync(string authKey, IReadOnlyList<StremioAddonDescriptor> addons,
        CancellationToken cancellationToken = default)
    {
        var request = new StremioAddonCollectionSetRequest { AuthKey = authKey, Addons = addons.ToList() };
        var envelope = await PostAsync("addonCollectionSet", request,
            StremioJsonContext.Default.StremioAddonCollectionSetRequest,
            StremioJsonContext.Default.StremioApiEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
    }

    /// <summary>
    /// Get library asynchronously.
    /// </summary>
    public async Task<IReadOnlyList<StremioLibraryItem>> GetLibraryAsync(string authKey,
        CancellationToken cancellationToken = default)
    {
        var request = new StremioDatastoreRequest { AuthKey = authKey, Collection = "libraryItem", All = true };
        var envelope = await PostAsync("datastoreGet", request,
            StremioJsonContext.Default.StremioDatastoreRequest,
            StremioJsonContext.Default.StremioDatastoreEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
        if (envelope.Result is not JsonElement result || result.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return Array.Empty<StremioLibraryItem>();

        JsonElement items = result;
        if (result.ValueKind == JsonValueKind.Object)
        {
            if (result.TryGetProperty("items", out var itemsElement)) items = itemsElement;
            else if (result.TryGetProperty("data", out var dataElement)) items = dataElement;
        }
        if (items.ValueKind != JsonValueKind.Array) return Array.Empty<StremioLibraryItem>();
        return JsonSerializer.Deserialize(items.GetRawText(), StremioJsonContext.Default.ListStremioLibraryItem)
            ?? new List<StremioLibraryItem>();
    }

    /// <summary>
    /// Put library changes asynchronously.
    /// </summary>
    public async Task PutLibraryChangesAsync(string authKey, IReadOnlyList<StremioLibraryItem> changes,
        CancellationToken cancellationToken = default)
    {
        if (changes.Count == 0) return;
        var request = new StremioDatastoreRequest
        {
            AuthKey = authKey,
            Collection = "libraryItem",
            Changes = changes.ToList()
        };
        var envelope = await PostAsync("datastorePut", request,
            StremioJsonContext.Default.StremioDatastoreRequest,
            StremioJsonContext.Default.StremioDatastoreEnvelope, cancellationToken);
        ThrowIfApiError(envelope.Error);
    }

    /// <summary>
    /// End the authenticated account session.
    /// </summary>
    public async Task LogoutAsync(string authKey, CancellationToken cancellationToken = default)
    {
        try
        {
            var request = new StremioAuthenticatedRequest { AuthKey = authKey };
            var envelope = await PostAsync("logout", request, StremioJsonContext.Default.StremioAuthenticatedRequest,
                StremioJsonContext.Default.StremioApiEnvelope, cancellationToken);
            ThrowIfApiError(envelope.Error);
        }
        finally { ClearSession(); }
    }

    /// <summary>
    /// Try get session.
    /// </summary>
    public StremioAccountSession? TryGetSession()
    {
        try
        {
            var email = ApplicationData.Current.LocalSettings.Values[AccountEmailKey] as string;
            if (string.IsNullOrWhiteSpace(email)) return null;

            var credential = new PasswordVault().Retrieve(CredentialResource, email);
            credential.RetrievePassword();
            return new StremioAccountSession(email, credential.Password);
        }
        catch (Exception exception) when (IsCredentialStorageUnavailable(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// Persist account session credentials.
    /// </summary>
    private static void SaveSession(string email, string authKey)
    {
        ClearSession();
        try
        {
            new PasswordVault().Add(new PasswordCredential(CredentialResource, email, authKey));
            ApplicationData.Current.LocalSettings.Values[AccountEmailKey] = email;
        }
        catch (Exception exception) when (IsCredentialStorageUnavailable(exception))
        {
            // Authentication has already succeeded remotely. Keep login usable
            // when the device vault is unavailable, but don't leave a stale
            // email setting that could be mistaken for a restorable session.
            try { ApplicationData.Current.LocalSettings.Values.Remove(AccountEmailKey); }
            catch (Exception settingsException) when (IsCredentialStorageUnavailable(settingsException)) { }
            DiagnosticsService.Current.Warn("account",
                "Signed in successfully, but Windows could not securely save this session. You may need to sign in again.");
        }
    }

    /// <summary>
    /// Remove locally stored session credentials.
    /// </summary>
    private static void ClearSession()
    {
        try
        {
            var vault = new PasswordVault();
            foreach (var credential in vault.FindAllByResource(CredentialResource))
                vault.Remove(credential);
        }
        catch (Exception exception) when (IsCredentialStorageUnavailable(exception)) { }

        try { ApplicationData.Current.LocalSettings.Values.Remove(AccountEmailKey); }
        catch (Exception exception) when (IsCredentialStorageUnavailable(exception)) { }
    }

    /// <summary>
    /// Is credential storage unavailable.
    /// </summary>
    private static bool IsCredentialStorageUnavailable(Exception exception) =>
        exception is System.Runtime.InteropServices.COMException or
            UnauthorizedAccessException or InvalidOperationException;

    private static async Task<TResponse> PostAsync<TRequest, TResponse>(string method, TRequest request,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(request, requestType);
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await Http.PostAsync(new Uri(ApiRoot, method), body, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Stremio API returned HTTP {(int)response.StatusCode}.");
        return JsonSerializer.Deserialize(responseJson, responseType)
               ?? throw new InvalidDataException("Stremio API returned an empty response.");
    }

    /// <summary>
    /// Throw if api error.
    /// </summary>
    private static void ThrowIfApiError(JsonElement? error)
    {
        if (error is null || error.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return;
        var value = error.Value;
        var message = value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.ValueKind == JsonValueKind.Object && value.TryGetProperty("message", out var messageElement)
                ? messageElement.GetString()
                : null;
        var code = value.ValueKind == JsonValueKind.Object && value.TryGetProperty("code", out var codeElement)
            ? codeElement.ToString()
            : null;
        throw new StremioApiException(message ?? "Stremio API request failed.", code);
    }
}

public sealed class StremioApiException : Exception
{
    /// <summary>
    /// Create an API exception with a message and optional provider error code.
    /// </summary>
    public StremioApiException(string message, string? code) : base(message) => Code = code;

    public string? Code { get; }

    public bool IsAuthenticationFailure
    {
        get
        {
            var value = $"{Code} {Message}".ToLowerInvariant();
            return value.Contains("auth") || value.Contains("session") || value.Contains("unauthorized") ||
                   value.Contains("login") || value.Contains("user required");
        }
    }
}
