using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

namespace AuFileExplorer.Tests;

[TestClass]
public sealed class ArchitectureTests
{
    [TestMethod]
    public void CoreHasNoPresentationFrameworkReference()
    {
        string[] uiLibraries =
        [
            "PresentationFramework", "PresentationCore", "WindowsFormsIntegration",
            "System.Windows.Forms", "Microsoft.UI.Xaml", "Microsoft.WinUI",
            "Microsoft.WindowsAppSDK.WinUI", "Microsoft.Maui.Controls", "Avalonia"
        ];

        var dependencies = ResolveCoreDependencies();
        var violations = dependencies.Where(name => uiLibraries.Any(library =>
            name.Equals(library, StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(library + ".", StringComparison.OrdinalIgnoreCase))).ToArray();

        Assert.IsEmpty(violations, $"Core must not depend on UI libraries: {string.Join(", ", violations)}");
    }

    private static string[] ResolveCoreDependencies()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AuFileExplorer.sln")))
            root = root.Parent;

        Assert.IsNotNull(root, "Could not locate AuFileExplorer.sln.");

        // Unused WPF references can be absent from the compiled assembly.
        var configuration = typeof(ArchitectureTests).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        using var msbuild = Process.Start(new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root.FullName,
            ArgumentList =
            {
                "msbuild", @"AuFileExplorer.Core\AuFileExplorer.Core.csproj",
                "-nologo", $"-property:Configuration={configuration}",
                "-target:ResolveReferences", "-getItem:ReferencePath", "-getProperty:ProjectAssetsFile"
            },
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.IsNotNull(msbuild);
        var output = msbuild.StandardOutput.ReadToEnd();
        msbuild.WaitForExit();
        Assert.AreEqual(0, msbuild.ExitCode, output);

        using var result = JsonDocument.Parse(output);
        var assemblies = result.RootElement.GetProperty("Items").GetProperty("ReferencePath")
            .EnumerateArray().Select(item => item.GetProperty("Filename").GetString()!).ToArray();
        Assert.IsNotEmpty(assemblies);

        // NuGet's restore graph also covers transitive packages without a compile-time assembly.
        var assetsPath = result.RootElement.GetProperty("Properties").GetProperty("ProjectAssetsFile").GetString()!;
        using var assets = JsonDocument.Parse(File.ReadAllBytes(assetsPath));
        var packages = assets.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(library => library.Name.Split('/')[0]);
        return assemblies.Union(packages, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
