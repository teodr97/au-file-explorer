using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AuFileExplorer.Tests.Fixtures;

if (args is not ["--real" or "--synthetic"])
{
    Console.WriteLine("Usage: AuFileExplorer.Benchmarks --real | --synthetic");
    return args is [] or ["--help"] ? 0 : 2;
}

const int batchSize = 1024;
var catalog = args[0] == "--synthetic" ? new SyntheticCatalog() : null;
var cold = Generate();
var warm = Generate();
if (cold.Inventory != warm.Inventory)
    throw new InvalidDataException("The two generation passes produced different inventories.");

using var process = Process.GetCurrentProcess();
var report = new
{
    Dataset = catalog is null ? "real" : "synthetic",
    Revision = catalog is null ? SearchCorpus.Revision : SyntheticCatalog.Revision,
    Seed = catalog?.Seed,
    BatchSize = catalog is null ? (int?)null : batchSize,
    cold.Inventory,
    ColdGenerationMs = cold.GenerationMs,
    WarmGenerationMs = warm.GenerationMs,
    PeakWorkingSetBytes = process.PeakWorkingSet64,
    Machine = new
    {
        OS = RuntimeInformation.OSDescription,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        Runtime = RuntimeInformation.FrameworkDescription,
        Cpu = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
        LogicalProcessors = Environment.ProcessorCount,
        PhysicalMemoryBytes = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory
    },
    LabeledQueries = catalog is null ? SearchGold.Load().Queries.Length : (int?)null,
    Scope = "Input generation only (first and repeat pass). Search and relevance are not measured."
};
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
{
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
}));
return 0;

(Inventory Inventory, double GenerationMs) Generate() =>
    catalog is null ? GenerateReal() : GenerateSynthetic(catalog);

static (Inventory Inventory, double GenerationMs) GenerateReal()
{
    var timer = Stopwatch.StartNew();
    using var corpus = new SearchCorpus();
    timer.Stop();

    var root = new DirectoryInfo(corpus.Documents);
    var files = root.GetFiles("*", SearchOption.AllDirectories);
    var directories = 1 + root.EnumerateDirectories("*", SearchOption.AllDirectories).Count();
    var inventory = new Inventory(files.Length, directories, files.Sum(file => file.Length), corpus.DeniedPaths.Count);
    if (inventory.Files != 64 || inventory.LogicalFileBytes > 25 * 1024 * 1024)
        throw new InvalidDataException($"Unexpected real-file inventory: {inventory}");
    return (inventory, timer.Elapsed.TotalMilliseconds);
}

static (Inventory Inventory, double GenerationMs) GenerateSynthetic(SyntheticCatalog catalog)
{
    int files = 0, directories = 0;
    long bytes = 0;
    var timer = Stopwatch.StartNew();
    foreach (var batch in catalog.ReadBatches(batchSize))
    {
        // Time production of the batches, not the consumer's inventory checks.
        timer.Stop();
        foreach (var entry in batch)
        {
            if (entry.Kind == EntryKind.Directory)
                directories++;
            else
            {
                files++;
                bytes += entry.SizeBytes!.Value;
            }
        }
        timer.Start();
    }
    timer.Stop();

    var inventory = new Inventory(files, directories, bytes);
    if (inventory.Entries != 1_000_000)
        throw new InvalidDataException($"Unexpected virtual catalog size: {inventory.Entries}");
    return (inventory, timer.Elapsed.TotalMilliseconds);
}

internal sealed record Inventory(int Files, int Directories, long LogicalFileBytes, int? SimulatedDenials = null)
{
    public int Entries => Files + Directories;
}
