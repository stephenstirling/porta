# Search inside archives with Arca

Porta can search the file names and folder paths stored inside Arca's local archive catalog. Arca remains responsible for detecting and reading archive formats; Porta opens the catalog read-only and never parses or extracts archives itself.

## Set up the catalog

In Arca, open **Options › Search inside archives…**, add the folders that hold your archives and choose **Update now**. Arca keeps the catalog up to date when it starts (at most every 6 hours). From a script, Arca's `--index-archives` command creates or updates the catalog. Porta's default catalog location is:

```text
%LOCALAPPDATA%\Arca\catalog.db
```

For example, from PowerShell (replace the Arca.exe path and archive folders with the locations on this PC):

```powershell
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Arca" | Out-Null
& "C:\Path\To\Arca\Arca.exe" --index-archives "$env:LOCALAPPDATA\Arca\catalog.db" "D:\Archives" "E:\Photos"
```

Run the command again after adding, removing, or changing archives. Arca incrementally skips unchanged archives and removes stale records after a complete scan. The indexer does not extract archive contents.

## Enable Porta search

In Porta, open Porta's settings (the sliders button), go to **Search this PC** and turn on **Search inside archives**. Type at least two characters from an entry name, internal folder path, or archive name. Matching entries appear under **Inside archives**. Selecting a result opens its containing archive with the Windows default application for that archive type.

If the catalog does not exist yet, or Arca has not indexed any matching archives, Porta simply shows no archive results. Archive search is local and does not send queries or file names over the network.

The catalog location is currently fixed to the default path above. The search provider opens the SQLite database read-only and applies a short query timeout so a missing or busy catalog cannot stall the Start menu.
