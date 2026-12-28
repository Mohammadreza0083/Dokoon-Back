using System.Runtime.CompilerServices;
using System.Security.Cryptography;

internal static class FieldEncryptionTestEnvironment
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        const string activeVariable = "Onboarding__FieldEncryption__ActiveKeyId";
        if (Environment.GetEnvironmentVariable(activeVariable) is null)
        {
            Environment.SetEnvironmentVariable("Onboarding__FieldEncryption__Keys__test", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            Environment.SetEnvironmentVariable(activeVariable, "test");
        }
    }
}
