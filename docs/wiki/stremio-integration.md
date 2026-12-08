# Stremio integration

## Account flow

Open Stream is an independent client that connects to an existing Stremio account. `StremioAccountClient` supports email/password authentication, a Facebook login flow, session restoration, and user retrieval. Its source documents Windows Credential Locker storage for session secrets.

The UI can direct new users to the official Stremio registration page, then lets them return to sign in.

## Add-ons and discovery

`StremioAddonClient` reads a configured add-on manifest and requests catalog, metadata, and stream resources. `MainPage` attempts saved-session restoration and can synchronize account add-ons. `DetailsPage` requests metadata to enrich catalog items, selects the movie or episode video identifier, then requests provider streams.

Provider results can arrive progressively. The details page filters candidates through playback support checks, deduplicates streams, and surfaces stream-quality information where available.

## Playback preparation

`StreamResolver` classifies stream sources before playback. For torrent streams, `StremioStreamingServiceClient` can communicate with a configured Stremio Streaming Server to prepare a playback URL. The player then probes and opens the selected source through the native media player.

Availability is not guaranteed: providers, networks, playback-service configuration, and source format all affect results.