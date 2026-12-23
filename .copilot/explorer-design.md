# Au File Explorer: first full Windows release

Status: reviewed and approved by the maintainer. The [implementation plan](plan.md) calls for separate reviews of the indexing strategy and semantic model before either is implemented.

## What makes the application worth switching to

A standalone, open-source Windows file manager that finds things people remember, even when they do not remember the filename. A search starts in the displayed folder and includes its descendants, never siblings or the entire catalog merely because they have already been indexed. Browsing, exact file management, and disk usage must not depend on AI.

| What the user types or does | What success looks like |
|---|---|
| Describe a photo, e.g. `pictures of a dog` or `a train crossing a bridge` | Find images by what they depict, even under names like `IMG_0421.jpg`. A misleading filename is not evidence of a visual match. |
| `internet explorer` | Find an in-scope executable such as `iexplore.exe` through its Windows product or file description, without starting it. No installed copy in scope means no such executable result. |
| `Northwind` vs `artist:"Northwind" ext:mp3` | Both find `track07.mp3` tagged with that artist. Only the plain search can match `Northwind.mp3` by another artist on the strength of its filename. |
| `CV files` | Find actual resumes in Word, LibreOffice, and PDF documents from text, not just file type. A PDF made of scans can participate when local OCR is enabled. |
| Part of a word in a filename | Find it anywhere in a file or folder name, including the middle and before the extension. This works even if no model is loaded. |
| A regular expression | An explicit Regex mode applies .NET regex syntax to names. Show syntax errors, cancellation, timeouts, and incomplete results; never silently treat an invalid regex as natural language. |
| Open the size chart for a folder | See which immediate children account for space across all their descendants, drill into one, and distinguish a complete total from inaccessible or still-scanning branches. |

Target: Windows 11 x64, 16 GB RAM, SSD, about one million file entries, no GPU requirement. This is a catalog-size target, not a promise to embed one million documents instantly or keep them in RAM.

## Current state and design choice

P01 established the .NET 10 LTS baseline. The shipping projects are the UI-independent `AuFileExplorer.Core` and the Windows presentation project `AuFileExplorer.Wpf`. `App` uses `ServiceCollection` as the single place to wire dependencies. Views retain code-behind and constructor injection. Windows CI builds and tests the solution.

`AuFileExplorer.Core\Services\FileTreeService.cs` synchronously returns lists of ready drives, directories and files. In `AuFileExplorer.Wpf\View\Components`, `FileTreeView` directly calls `FileTableView.DisplayFolderContents`; both enumerate on the UI thread, construct visual items, and swallow access/I/O exceptions. `ShellIcon` already handles small Windows icons. `MainWindow.xaml` has a working Browser layout and an empty Search tab. The index, content extraction, search engine, disk analyzer, file-command service and release packaging are still pending.

P02 supplies reproducible inputs and independent search expectations in `AuFileExplorer.Tests`. The non-shipping [benchmark console](plan.md#running-the-benchmarks) consumes those fixtures. Its two commands measure generation, not retrieval. The real fixture simulates denied paths without modifying permissions; checking actual Windows access remains a separate requirement.

| Approach | Trade-off | Decision |
|---|---|---|
| Single app, independent cancellable background queues | No service to install, idle process after exit, or IPC; scans cannot advance after closing. Requires resume and reconciliation. | **Selected by the user.** Checkpoint every type of scan, stop on close, resume eligible work on reopen. |
| Separate per-user worker | Can index after the window closes and isolate failures; adds lifetime, IPC, deployment and resource complexity. | Not for this release. |
| Always-on machine service | Can cover sessions but introduces elevation, visibility and privacy problems. | Rejected. No elevation for indexing. |

## Boundaries: who owns what

Two shipping projects in one process. Do not make a project per feature. Presentation code never queries SQLite, loads models, or recursively walks a drive. Core never imports WPF controls, shell UI or the dispatcher.

| Component | Owns | Boundary |
|---|---|---|
| WPF browser and navigation | Address bar, back/forward/up/refresh, tree and sortable virtualized list; selection, keyboard focus, opening a result in its folder | One navigation coordinator publishes location/selection to views. No tree-to-table calls. Stale folder loads cannot replace the current location. |
| WPF search and index settings | Query, mode and metadata filters, paged results, explanations, scope, missing coverage; pause, exclude, clear, configure folder/all-drive indexing, OCR and model selection | Requests searches; shows progress and partial/empty/error states. Does not select a model or execute SQL itself. |
| WPF previews, quick access, disk usage | Bounded thumbnails and selected-file preview; pinned favorites, known folders and clearable recents; drillable size chart with keyboard-accessible sortable rows | Consumers of preview, preferences and usage services. Selecting another item cancels obsolete preview work. |
| Windows integration | System icons, Explorer drag/drop and clipboard effects, default-open, safe shell operations, executable version metadata, file identity/allocation, optional external activation | OS adapters, not business services. Copy/move/rename/recycle report per-item outcomes and collisions. Never silently convert a failed recycle into a permanent delete. |
| Core filesystem and inventory | Async enumeration, entry identity/parentage, path/scope rules, hidden/excluded/inaccessible entries | Publishes plain entries and structured errors. Does not crawl the index to browse a live folder. |
| Core catalog and scheduler | Per-user SQLite catalog; roots, jobs/checkpoints, file stamps, active model revision, coverage; bounded prioritized queues and change reconciliation | One writer, paged readers. Metadata, document extraction, image inference, OCR and size aggregation are independently scheduled. |
| Core search and enrichment | Literal/metadata retrieval, regex, extracted text, local vector generation and ranking | Streams ranked hits with an explanation and coverage. Visual/document candidates cannot depend on a filename keyword hit. |
| Core disk usage | Recursive logical and allocated totals, coverage, and drill-down snapshots | Reuses inventory when safe. A chart request starts only metadata/size work; it does not schedule OCR or model inference. |

## Behavior to build and verify

- **Explorer:** keyboard and mouse navigation, open with the associated app, create folder, rename, copy, move and recycle, including multi-selection. Handle name conflicts, cancellation, partial success and disappeared files. Interoperate with Explorer for cut/copy/paste and drag/drop in both directions. Use safe built-in previews for common images and text; show basic details or an unavailable state for unsupported formats. Do not execute files to preview or identify them. Favorites persist; recents can be cleared or disabled.
- **External activation:** opt-in, per-user, reversible registration. Accept a folder or a file-to-reveal, validate it, and display the parent with the item selected. Offer a documented invocation for cooperating apps and an explicit Open in Au action. Some calls, including `SHOpenFolderAndSelectItems` and direct `explorer.exe` launches, explicitly open Windows Explorer. Leave those alone; no hooks, shell takeover, or registry-default hijacking. Verify enable, disable, uninstall, spaces/non-ASCII paths, and an unavailable target.
- **Index lifecycle:** first search queues the current subtree. Users can additionally select individual folders or all accessible local fixed drives for indexing while Au is open. Deduplicate nested roots. Avoid crossing junctions, reading cloud-only placeholder contents, or entering excluded locations by default. Access denied is an accounted-for outcome, not "empty." Store resumable directory/work checkpoints transactionally; watcher events are hints. Reconcile after restart, overflow, reconnect, rename or delete. A missing volume is offline, not an instruction to erase its catalog. Pause on close; prioritize browsing, interactive queries and current scope over background work.
- **Queries:** normal search includes literal name substrings, executable metadata and common music tags, then blends document and image matches. Separate Names and Regex modes provide predictable non-AI results. Case-insensitive basename matching includes folders and extensions. An indexed trigram path may accelerate longer substrings; shorter terms and arbitrary regex need scoped, paged evaluation and cancellation. Filter by ancestry, not a string prefix. Stream matches during a cold scan; label partial/stale state and skipped content. Recheck availability/access before exposing a cached snippet or acting on a hit.
- **Local semantic search:** ship one usable CPU model pack covering text-to-document and text-to-image retrieval, even if it contains different encoders. No mandatory account, download, cloud endpoint, or user-supplied server. Support swapping compatible **on-disk packs only** through a documented, versioned manifest (modalities, graph files, tokenizer/image preprocessing, dimensions, normalization, license and hashes). Validate before switching; explain missing modalities; preserve lexical search. Never compare vectors from different models; re-embed affected modalities resumably. Prototype ONNX Runtime CPU and compare licensed candidates on real positive/negative fixtures. Model quality, redistribution rights and footprint are release gates, not assumptions.
- **Documents and images:** guarantee DOCX, ODT and text-bearing PDF without installing Microsoft Office. Legacy binary DOC is findable by name only in v1. Photo search accepts free-form descriptions of subjects, scenes, actions and relationships, not a fixed set of labels. Start images with JPEG and PNG; unsupported formats remain findable by name. Opt-in offline OCR handles scan-only pages and avoids reprocessing unchanged files. Bound file/decompression size, page/pixel count, concurrency and cache retention; record unsupported, protected, corrupt and skipped inputs separately. Index normalized text chunks and embeddings with sensitivity in mind, not copies of source documents.
- **TreeSize-style usage:** provide allocated size and logical file length with explicit labels; mark unknown allocations rather than inventing precise values. For physical totals, count a hard-linked file once per scanned volume/scope, with deterministic attribution; logical totals may count each directory entry. Never recurse through directory reparse points by default. Sparse/compressed files, permission failures and disconnected volumes must not silently produce a misleading complete total. This shows file data allocation, not guaranteed reclaimable disk space.
- **Privacy and responsiveness:** no network required for normal operation. Index, thumbnails and settings stay per-user. Exclude sensitive folders, remove scopes and derived data, rebuild/clear the index; avoid logging queries, document text or paths by default. Bounded queues, batched writes, page-based results, and lazy decoding/model loading protect the UI. Show index size and coverage. A disabled model or failed optional extractor never prevents browsing or name search.

### Metadata search

Use filters rather than a separate mode so users can search by properties alone or narrow an `All`, `Names` or `Regex` query. Every result must satisfy all active filters within the selected folder tree, even when it matches by meaning. A filter-only query needs no model, document extraction or OCR.

- **File properties:** match the actual extension (`ext:mp3` excludes `song.mp3.bak`), filesystem creation and modification dates, and file size. Compare dates and quantities as typed values, not strings.
- **Music:** `All` searches artist, album, track title, genre and release year automatically. Each is also an explicit filter. Release year is distinct from filesystem dates. A track with multiple artists matches a filter for any of them. `Names` and `Regex` alone do not request music tags.
- **Custom fields:** treat metadata as keys with one or more values exposed by the file format's reader. Allow arbitrary text keys and values through explicit filters only, so incidental tags do not produce unrelated `All` results. For example, `meta["Mood"]:"Acoustic"` finds a track whose only mention of `Acoustic` is in `Mood`; plain `Acoustic` does not. A missing field cannot satisfy a positive filter. Report incomplete coverage while tags are pending or unreadable.

These examples describe matching behavior, not a commitment to the full Windows query syntax or a particular metadata library.

## Done, deferred, and engineering decisions

Review clarifications:

- A one-off query indexes only what it needs. Names/Regex never trigger content extraction, OCR or inference. Cache one-off work; reconcile on reuse and resume interrupted work on restart, but continuously monitor **only explicitly enrolled** roots while the app runs.
- The default adjustable derived-cache budget is **5 GiB** for extracted text, OCR, embeddings and thumbnails combined. Display filename catalog and installed model sizes separately. Evict cold unpinned/one-off data first; if space still cannot be freed, pause new enrichment and show incomplete coverage. Basic browsing and filename search remain usable.
- The full index/search/chart guarantee covers local fixed volumes. Preserve ordinary browsing of other ready drives where it already works; automatic enrollment of removable media, UNC shares and network-wide scanning is not a release requirement.
- Use a single application instance per signed-in user for the catalog. A second launch hands the validated folder or selection to the running instance, or starts Au if none exists. Do not count on becoming the target of an existing Windows Explorer API. A reversible per-user command under "Show more options" is acceptable; the primary Windows 11 menu is not required.
- If read access cannot be confirmed, suppress the result itself, including its name, snippet and semantic match explanation. Do not briefly render stale private results while checking. Distinguish revoked/inaccessible entries from genuine no-match results without disclosing their names.
- For the labeled offline acceptance corpus, a relevant visual/document match must appear on the first page even with misleading filename decoys. Additional matches remain reachable through paging; measure precision and recall, not just successful model inference. Do not claim perfect classification on arbitrary user files.

Use the [P02 fixtures](plan.md#real-files-correctness), not developers' home drives. The 64-file tree covers varied photo descriptions, fictional documents, executable and music metadata, and name searches with misleading and out-of-scope examples. Its labels are for evaluation only. Revisit sample diversity at P04 before choosing a model. Report the separate million-entry virtual benchmark as catalog work, not a million files read or embedded.

Real Explorer interoperability and clean Windows installation need Windows smoke tests. Measure cold vs warm search, coverage, CPU, peak memory, database size and UI responsiveness on the agreed target; set and publish regression thresholds. Verify checkpoint recovery and disk-size arithmetic independently of semantic quality.

The updated feature selection supersedes the earlier one. Independent user tabs, dual panes, full third-party context-menu hosting inside Au, bulk rename/undo history, network-wide indexing, ZIP browsing, persistent services, cloud embedders and replacing the Windows desktop/taskbar are not required for this release. Opening or showing a folder externally is **in**, separately from hosting arbitrary shell menus.

Engineering decisions to validate in the plan: exact SQLite search indexes/vector storage after scope-selectivity benchmarks; exact model, character encoding, supported languages and extractors after corpus/license evaluation; supported installer/activation registration after a clean-user Windows test. Select an open-source code license with the maintainer; model, OCR, decoder and sample-data redistribution require separate notices.

References: [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), [Windows Explorer's explicit reveal API](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shopenfolderandselectitems), [Windows shell commands](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/integrate-packaged-app-with-file-explorer), [SQLite FTS5](https://www.sqlite.org/fts5.html), [ONNX Runtime for C#](https://onnxruntime.ai/docs/get-started/with-csharp.html).
