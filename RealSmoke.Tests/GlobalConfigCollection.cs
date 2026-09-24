using System.IO;
using System.Text.RegularExpressions;

namespace RealSmoke.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GlobalConfigCollection
{
    public const string Name = "Global configuration";
}

public class GlobalConfigCollectionTest
{
    private const string TestDirectory = "RealSmoke.Tests";
    private static readonly Regex ReplacesGlobalConfig = new Regex(@"\bRealSmoke(Client)?Config\.Instance\s*=[^=]");
    private const string CollectionAttribute = "[Collection(GlobalConfigCollection.Name)]";

    [Fact]
    public void Tests_that_replace_a_global_config_never_run_in_parallel()
    {
        foreach (string testFile in Directory.GetFiles(Path.Combine(RepositoryRoot(), TestDirectory), "*.cs"))
        {
            string source = File.ReadAllText(testFile);
            if (!ReplacesGlobalConfig.IsMatch(source)) continue;

            Assert.True(source.Contains(CollectionAttribute),
                $"{Path.GetFileName(testFile)} replaces a global config instance but is not in {CollectionAttribute}");
        }
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, TestDirectory))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"no ancestor of {Directory.GetCurrentDirectory()} contains {TestDirectory}");
    }
}
