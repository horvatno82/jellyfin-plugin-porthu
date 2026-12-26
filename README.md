# Port.hu Metadata Provider for Jellyfin

A custom Jellyfin plugin that integrates Hungarian movie metadata from **Port.hu** into Jellyfin's movie library.

## Overview

Port.hu is a Hungarian entertainment and movie information website. This plugin provides an additional metadata source for Jellyfin, helping users enrich their movie collections with Hungarian-language information.

The plugin is currently developed and tested for **Jellyfin 12.4** using **.NET 10**.

## Features

- Search for movies using Hungarian or original titles.
- Retrieve Hungarian movie titles and descriptions.
- Retrieve release years, genres, and runtimes.
- Retrieve cast and director information when available.
- Retrieve movie artwork when available.
- Integrate with Jellyfin's movie identification workflow.
- Work alongside other installed metadata providers.

## Project structure

| File | Purpose |
|---|---|
| `Plugin.cs` | Plugin identity and initialization |
| `PluginConfiguration.cs` | Plugin configuration model |
| `MovieProvider.cs` | Jellyfin movie metadata provider |
| `PortHuClient.cs` | Port.hu search and metadata retrieval |
| `Jellyfin.Plugin.PortHu.csproj` | .NET project and Jellyfin dependencies |

## Requirements

- Jellyfin 12.4
- .NET 10 SDK for building
- Network access to Port.hu

## Building

From the project directory:

```bash
dotnet restore
dotnet build -c Release
```

The compiled plugin DLL is generated in:

```text
bin/Release/net10.0/
```

## Installation

1. Back up any existing version of the plugin.
2. Stop the Jellyfin service.
3. Copy the compiled plugin DLL into its dedicated directory under Jellyfin's plugins folder.
4. Ensure the plugin files have appropriate permissions.
5. Restart Jellyfin.
6. Confirm that **Port.hu Metadata** appears under Dashboard → Plugins.

## Usage

1. Open Jellyfin's Dashboard.
2. Navigate to Libraries and select a movie library.
3. Enable Port.hu in the metadata downloader settings if available.
4. Save the library settings.
5. Open a movie and select **Identify**.
6. Search using the Hungarian movie title.

## Validation

Initial development testing included:

- Movie search and metadata retrieval for *Mátrix (1999)*.
- Port.hu movie identifier `7241`.
- Metadata parsing for runtime, genre, cast, directors, and synopsis.
- Successful plugin compilation and loading.
- Manual testing through Jellyfin's movie identification interface.

## Current status

**Development / personal use**

The plugin is functional in the author's Jellyfin environment. Further testing, error handling, and compatibility validation may be required.

## Future improvements

- Improve search matching and title normalization.
- Add more robust handling of unavailable metadata.
- Expand integration testing.
- Improve logging and diagnostics.
- Evaluate support for additional Jellyfin versions.

## Disclaimer

This is an independent, unofficial project and is not affiliated with or endorsed by Port.hu or the Jellyfin project.

Metadata and images remain subject to their respective owners' rights and applicable terms of use.

## Repository visibility

This repository is intended for private source control, development history, and backup.
