namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>
/// E3 T6: "dotnet Dokoon.Api.dll --self-test-media" re-encodes a tiny built-in PNG and JPEG with the real processor
/// and exits 0, or prints the failure and exits 1. CI and pre-pr run it inside the runtime image, so a missing native
/// Skia library fails the build, not the first upload. Program.cs calls it before building the host.
/// </summary>
public static class MediaSelfTest
{
    public const string Switch = "--self-test-media";

    /// <returns>The process exit code.</returns>
    public static int Run(TextWriter output) => throw new NotImplementedException();
}
