# Au File Explorer implementation plan

> Start only the task the maintainer explicitly selects; do not automatically advance to the next phase. If the design changes, keep the task dependencies below and the [phase checklist](checklist.md) in sync.

**Goal:** Deliver an open-source Windows file manager that finds files and folders by name, pattern, file properties, application and music metadata, document meaning, or image content, without sending user data off the PC.

**Architecture:** Keep two shipping projects in one application process. WPF owns presentation, navigation and Windows integration; Core owns the filesystem inventory, resumable background jobs, per-user catalog, search and disk-usage calculations. Closing the application stops indexing; there is no service or tray process left behind.

**Tech stack:** C#, WPF, .NET 10 LTS, Windows 11 x64, Windows Shell/Win32 adapters, local SQLite catalog, offline model packs. SQLite search indexes, vector retrieval, encoders, tokenizers, OCR and document libraries are subject to the explicit decisions below, not preselected production dependencies.

**Spec:** [Maintainer-approved explorer design](explorer-design.md).

## Implementation phase checklist

Track progress in the [phase checklist](checklist.md). Use the table below to decide when each phase is complete. Phases 2 and 3 can be discussed in either order; browser work need not wait for the model decision.

| Phase | Tasks | Check off when |
|---|---|---|
| 1. Supported foundation and search examples | P01 and P02 complete | The existing browser runs on the supported baseline. The 64-file tree covers the search examples, metadata filters and misleading results; a separate seeded catalog exercises scale. |
| 2. Choose the indexing strategy together | P03 | We have compared scoped lookup, freshness/recovery, size and performance, and recorded a choice before fixing the schema. |
| 3. Choose the local model together | P04 | We have reviewed corpus coverage, seen results for varied photo descriptions and CVs on CPU, compared footprint and redistribution terms, and agreed on the pack and quality gates. |
| 4. Daily file management | P05, P06 | Browsing stays responsive; safe file operations and two-way clipboard/drag-and-drop work with Windows Explorer. |
| 5. Resumable index and non-AI search | P07, P08 | Scans survive restart and follow enrollment and cache settings. Searches by name, regex, executable metadata, file properties and music tags work in the right folder without AI. |
| 6. Offline semantic search | P09, P10, P11 | Supported documents, optional OCR and image retrieval work end to end; a user can swap local packs without breaking name search. |
| 7. Explorer features and disk insights | P12, P13, P14 | Previews, favorites/recents, recursive size charts and supported external open/reveal are usable and tested on Windows. |
| 8. Qualify and package the release | P15 | The offline installer passes the clean-machine checks and measured search quality, resource use, licenses and limitations are published. |

## What exists today

`AuFileExplorer.sln` contains two shipping projects, one MSTest project and a non-shipping benchmark console. `AuFileExplorer.Core` targets `net10.0` without UI dependencies. WPF, tests and benchmarks target `net10.0-windows`. `App.xaml.cs` registers dependencies once with `ServiceCollection` and resolves `MainWindow` at startup. The UI uses code-behind and constructor injection.

`FileTreeService` synchronously returns lists of ready drives, directories and files. `FileTreeView` calls `FileTableView.DisplayFolderContents` directly; both read directories and build controls on the UI thread, and both silently catch access/I/O errors. `ShellIcon` is reusable. The Search tab is empty. There is no catalog, file-command service, semantic search or installer.

## Two decisions to discuss early, not after implementation

| Decision gate | Compare with the maintainer | Evidence required to proceed |
|---|---|---|
| **P03: Index strategy**. After the acceptance corpus, before committing to a storage schema or search index. | Parent/volume identity and subtree scoping; scoped scans vs filename trigrams and short-term fallback; change notifications plus reconciliation vs a volume-specific accelerator; scoped exact vector search vs an approximate index. | Compare first-page latency, missed results, peak memory, index size and restart cost on the agreed corpus. Record the chosen strategy, fallback, measured limits and rejected alternatives. Revisit at P11 only if real embeddings invalidate the measurements. |
| **P04: Semantic model**. Can run alongside P03; before locking the pack format or shipping weights. | One compact text/image encoder used for both tasks vs a single distributable pack with a dedicated document encoder and a paired text/image encoder. Discuss language needs and the acceptable download/installer size, memory, retrieval quality and CPU cost. | Test real photos across subjects, scenes and actions, and resume/non-resume documents, including filename decoys. Record candidate names/revisions, preprocessing, language coverage, licenses for weights/tokenizers, package bytes, CPU measurements, quality thresholds and the maintainer's choice. Do not select a model by popularity alone. |

These are decisions the maintainer participates in, not tasks to silently resolve while coding. Core browsing and file-management work can proceed independently after P01.

## Global constraints

- One process, one catalog writer per signed-in user. No GPU, cloud API, background service or Microsoft Office installation required. Baseline: Windows 11 x64, 16 GB RAM, SSD, approximately one million file entries.
- Search the current folder and descendants only. One-off searches index only what they need and may cache it; **only explicitly enrolled folders or all accessible local fixed drives** are monitored while Au runs. Checkpoint every scan, stop on exit, resume interrupted work on reopen.
- Default adjustable **5 GiB combined** for extracted text, OCR, embeddings and thumbnails. Show model-pack and filename-catalog sizes separately. Evict cold unpinned derived data first; if still full, pause enrichment and report incomplete coverage. Filename search keeps working.
- Ship a lightweight, usable local default pack; allow compatible packs **on disk** to replace it. A text-only replacement cannot claim image support. No localhost server integration in v1. Scanned-PDF OCR is offline and opt-in. DOCX, ODT and text-PDF contents are in; binary `.doc` is filename-only.
- No elevation or forced hydration of cloud placeholders. Skip excluded roots and directory reparse points by default. Suppress cached hits, names and snippets when access cannot be revalidated. Clearing a scope must not delete user files or discard catalog entries still needed by another enrolled scope.
- Required extras: Explorer-compatible clipboard and drag/drop; previews and image thumbnails; favorites, quick access and recents; reversible external open/reveal; recursive per-folder size charts. Independent user tabs, dual panes, full third-party context menus inside Au, bulk rename/undo history, shell takeover and network-wide indexing are not release gates.

## Component and file map

Path keys used below: `C` = `AuFileExplorer.Core\Services`, `W` = `AuFileExplorer.Wpf`, `V` = `AuFileExplorer.Wpf\View\Components`, `Win` = `AuFileExplorer.Wpf\Platform\Windows`, `T` = the non-shipping `AuFileExplorer.Tests` project. Paths not in the baseline are proposed files. Keep Core contracts plain C# types; the composition root injects the required OS-specific implementations.

| UI concern | Back-end or OS counterpart | Responsibility boundary |
|---|---|---|
| `V\FileTreeView`, `V\FileTableView`, `W\Navigation\NavigationController.cs` | `C\Browsing\FileBrowser.cs` | One location/selection state. Browse the live filesystem even without an index. |
| Browser commands and drag targets | `Win\ShellFileCommands.cs`, `Win\ExplorerTransfer.cs` | Use Windows for filesystem operations and interop; report per-item outcomes. |
| `V\SearchView`, `V\IndexSettingsView` | `C\Search\SearchService.cs`, `C\Indexing\IndexCoordinator.cs`, `C\Indexing\CatalogStore.cs` | UI requests queries/jobs; it never queries SQLite or drives a crawl. |
| Result explanations and model settings | `C\Content\DocumentExtractor.cs`, `C\Models\ModelPackRegistry.cs`, `C\Search\SemanticRetriever.cs` | Content extraction, inference and ranking run independently of rendering. |
| `V\PreviewPane`, `V\QuickAccessView` | `Win\PreviewLoader.cs`, `C\Preferences\PlacesStore.cs`, `C\Indexing\DerivedCache.cs` | Cancellable safe previews; pinned/recent places separate from indexing consent. |
| `V\DiskUsageView` | `C\DiskUsage\DiskUsageService.cs`, `Win\FileAllocationReader.cs` | Recursive size measurement is metadata-only; it never enqueues inference or OCR. |
| `W\App.xaml.cs` startup/activation | `Win\FolderActivation.cs` | Second launch forwards the requested folder or file selection to the existing instance. |

**Shared contracts to settle once:** P05 owns `FolderScope` (volume/root identity plus normalized absolute path), `BrowserEntry` (identity, parent, live path, name, kind, stamp) and `BrowseBatch` (entries, coverage, errors). P07 owns `IndexRequest` (scope, required stages, one-off/enrolled intent) and `IndexProgress` (stage, processed/skipped counts, coverage). P08 owns `SearchRequest` (scope, `All`/`Names`/`Regex`, text, metadata filters, paging cursor) and `SearchPage` (hits, reasons, next cursor, coverage). P09 owns `TextChunk` (source stamp, page/part, normalized text); P10 owns `PackFingerprint` (model assets and preprocessing revision) and modality capabilities. P13 owns `UsageSnapshot` (folder, child rows, logical/allocated totals, unknown/skipped counts, completeness). Do not pass WPF controls, raw database connections or inference sessions across these contracts.

## Review focus

1. A query in `Work` must not leak `Work-old`, an inaccessible document, or a stale snippet after permissions change (P05/P08/P11).
2. Cancel, crash, watcher overflow, rename and unplug are different events. None may silently declare coverage complete or remove an offline volume's catalog (P07).
3. A filename decoy, cache limit or model switch must not hide a genuine visual/document hit behind confident but wrong results (P04/P10/P11).
4. A cancelled cross-volume move or unavailable Recycle Bin must not lose source data or silently become a permanent delete (P06).
5. Hard links, sparse/compressed files, junctions and unreadable branches must not inflate or mislabel folder totals (P13).

## Implementation tasks

**Execution convention:** Each P-ID is an independently reviewable outcome. For behavior changes, add the named failing fixture/assertion first, run `dotnet test AuFileExplorer.Tests\AuFileExplorer.Tests.csproj --filter FullyQualifiedName~<test-class>`, implement the boundary, and rerun that class. A passing build alone does not close a task. For decision gates, the deliverable is reproducible evidence and a recorded choice, not production code. Keep each reviewed change separately reversible.

### P01 `release-baseline` - Supported, testable solution

**Status:** Complete in [#1](https://github.com/teodr97/au-file-explorer/pull/1). **Depends on:** none. **Files:** `AuFileExplorer.sln`, all three `.csproj` files, `global.json`, `.gitignore`, `T\ArchitectureTests.cs`, `T\MSTestSettings.cs`, `.github\copilot-instructions.md`, `.github\workflows\build.yml`.

P01 moved the solution to .NET 10 LTS, removed `UseWPF` from Core, retained the existing startup wiring and added Windows CI. Git now ignores build outputs and local IDE settings. `CoreHasNoPresentationFrameworkReference` checks resolved assemblies and NuGet packages for known UI libraries. Review unfamiliar dependencies manually. The Release build, architecture test and Windows browser startup check passed.

### P02 `acceptance-corpus` - Specify success before choosing algorithms

**Status:** Complete. **Depends on:** P01. **Files:** `T\Fixtures\`, `T\SearchCorpusTests.cs`, `T\SearchCorpusFormatTests.cs`, `T\SyntheticCatalogTests.cs`, `T\AuFileExplorer.Tests.csproj`, `tools\AuFileExplorer.Benchmarks\`, `AuFileExplorer.sln`.

Keep both generators in `AuFileExplorer.Tests\Fixtures`, not in Core, WPF or the benchmark runner. Use fixed inputs and a versioned corpus. Never scan personal folders or require installed Office, Internet Explorer, a network connection or a model to create the fixtures.

#### Real files: correctness

`SearchCorpus` in `T\Fixtures\GenerateEvalSearchCorpus.cs` creates a fresh temporary `Documents` tree per run, targeting at most **25 MiB of file data**. Count **64 files** including all decoys, not folders, source assets or manifests. Fix relative paths, contents and test timestamps. Clean up only that run's tree, including on failure.

| Files | Contents and purpose |
|---:|---|
| 16 | Real JPEG/PNG photos. For each of four example queries, use two distinct in-scope matches with unrelated filenames, one visually similar non-match with a misleading name and one genuine match in the sibling folder. |
| 20 | Generate 4 DOCX, 4 ODT, 10 text PDFs and 2 image-only PDFs from fixed fictional CVs and unrelated text. Include report names and near misses. One scan is a CV, the other is not. |
| 12 | Generate silent audio with controlled music tags, multiple artists, missing fields, custom keys and size/date boundaries. |
| 4 | Benign executable fixtures with synthetic version resources: an in-scope match, a misleading name, a sibling match and an inaccessible match. Never launch them. |
| 12 | Small files for substring, Unicode, repeated-name, extension, nested-folder and access cases. Include `FinalSubmission.md` and create the `Submissions` directory separately. |

Check the 16 small public-domain or CC0 photos into `T\Fixtures\Photos` with a `sources.json` recording each source URL, creator if known, rights evidence and modifications. Strip descriptive and location metadata. Keep provenance and `search-gold.json` outside the searched tree. No runtime downloads or user-supplied photos.

Write the answer key independently of the generator: record relative paths, query, mode, filters, scope, OCR state, expected match reasons and exclusions. Account for every file. Search `Documents\Work` to exclude `Documents\Work-old`, then `Documents` to include both branches. An inaccessible item stays excluded in either scope. A misleading filename can be a literal hit but never counts as evidence of a visual or document match.

`SearchGold.Load()` in `T\Fixtures\SearchGoldLoader.cs` reads the 32 labeled scenarios for revision 1 from `search-gold.json`. Consumers simulate access denial for the three `Documents`-relative paths in `SearchCorpus.DeniedPaths`. Those files exist and remain readable; the fixture neither changes nor tests Windows ACLs. PdfPig and TagLibSharp are fixture dependencies only, not choices of shipping extractors.

#### Virtual catalog: scale

`SyntheticCatalog` streams **1,000,000 file and directory entries**, including virtual roots, in bounded batches. The same seed reproduces the same entries regardless of batch size. Neither dataset's revision is part of the seed. Include wide and deep trees, repeated names in different directories, Unicode and sibling prefixes such as `Work` and `Work-old`. Do not materialize the files or persist a second dataset by default.

Synthetic revision 2 identifies the switch to direct seeding in benchmark reports. The layout mixes ordinary project folders on `V:\` and `W:\`, a 100,000-file `W:\Inbox` and a branch under `V:\Documents\Work\Archive` longer than 260 characters. `ReadBatches` accepts 1 to 4,096 entries per batch. The benchmark uses seed 42 and batches of 1,024.

Each `SyntheticEntry` has eight fields. This is the test input contract in `T\Fixtures\GenerateEvalSyntheticCatalog.cs`, not a production storage schema. P03 can compare different ways to index the same input.

| Field | C# type | Rule |
|---|---|---|
| `Id` | `long` | Positive, unique across the catalog and stable for the same revision and seed. |
| `ParentId` | `long?` | Refers to a directory emitted earlier. Only a virtual volume root has no parent. |
| `Name` | `string` | Case-preserving leaf name including any extension. Only a root carries a drive prefix, e.g. `V:\`. |
| `Kind` | `EntryKind` | `File` or `Directory`. Roots are directories. |
| `SizeBytes` | `long?` | Logical file length, including zero. `null` for directories, never a recursive total. |
| `CreatedUtc` | `DateTimeOffset` | Simulated filesystem creation time, offset zero. |
| `ModifiedUtc` | `DateTimeOffset` | Simulated last write time, offset zero. |
| `Attributes` | `System.IO.FileAttributes` | Windows flags such as `Hidden`, `ReadOnly` and `ReparsePoint`. Set `Directory` if and only if `Kind` is `Directory`. |

Derive the volume and full path from the parent chain and the extension from the final suffix of a file's `Name`. Directories have no extension. Neither scope nor access is a fixed property of the entry: supply them per benchmark scenario. `ReadOnly` does not mean access denied.

**On-demand metadata:** `ReadMetadata(entryId)` maps each available key to a list of typed values, even for a single value. Untagged entries return an empty result. Generate values from the seed and entry ID independently of enumeration or lookup order. Do not allocate a tag collection on every entry. Include executable product and description fields, standard music tags and arbitrary text keys. A name-only run needs no lookups.

For example, with the default seed, entry `121` has parent `101` and resolves to `V:\Documents\Work\Project-1\track-121.mp3`. Only `ReadMetadata(121)` supplies values such as `Artist: ["Vista", "Cedar"]`, `Year: [1988]` and `Studio Note: ["Acoustic"]`.

#### Running the benchmarks

After a Release build, run either command from the solution directory. Without an option the tool prints usage only. Routine MSTest runs never enumerate the full catalog.

```powershell
dotnet run --project .\tools\AuFileExplorer.Benchmarks -c Release --no-build -- --real
dotnet run --project .\tools\AuFileExplorer.Benchmarks -c Release --no-build -- --synthetic
```

Each process prints one JSON report. Cold and warm mean the first and second generation passes in that process, not a flushed OS disk cache. The timer excludes inventory checks and cleanup. Peak working set covers both passes together. Counts include roots; bytes are logical file lengths, not disk space allocated by the benchmark. The synthetic run neither traverses disk nor reads tags. Neither run measures extraction, OCR, inference, search latency or relevance. Score retrieval separately against the real-file labels once it exists.

**P02 checks:** `GoldQueriesHaveInScopePositivesAndOutOfScopeDecoys` checks the answer key, `RealFilesMatchInventory` checks the inventory and `SearchCorpusFormatTests` reads the generated files. On a small prefix, `SameSeedReplaysCatalog` compares different batch sizes, `ParentDirectoriesPrecedeChildren` checks path reconstruction and directory flags, and `MetadataLookupOrderIsIndependent` compares repeated, reordered and skipped lookups without changing the entry stream. The opt-in run verifies the full count. P02 validates the fixtures, not a search engine; later tasks replay the expectations below.

#### Search expectations

| Acceptance input from the current folder | Required result |
|---|---|
| All: `pictures of a dog` | Retrieve an in-scope dog photo such as `IMG_0421.jpg` by pixels, even if a filename decoy and a dog photo outside the folder exist. |
| All: `a train crossing a bridge`, `a city street at night`, `a bowl of fruit` | Treat each description as a separate query. Distinguish the actual scene from, for example, a train at a station, the street in daylight or an empty bowl. These and the dog query are examples, not a category list. |
| All: `internet explorer` | Retrieve the in-scope `iexplore.exe` fixture by application metadata; never execute it to recognize it. |
| All: `CV files` | Find fictitious resumes with unhelpful names in DOCX, ODT and PDF by content. A scan-only PDF joins when OCR is enabled; a random PDF is not a CV merely by extension. |
| Regex: `(?i)^report-\d{4}\.pdf$` | Find matching names recursively, not near misses; malformed input produces a visible error instead of falling through to AI. |
| Names: `bmis` | Return `FinalSubmission.md` and the `Submissions` folder because the fragment occurs inside their names, even without a model. |
| All: `Northwind` vs `artist:"Northwind" ext:mp3` | Both find `track07.mp3` with Northwind as the second of two artists. Only the plain query finds `Northwind.mp3` by another artist. Exclude an otherwise matching sibling and an inaccessible track. |
| Album, track title, genre and release year | Use distinct values absent from filenames. Find each by plain `All` search and by its own field; distinguish release year from filesystem dates. |
| Extension `mp3`, created in 2024, modified in 2025, size > 10 KiB | Check each filter alone and their intersection. Include a 100 KiB `.MP3`; exclude `.mp3.bak`, files with the wrong creation or modification year, and files of 2 or 10 KiB. |
| Custom text: `meta["Mood"]:"Acoustic"` | Find a track whose only mention of `Acoustic` is in `Mood`; plain `Acoustic` must not find it. Put the same value under `Studio Note` on a second track and verify each explicit key finds only its own track. |

### P03 `index-strategy` - Choose how the index actually works

**Depends on:** P02. **Files:** `tools\AuFileExplorer.Benchmarks\IndexComparison.cs`, `T\IndexCandidateTests.cs`, proposed `docs\decisions\index-strategy.md`.

Run the P03 comparison above. Exercise one- and two-character names, middle-of-word matches, very wide/deep folders, duplicate/overlapping roots, Unicode, regex with no useful literal prefix and selective scopes. Compare cold/warm tag reads and storage costs for common fields and explicitly requested custom keys. Include selective metadata filters in the exhaustive reference. Use synthetic vectors to compare exact vs approximate scoped retrieval without binding the schema to one model. Never rely solely on a global top-K followed by filtering: an in-scope hit can disappear. Record expected schema/keys, migration story, per-user privileges, disk costs and the threshold for using any accelerator. **Check:** `ScopedCandidatesMatchExhaustiveReference` and `MidwordAndShortTermsNeverDisappear`; hold the indexing design review **before P07**.

### P04 `model-strategy` - Choose the offline pack with real evidence

**Depends on:** P02. **Files:** `tools\AuFileExplorer.Benchmarks\ModelComparison.cs`, `T\ModelCandidateTests.cs`, proposed `docs\decisions\semantic-model.md` with a weight/license manifest.

First review with the maintainer whether the 64-file regression set needs more varied examples for model comparison. Keep any expanded evaluation set separate from routine P02 checks. Compare CPU candidates using actual preprocessing and inference, not filenames, hard-coded labels or mocked vectors. Measure visual vs document retrieval separately, including image-only, text-only and mixed queries; report first page, recall beyond the first page, cold load, working set and package bytes. Use fictional documents and redistributable images. **Check:** `PhotoAndCvMatchesRankAheadOfFilenameDecoys`; run each photo description and the CV query separately. At least one genuine hit must appear on the first page for each query and additional hits must be reachable. Before P10, review quality/size trade-offs with the maintainer and record numerical acceptance thresholds and a distributable default. If no candidate clears them, revisit the choice rather than quietly requiring a GPU or a network call.

### P05 `browser-navigation` - Responsive core browser

**Depends on:** P01. **Files:** existing `C\FileTreeService.cs`, `V\FileTreeView.xaml(.cs)`, `V\FileTableView.xaml(.cs)`, `W\View\Windows\MainWindow.xaml(.cs)`; new `C\Browsing\FileBrowser.cs`, `C\Browsing\BrowserEntry.cs`, `W\Navigation\NavigationController.cs`, `T\NavigationTests.cs`.

Expose `IAsyncEnumerable<BrowseBatch> ReadFolderAsync(string path, CancellationToken ct)` with immutable entries and explicit read-error/coverage state. Stream work off the dispatcher and bind a virtualized sortable list. One coordinator handles tree, address bar, back/forward/up/refresh, keyboard focus and selection; preserve native icons. **Check:** `OlderFolderLoadCannotReplaceCurrentLocation`, `DeniedFolderIsNotShownAsEmpty`. Browse and open a large folder with the catalog absent.

### P06 `file-commands` - Safe operations and Explorer interoperability

**Depends on:** P05. **Files:** `Win\ShellFileCommands.cs`, `Win\ExplorerTransfer.cs`, `W\Navigation\BrowserCommands.cs`, `T\ShellFileCommandTests.cs`.

`Task<FileCommandResult> ExecuteAsync(FileCommand request, CancellationToken ct)` covers create folder, rename, copy, move, recycle and default-open. Surface collisions, cancellation and per-item partial success. Bridge Explorer file-drop lists and preferred/performed effects for multi-select cut/copy/paste and drag/drop; marshal shell COM onto an appropriate apartment. **Check:** `CancelledMovePreservesUnmovedSources`, `RecycleUnavailableIsNotPermanentDelete`. In disposable Windows folders test copy and move **both directions** between Au and Explorer, including locked files and cross-volume moves.

### P07 `durable-index` - Metadata catalog, scheduling and bounded persistence

**Depends on:** P03, P05. **Files:** `C\Indexing\CatalogStore.cs`, `IndexCoordinator.cs`, `RootRegistry.cs`, `DerivedCache.cs` in the same folder; `Win\FilePropertyReader.cs`, `V\IndexSettingsView.xaml(.cs)`, `T\IndexLifecycleTests.cs`, `T\CacheBudgetTests.cs`.

Implement `RequestAsync(IndexRequest request, CancellationToken ct)` and progress/coverage notifications using the approved strategy. Separate one-off demand from persistent enrollment. Track volume/parent identity, observed file stamp, incomplete directory cursor and per-stage jobs. Commit idempotent batches and their checkpoints together. Use a single writer lease, bounded queues, watcher hints plus restart/overflow reconciliation; coalesce overlapping roots and distinguish offline from deleted. Settings support selected roots/all local fixed drives, exclusions, pause, resume, purge and rebuild. Reserve space across **all** derived stores, recover interrupted reservations and account for backing files/compaction; do not pretend deleting a row instantly frees disk space.

Record extension, creation and modification timestamps and byte size during inventory. Read supported tags locally without playing media. Expose field keys with one or more typed values to Core, not Windows property objects. Distinguish absent, pending and unreadable fields. Invalidate cached tags when the file changes. A name or regex search without a tag filter must not schedule tag reads.

**Check:** `RestartResumesWithoutLosingOrDuplicatingEntries`, `WatcherOverflowReconciles`, `OfflineDriveIsNotErased`, `NestedRootRemovalKeepsSharedEntries`, `NamesOnlyDoesNotScheduleEnrichment`, `ChangedTrackInvalidatesCachedTags`, `FiveGiBBudgetKeepsNameIndexUsable`. Use a smaller injected quota to exercise eviction and partial-coverage behavior.

Treat the catalog as rebuildable, not the source of truth: an incompatible or damaged index must allow browsing, preserve favorites/settings, and offer a rebuild rather than ever modifying source files.

### P08 `lexical-search` - Name, regex and metadata search without AI

**Depends on:** P07. **Files:** `C\Search\SearchService.cs`, `C\Search\SearchRequest.cs`, `C\Search\MetadataFilter.cs`, `Win\ExecutableMetadataReader.cs`, `V\SearchView.xaml(.cs)`, `W\View\Windows\MainWindow.xaml(.cs)`, `T\LexicalSearchTests.cs`.

`IAsyncEnumerable<SearchPage> QueryAsync(SearchRequest request, CancellationToken ct)` carries root, mode, text, filters, next cursor and cancellation. Return path, match reason, coverage and skipped/error state. Guarantee case-insensitive name substrings including extensions, and explicit .NET regex against names with syntax errors, per-match/query budgets and cancellation. Read executable version metadata without launching it. Revalidate access before display. Search results can open a file or reveal it via the navigation coordinator.

Implement the [metadata search rules](explorer-design.md#metadata-search) with `IReadOnlyList<MetadataFilter> Filters` on `SearchRequest`. Each filter names a field, comparison and typed value. Apply all filters before paging, independently of the text or regex. Match extensions exactly ignoring case, dates chronologically, sizes and years numerically. For a multi-valued field, any matching value satisfies that filter. A filename is not evidence for an artist filter. `All` includes common music tags automatically; custom text keys require an explicit filter. Allow filters without query text and report pending or unreadable metadata as incomplete coverage.

**Check:** Replay the P02 examples in `LexicalSearchTests`: `InternetExplorerFindsRenamedExecutableByMetadata`, `ShortAndMidwordMatch`, `RegexReturnsExpectedNamesOrActionableError`, `SiblingAndRevokedEntriesAreNeverShown`, `TaggedArtistMatchesWithoutFilenameHit`, `TypedFiltersIntersectBeforePaging`, `CustomTagsRequireExplicitFilter`, `FilterOnlySkipsContentWork`. Cold search distinguishes "not indexed yet" from "no matches."

### P09 `document-extraction` - Local text and optional OCR

**Depends on:** P07. **Files:** `C\Content\DocumentExtractor.cs`, `C\Content\OfflineOcr.cs`, `T\DocumentExtractionTests.cs`.

`IAsyncEnumerable<TextChunk> ExtractAsync(DocumentInput input, ExtractionOptions options, CancellationToken ct)` returns text with page/part provenance; persist skipped/unsupported outcomes separately. Implement DOCX, ODT and text PDFs without Office; `.doc` is metadata-only. OCR only unsearchable pages when enabled, locally, including mixed PDFs. Bound decompression, page count, pixel buffers and work per file. **Check:** `EquivalentResumeTextFromThreeFormats`, `ScannedPdfRequiresConsent`, `MixedPdfDoesNotDuplicateText`, `CorruptOrProtectedFileDoesNotStopQueue`. File changes invalidate derived text; exclusions/purge remove it.

### P10 `local-models` - Load, validate, and swap disk packs

**Depends on:** P04. **Files:** `C\Models\ModelPackRegistry.cs`, `C\Models\LocalEmbedder.cs`, `V\ModelSettingsView.xaml(.cs)`, `T\ModelPackTests.cs`.

`LoadPackAsync(string directory, CancellationToken ct)` validates the versioned manifest, local graph/dependency paths, tokenizer, image preprocessing, dimensions, normalization, hashes, capabilities and compatibility. Expose separate document and text-to-image operations. Ship a vetted CPU default; no arbitrary plug-in binaries or remote resolvers. Validate a replacement before making it active; fail without damaging the existing pack. **Check:** `DefaultPackWorksWithNetworkingDisabled`, `InvalidPackLeavesPreviousPackActive`, `TextOnlyPackDeclaresNoImageSearch`. Publish the on-disk pack format and a minimal fixture pack.

### P11 `semantic-search` - Combine scoped visual, document and literal retrieval

**Depends on:** P08, P09, P10. **Files:** `C\Search\SemanticRetriever.cs`, `C\Search\HybridRanker.cs`, `C\Indexing\EmbeddingJobs.cs`, `V\SearchView.xaml(.cs)`, `T\HybridSearchTests.cs`.

Retrieve candidates independently per lane, constrain by selected-root ancestry and active metadata filters before limiting results, group document chunks by file, combine ranked lists and expose the reason for each hit. Keep literal results available during enrichment. Key vectors by source identity/stamp, modality and pack fingerprint; never compare incompatible vectors. A swap queues affected modalities for resumable reindexing without discarding filenames. Page beyond the first set; show partial/excluded/unsupported coverage and suppress results when access is revoked. **Check:** `PhotosFoundByFreeFormDescription` across the P02 scenes and paraphrases, `CvRetrievedFromDocumentContents`, `ScopedHitSurvivesGlobalDecoys`, `SemanticMatchesRespectMetadataFilters`, `PackSwapNeverMixesVectorSpaces`; rerun the accepted P03/P04 evidence on the integrated engine.

### P12 `previews-and-places` - Preview, thumbnails and quick access

**Depends on:** P07. **Files:** `V\PreviewPane.xaml(.cs)`, `V\QuickAccessView.xaml(.cs)`, `Win\PreviewLoader.cs`, `C\Preferences\PlacesStore.cs`, `T\PreviewAndPlacesTests.cs`.

Use bounded, cancellable decoding for visible thumbnails and the selected image/text preview; show safe details for unsupported files. Key previews by file identity/stamp and charge persisted thumbnails to the shared budget. Known folders and user-pinned favorites are separate from recents and index enrollment. Support remove, clear and disable. **Check:** `LatePreviewCannotReplaceNewSelection`, `CloudPlaceholderIsNotHydratedForPreview`, `FavoritesDoNotEnrollFolders`, `DisabledRecentsDoNotRecordPaths`. Verify keyboard and screen-reader access to the pane.

### P13 `disk-usage` - Recursive, drillable per-folder size charts

**Depends on:** P07. **Files:** `C\DiskUsage\DiskUsageService.cs`, `Win\FileAllocationReader.cs`, `V\DiskUsageView.xaml(.cs)`, `T\DiskUsageTests.cs`.

`IAsyncEnumerable<UsageSnapshot> MeasureAsync(FolderScope scope, CancellationToken ct)` returns sortable child totals, logical/allocated bytes and coverage. Display a size chart with an equivalent keyboard-accessible tree/table. Reuse verified inventory or start a **metadata-only** scan, checkpoint it, and support drill-down/resume. Count each hard-linked file's allocation once per volume/scope, attributed deterministically; logical totals may count both directory entries. Do not cross junctions or invent allocation values. **Check:** `HardLinksDoNotDoubleAllocatedTotal`, `SparseFileDiffersFromLogicalLength`, `DeniedChildMakesParentPartial`, `SizeScanNeverQueuesSemanticWork`. Verify against native allocation data on NTFS, not just filenames or `FileInfo.Length`.

### P14 `external-activation` - Opt-in open/reveal from other apps

**Depends on:** P07. **Files:** `Win\FolderActivation.cs`, `W\App.xaml.cs`, `packaging\windows\` registration inputs, `T\ActivationTests.cs`.

Accept `--open <folder>` and `--select <file>`; a second launch forwards the validated path to the same user's running instance rather than opening a competing catalog writer. Offer a reversible per-user Open in Au action and document the supported handoff for cooperating apps. No interception of `explorer.exe` or `SHOpenFolderAndSelectItems`; callers that insist on Explorer retain the normal Windows behavior. A secondary context-menu command is acceptable. **Check:** `SecondLaunchSelectsFileInExistingWindow`, `UnavailableTargetDoesNotLoseCurrentLocation`; exercise Unicode, spaces, fresh launch, enable/disable, uninstall and an explicit Explorer fallback.

### P15 `release-qualification` - Prove, package and publish

**Depends on:** P06, P11, P12, P13, P14. **Files:** `packaging\windows\`, `README.md`, maintainer-selected `LICENSE`, `THIRD-PARTY-NOTICES`, `.github\workflows\build.yml`, `T\ReleaseAcceptanceTests.cs`.

Package the Windows x64 app, CPU pack and offline OCR capability. Verify from a clean user account without a developer SDK, Office, network, GPU, or admin privileges. Obtain explicit redistributable terms for code, model weights, tokenizers, OCR data and fixtures; missing rights block release. Document privacy, exclusions, cache vs model/catalog sizes, model swaps, recovery, supported activation and uninstallation. Build and run `dotnet build AuFileExplorer.sln -c Release` followed by `dotnet test AuFileExplorer.sln -c Release --no-build`. Run Explorer/clipboard, accessibility and offline installer checks on a real Windows desktop, not just headless CI.

**Release gate:** replay all [P02 search expectations](#search-expectations) beside out-of-scope and misleading decoys, plus all selected file-manager extras. Verify metadata-only searches without a model and filtered semantic results with the local pack. Publish measured search quality, cold/warm performance, UI responsiveness, peak RAM, catalog/cache/pack sizes and close/reopen recovery on the reference class of machine. If coverage is incomplete, the UI must say why. Never represent a synthetic million-path catalog as a million fully embedded documents.
