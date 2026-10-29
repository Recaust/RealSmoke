using System.IO;
using System.Text.RegularExpressions;

namespace RealSmoke.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RunsAloneCollection
{
    public const string Name = "Runs alone";
}

public class RunsAloneCollectionTest
{
    private const string TestDirectory = "RealSmoke.Tests";
    private const string CollectionAttribute = "[Collection(RunsAloneCollection.Name)]";

    // An allocation count read while other tests run in parallel picks up bytes the measured code
    // never allocated; the suite failed about one run in four until these ran alone.
    private static readonly (Regex Pattern, string Reason)[] ReasonsToRunAlone =
    {
        (new Regex(@"\bRealSmoke(Client)?Config\.Instance\s*=[^=]"), "replaces a global config instance"),
        (new Regex(@"\bGC\.GetAllocatedBytesForCurrentThread\b"), "measures its thread's allocations"),
    };

    [Fact]
    public void Tests_that_depend_on_running_alone_never_run_in_parallel()
    {
        foreach (string testFile in Directory.GetFiles(Path.Combine(RepositoryRoot(), TestDirectory), "*.cs"))
        {
            string source = File.ReadAllText(testFile);
            foreach ((Regex pattern, string reason) in ReasonsToRunAlone)
            {
                if (!pattern.IsMatch(source)) continue;

                Assert.True(source.Contains(CollectionAttribute),
                    $"{Path.GetFileName(testFile)} {reason} but is not in {CollectionAttribute}");
            }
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
