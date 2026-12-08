using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace  Open_Stream.Models;

// NativeAOT-friendly serializers: register every API payload used at runtime so JSON
// serialization does not depend on reflection-based type discovery.
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(StremioLoginRequest))]
[JsonSerializable(typeof(StremioAuthenticatedRequest))]
[JsonSerializable(typeof(StremioAddonCollectionRequest))]
[JsonSerializable(typeof(StremioAddonCollectionSetRequest))]
[JsonSerializable(typeof(StremioDatastoreRequest))]
[JsonSerializable(typeof(StremioDatastoreEnvelope))]
[JsonSerializable(typeof(List<StremioLibraryItem>))]
[JsonSerializable(typeof(StremioLoginEnvelope))]
[JsonSerializable(typeof(StremioFacebookCredentialsEnvelope))]
[JsonSerializable(typeof(StremioUserEnvelope))]
[JsonSerializable(typeof(StremioApiEnvelope))]
[JsonSerializable(typeof(StremioAddonCollectionEnvelope))]
[JsonSerializable(typeof(AddonManifest))]
[JsonSerializable(typeof(CatalogResponse))]
[JsonSerializable(typeof(MetaResponse))]
[JsonSerializable(typeof(StreamResponse))]
[JsonSerializable(typeof(StremioTorrentCreateRequest))]
[JsonSerializable(typeof(List<MetaItem>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(WatchProgress))]
[JsonSerializable(typeof(AccountLibrary))]
internal sealed partial class StremioJsonContext : JsonSerializerContext;
