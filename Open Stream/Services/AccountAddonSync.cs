using Open_Stream.Models;
using Open_Stream.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Open_Stream.Services;

internal static class AccountAddonSync
{
    /// <summary>
    /// Synchronize the account collection with the remote service.
    /// </summary>
    public static async Task<int> SyncAsync(StremioAccountClient accountClient,
        StremioAddonClient addonClient, string accountId, string authKey, CancellationToken cancellationToken)
    {
        var descriptors = (await accountClient.GetAddonCollectionAsync(authKey, cancellationToken)).ToList();
        var removedUrls = PrototypeSettings.GetRemovedAddonUrls(accountId);
        var changed = descriptors.RemoveAll(item => removedUrls.Contains(item.TransportUrl.TrimEnd('/'))) > 0;
        var urls = descriptors.Select(item => item.TransportUrl.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var addon in PrototypeSettings.GetStreamAddons(accountId))
        {
            var url = addon.ManifestUri.AbsoluteUri;
            if (removedUrls.Contains(url.TrimEnd('/')) || !urls.Add(url.TrimEnd('/'))) continue;
            var manifest = await addonClient.GetManifestAsync(addon.ManifestUri, cancellationToken);
            descriptors.Add(new StremioAddonDescriptor { Manifest = manifest, TransportUrl = url });
            changed = true;
        }

        var streamAddons = new List<AddonEndpoint>();
        foreach (var descriptor in descriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(descriptor.TransportUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                continue;
            var manifest = descriptor.Manifest ?? await addonClient.GetManifestAsync(uri, cancellationToken);
            var hasStreamResource = manifest.Resources.Any(resource =>
                resource.ValueKind == System.Text.Json.JsonValueKind.String && resource.GetString() == "stream" ||
                resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                resource.TryGetProperty("name", out var name) && name.GetString() == "stream");
            if (hasStreamResource) streamAddons.Add(new AddonEndpoint(manifest.Name, uri));
        }

        if (changed)
            await accountClient.SetAddonCollectionAsync(authKey, descriptors, cancellationToken);

        PrototypeSettings.SetStreamAddons(streamAddons, accountId);
        PrototypeSettings.ClearRemovedAddons(accountId);

        return streamAddons.Count;
    }
}
