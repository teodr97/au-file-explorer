using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]
#if BROWSER
[assembly: AssemblyProduct("Internet Explorer (test fixture)")]
[assembly: AssemblyTitle("Fictional Internet Explorer browser")]
#else
[assembly: AssemblyProduct("Paper Viewer (test fixture)")]
[assembly: AssemblyTitle("Fictional document viewer")]
#endif

internal static class ExecutableFixture
{
    public static void Main() { }
}
