namespace Dokoon.Modules.Media.Tests;

/// <summary>Synthetic images in Fixtures/ (generated once, committed as binary).</summary>
internal static class Fixture
{
    public static byte[] Bytes(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
