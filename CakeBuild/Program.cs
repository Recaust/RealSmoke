using System;
using System.Diagnostics;
using System.IO;
using Cake.Common;
using Cake.Common.IO;
using Cake.Common.Tools.DotNet;
using Cake.Common.Tools.DotNet.Clean;
using Cake.Common.Tools.DotNet.Publish;
using Cake.Common.Tools.DotNet.Test;
using Cake.Core;
using Cake.Frosting;
using Cake.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

public static class Program
{
    public static int Main(string[] args)
    {
        return new CakeHost()
            .UseContext<BuildContext>()
            .Run(args);
    }
}

public class BuildContext : FrostingContext
{
    public const string ProjectName = "RealSmoke";
    public const string TestProjectName = "RealSmoke.Tests";
    public string BuildConfiguration { get; set; }
    public string Version { get; }
    public string Name { get; }
    public bool SkipJsonValidation { get; set; }
    public bool SkipAgentChecks { get; set; }
    public bool SkipTests { get; set; }

    public BuildContext(ICakeContext context)
        : base(context)
    {
        BuildConfiguration = context.Argument("configuration", "Release");
        SkipJsonValidation = context.Argument("skipJsonValidation", false);
        SkipAgentChecks = context.Argument("skipAgentChecks", false);
        SkipTests = context.Argument("skipTests", false);
        var modInfo = context.DeserializeJsonFromFile<ModInfo>($"../{BuildContext.ProjectName}/modinfo.json");
        Version = modInfo.Version;
        Name = modInfo.ModID;
    }
}

[TaskName("AgentChecks")]
public sealed class AgentChecksTask : FrostingTask<BuildContext>
{
    private const string RepositoryRoot = "..";

    private static readonly string[][] InterpreterCandidates =
    {
        new[] { "python3" },
        new[] { "py", "-3" },
        new[] { "python" },
    };

    private static readonly string[][] Checks =
    {
        new[] { "-m", "unittest", "discover", "-s", ".agents/tools", "-t", ".agents/tools", "-p", "*_test.py" },
        new[] { ".agents/tools/check.py" },
    };

    public override void Run(BuildContext context)
    {
        if (context.SkipAgentChecks)
        {
            return;
        }

        var interpreter = FindInterpreter();
        if (interpreter == null)
        {
            throw new Exception(
                "No Python interpreter found, so the agent documentation checks could not run. "
                + "Install Python 3, or pass --skipAgentChecks=true to build without them. "
                + "A check that silently does not run is worse than no check.");
        }

        foreach (var check in Checks)
        {
            var exitCode = Run(interpreter, check);
            if (exitCode != 0)
            {
                throw new Exception($"Agent documentation checks failed (exit code {exitCode}).");
            }
        }
    }

    private static string[] FindInterpreter()
    {
        foreach (var candidate in InterpreterCandidates)
        {
            try
            {
                if (Run(candidate, new[] { "--version" }) == 0)
                {
                    return candidate;
                }
            }
            catch (Exception)
            {
                // The interpreter is simply not installed under this name; try the next.
            }
        }
        return null;
    }

    private static int Run(string[] interpreter, string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = interpreter[0],
            WorkingDirectory = RepositoryRoot,
            UseShellExecute = false,
        };
        foreach (var argument in interpreter[1..])
        {
            startInfo.ArgumentList.Add(argument);
        }
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo);
        process.WaitForExit();
        return process.ExitCode;
    }
}

[TaskName("ValidateJson")]
public sealed class ValidateJsonTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        if (context.SkipJsonValidation)
        {
            return;
        }
        var jsonFiles = context.GetFiles($"../{BuildContext.ProjectName}/assets/**/*.json");
        foreach (var file in jsonFiles)
        {
            try
            {
                var json = File.ReadAllText(file.FullPath);
                JToken.Parse(json);
            }
            catch (JsonException ex)
            {
                throw new Exception($"Validation failed for JSON file: {file.FullPath}{Environment.NewLine}{ex.Message}", ex);
            }
        }
    }
}

[TaskName("Build")]
[IsDependentOn(typeof(AgentChecksTask))]
[IsDependentOn(typeof(ValidateJsonTask))]
public sealed class BuildTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.DotNetClean($"../{BuildContext.ProjectName}/{BuildContext.ProjectName}.csproj",
            new DotNetCleanSettings
            {
                Configuration = context.BuildConfiguration
            });


        context.DotNetPublish($"../{BuildContext.ProjectName}/{BuildContext.ProjectName}.csproj",
            new DotNetPublishSettings
            {
                Configuration = context.BuildConfiguration
            });
    }
}

[TaskName("Test")]
[IsDependentOn(typeof(BuildTask))]
public sealed class TestTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        if (context.SkipTests)
        {
            return;
        }

        context.DotNetTest($"../{BuildContext.TestProjectName}/{BuildContext.TestProjectName}.csproj",
            new DotNetTestSettings
            {
                Configuration = context.BuildConfiguration
            });
    }
}

[TaskName("Package")]
[IsDependentOn(typeof(TestTask))]
public sealed class PackageTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists("../Releases");
        context.CleanDirectory("../Releases");
        context.EnsureDirectoryExists($"../Releases/{context.Name}");
        context.CopyFiles($"../{BuildContext.ProjectName}/bin/{context.BuildConfiguration}/Mods/mod/publish/*", $"../Releases/{context.Name}");
        context.CopyDirectory($"../{BuildContext.ProjectName}/assets", $"../Releases/{context.Name}/assets");
        context.CopyFile($"../{BuildContext.ProjectName}/modinfo.json", $"../Releases/{context.Name}/modinfo.json");
        if (context.FileExists($"../{BuildContext.ProjectName}/modicon.png"))
        {
            context.CopyFile($"../{BuildContext.ProjectName}/modicon.png", $"../Releases/{context.Name}/modicon.png");
        }
        context.Zip($"../Releases/{context.Name}", $"../Releases/{context.Name}_{context.Version}.zip");
    }
}

[TaskName("Default")]
[IsDependentOn(typeof(PackageTask))]
public class DefaultTask : FrostingTask
{
}