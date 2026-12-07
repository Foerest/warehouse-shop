using System.Reflection;
using System.Text.Json;
using WarehouseShop.Application.Warehouses;
using WarehouseShop.Domain.Entities;

namespace WarehouseShop.UnitTests;

public sealed class ArchitectureAndQualityInvariantTests
{
    [Fact]
    public void Domain_assembly_has_zero_external_dependencies()
    {
        AssemblyName[] referenced = typeof(Warehouse).Assembly.GetReferencedAssemblies();

        Assert.All(referenced, r => Assert.True(
            r.Name is not null &&
            (r.Name.StartsWith("System.", StringComparison.Ordinal) ||
             string.Equals(r.Name, "System", StringComparison.Ordinal) ||
             string.Equals(r.Name, "mscorlib", StringComparison.Ordinal) ||
             string.Equals(r.Name, "netstandard", StringComparison.Ordinal)),
            $"Domain must not reference '{r.Name}'."));
    }

    [Fact]
    public void Application_assembly_depends_only_on_Domain()
    {
        AssemblyName[] referenced = typeof(BuyWarehouseVehiclesHandler).Assembly.GetReferencedAssemblies();

        Assert.All(referenced, r => Assert.True(
            r.Name is not null &&
            (r.Name.StartsWith("System.", StringComparison.Ordinal) ||
             string.Equals(r.Name, "System", StringComparison.Ordinal) ||
             string.Equals(r.Name, "mscorlib", StringComparison.Ordinal) ||
             string.Equals(r.Name, "netstandard", StringComparison.Ordinal) ||
             string.Equals(r.Name, "WarehouseShop.Domain", StringComparison.Ordinal)),
            $"Application must not reference '{r.Name}'."));
    }

    [Fact]
    public async Task Infrastructure_source_contains_no_sync_over_async_calls()
    {
        string repoRoot = FindRepositoryRoot();
        string infraDir = Path.Combine(repoRoot, "src", "WarehouseShop.Infrastructure");

        foreach (string csFile in Directory.GetFiles(infraDir, "*.cs", SearchOption.AllDirectories))
        {
            string content = await File.ReadAllTextAsync(csFile, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(".GetAwaiter().GetResult()", content, StringComparison.Ordinal);
            Assert.DoesNotContain(".Result", content, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Committed_appsettings_contain_no_cosmos_account_keys()
    {
        string repoRoot = FindRepositoryRoot();
        string[] configFiles =
        [
            Path.Combine(repoRoot, "src", "WarehouseShop.Api", "appsettings.json"),
            Path.Combine(repoRoot, "src", "WarehouseShop.Api", "appsettings.Development.json"),
        ];

        foreach (string file in configFiles)
        {
            string json = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            using JsonDocument doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("CosmosDb", out JsonElement cosmosSection) &&
                cosmosSection.TryGetProperty("AccountKey", out JsonElement accountKey))
            {
                Assert.True(string.IsNullOrWhiteSpace(accountKey.GetString()), $"{file} must not store CosmosDb:AccountKey.");
            }
        }
    }

    [Fact]
    public async Task No_legacy_template_TodoItems_namespaces_remain()
    {
        string repoRoot = FindRepositoryRoot();
        string srcDir = Path.Combine(repoRoot, "src");

        foreach (string csFile in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            string content = await File.ReadAllTextAsync(csFile, TestContext.Current.CancellationToken);
            Assert.DoesNotContain("TodoItems", content, StringComparison.Ordinal);
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WarehouseShop.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate WarehouseShop.slnx above test binary directory.");
    }
}
