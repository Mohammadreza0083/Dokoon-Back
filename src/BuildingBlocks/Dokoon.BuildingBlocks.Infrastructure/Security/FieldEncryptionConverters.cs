using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Dokoon.BuildingBlocks.Infrastructure.Security;

/// <summary>Database conversion for a Sheba using the environment key ring.</summary>
public sealed class ShebaEncryptionConverter() : ValueConverter<string, string>(
    value => FieldEncryption.Current.Encrypt(value, FieldEncryption.ShebaAad),
    value => FieldEncryption.Current.DecryptStored(value, FieldEncryption.ShebaAad));

/// <summary>Database conversion for a national ID using the environment key ring.</summary>
public sealed class NationalIdEncryptionConverter() : ValueConverter<string, string>(
    value => FieldEncryption.Current.Encrypt(value, FieldEncryption.NationalIdAad),
    value => FieldEncryption.Current.DecryptStored(value, FieldEncryption.NationalIdAad));
