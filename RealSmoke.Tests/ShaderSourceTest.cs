using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RealSmoke.Tests;

// The engine hands a shader to the driver with its length measured in .NET characters while the
// buffer itself is UTF-8, so every character outside ASCII costs the end of the file one byte per
// extra byte it occupies. A single em-dash in a comment silently truncates the last two bytes of
// the shader, the final statement loses its terminator, and the whole program fails to compile with
// an error pointing at a line that is perfectly correct. Nothing in the mod's own build can catch
// that, so the shaders are held to ASCII here.
public class ShaderSourceTest
{
    private const string ShaderDirectory = "RealSmoke/assets/realsmoke/shaders";

    public static IEnumerable<object[]> EveryShader()
    {
        foreach (string shader in Directory.GetFiles(Path.Combine(RepositoryRoot(), ShaderDirectory)))
        {
            yield return new object[] { Path.GetFileName(shader) };
        }
    }

    [Fact]
    public void The_shaders_are_found_at_all_so_an_empty_sweep_cannot_pass_for_a_clean_one()
    {
        Assert.NotEmpty(EveryShader());
    }

    [Theory]
    [MemberData(nameof(EveryShader))]
    public void A_shader_is_pure_ascii_so_the_driver_receives_all_of_it(string fileName)
    {
        string path = Path.Combine(RepositoryRoot(), ShaderDirectory, fileName);
        string source = File.ReadAllText(path);
        int excessBytes = Encoding.UTF8.GetByteCount(source) - source.Length;

        Assert.True(excessBytes == 0,
            $"{fileName} would reach the driver {excessBytes} byte(s) short, losing "
            + $"\"{Tail(source, excessBytes)}\" from its end. {FirstOffender(source)}");
    }

    private const string ParticleSources = "RealSmoke/src/Client/Particles/";
    private const string NoiseTextureBinder = ParticleSources + "SmokeNoiseTexture.cs";

    // A uniform the C# never sets holds zero, and one it sets under a misspelled name throws, so each
    // shader's declarations are checked against the files that bind them.
    public static IEnumerable<object[]> ShadersAndTheirBinders()
    {
        string textureBinder = ParticleSources + "SmokeShaderTextures.cs";
        yield return new object[] { "particlessphere", new[] { ParticleSources + "SphereParticleSystem.cs", NoiseTextureBinder, textureBinder } };
        yield return new object[] { "smokeimmersion", new[] { ParticleSources + "SmokeImmersionRenderer.cs", NoiseTextureBinder, textureBinder } };
        yield return new object[] { "smokewisps", new[] { ParticleSources + "SmokeWispRenderer.cs", NoiseTextureBinder, textureBinder } };
    }

    [Theory]
    [MemberData(nameof(ShadersAndTheirBinders))]
    public void Every_locally_declared_shader_uniform_is_bound_by_the_renderer(string shaderName, string[] binders)
    {
        StringBuilder binderSource = new StringBuilder();
        foreach (string binder in binders) binderSource.Append(File.ReadAllText(Path.Combine(RepositoryRoot(), binder)));
        string[] stages = Directory.GetFiles(Path.Combine(RepositoryRoot(), ShaderDirectory), shaderName + ".*sh");

        Assert.NotEmpty(stages);
        foreach (string stage in stages)
        {
            foreach (Match declaration in Regex.Matches(File.ReadAllText(stage), @"\buniform\s+\w+(?:\[\w+\])?\s+(\w+)\s*;"))
            {
                string uniform = declaration.Groups[1].Value;
                Assert.True(binderSource.ToString().Contains("\"" + uniform + "\""),
                    $"{Path.GetFileName(stage)} declares {uniform}, which none of {string.Join(", ", binders)} binds");
            }
        }
    }

    [Fact]
    public void The_immersion_pass_has_room_for_every_faded_particle_the_client_gathers()
    {
        string source = File.ReadAllText(Path.Combine(RepositoryRoot(), ShaderDirectory, "smokeimmersion.fsh"));
        Match capacity = Regex.Match(source, @"\bconst\s+int\s+MaxFadedParticles\s*=\s*(\d+)\s*;");

        Assert.True(capacity.Success, "smokeimmersion.fsh no longer declares MaxFadedParticles");
        Assert.Equal(SphereParticleImmersion.FadedParticleCapacity, int.Parse(capacity.Groups[1].Value));
    }

    private static string Tail(string source, int excessBytes)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        return excessBytes <= 0 || excessBytes > utf8.Length
            ? string.Empty
            : Encoding.UTF8.GetString(utf8, source.Length, excessBytes);
    }

    private static string FirstOffender(string source)
    {
        string[] lines = source.Split('\n');

        for (int line = 0; line < lines.Length; line++)
        {
            foreach (char character in lines[line])
            {
                if (character < 128) continue;
                return $"First non-ASCII character is U+{(int)character:X4} on line {line + 1}.";
            }
        }

        return string.Empty;
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo directory = new DirectoryInfo(Directory.GetCurrentDirectory());

        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, ShaderDirectory))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"no ancestor of {Directory.GetCurrentDirectory()} contains {ShaderDirectory}");
    }
}
