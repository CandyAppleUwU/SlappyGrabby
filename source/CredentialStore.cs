using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GrabbySlappy;

internal interface ICredentialProvider {
    string Scheme { get; }
    bool IsAvailable { get; }
    string Seal(byte[] data, string purpose);
    byte[] Open(string value, string purpose);
}

internal sealed class DpapiCredentialProvider : ICredentialProvider {
    public string Scheme => "dpapi:v1:";
    public bool IsAvailable => true;

    public string Seal(byte[] data, string purpose) =>
        Scheme + Convert.ToBase64String(ProtectedData.Protect(data, Encoding.UTF8.GetBytes(purpose), DataProtectionScope.CurrentUser));

    public byte[] Open(string value, string purpose) =>
        ProtectedData.Unprotect(Convert.FromBase64String(value[Scheme.Length..]), Encoding.UTF8.GetBytes(purpose), DataProtectionScope.CurrentUser);
}

internal sealed class UnavailableCredentialProvider : ICredentialProvider {
    public string Scheme => string.Empty;
    public bool IsAvailable => false;
    public string Seal(byte[] data, string purpose) => throw new PlatformNotSupportedException();
    public byte[] Open(string value, string purpose) => throw new PlatformNotSupportedException();
}

internal sealed class CredentialStore {
    private const string SyncPurpose = "GrabbySlappy/sync/v1";
    private const string DevPurpose = "GrabbySlappy/dev/v1";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly ICredentialProvider provider;

    internal CredentialStore(ICredentialProvider provider) => this.provider = provider;

    internal bool Available => provider.IsAvailable;

    private string Seal(byte[] data, string purpose) {
        try {
            if(!provider.IsAvailable) throw new PlatformNotSupportedException();
            var value = provider.Seal(data, purpose);
            if(!value.StartsWith(provider.Scheme, StringComparison.Ordinal)) throw new CryptographicException();
            var check = provider.Open(value, purpose);
            try {
                if(!CryptographicOperations.FixedTimeEquals(data, check)) throw new CryptographicException();
            } finally { CryptographicOperations.ZeroMemory(check); }
            return value;
        } finally { CryptographicOperations.ZeroMemory(data); }
    }

    private byte[] Open(string value, string purpose) {
        if(!provider.IsAvailable || value.Length <= provider.Scheme.Length || !value.StartsWith(provider.Scheme, StringComparison.Ordinal))
            throw new CryptographicException();
        return provider.Open(value, purpose);
    }

    internal string CreateSyncKey() => Seal(RandomNumberGenerator.GetBytes(32), SyncPurpose);

    internal string ReadSyncKey(string value) {
        var data = Open(value, SyncPurpose);
        try {
            if(data.Length != 32) throw new CryptographicException();
            return Convert.ToBase64String(data);
        } finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal string ProtectDeveloper(string key) => Seal(Utf8.GetBytes(key), DevPurpose);

    internal string ReadDeveloper(string value) {
        var data = Open(value, DevPurpose);
        try { return Utf8.GetString(data); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    private string? SealLegacy(string? legacy, string? stored) {
        if(stored == null || legacy == null) throw new InvalidDataException();
        if(legacy.Length == 0) return null;
        if(stored.Length != 0 || legacy.Length != 44) throw new InvalidDataException();
        var data = Convert.FromBase64String(legacy);
        if(data.Length != 32 || Convert.ToBase64String(data) != legacy) {
            CryptographicOperations.ZeroMemory(data);
            throw new InvalidDataException();
        }
        return Seal(data, SyncPurpose);
    }

    internal bool Migrate(Settings settings) {
        var main = SealLegacy(settings.SyncKey, settings.ProtectedSyncKey);
        var characters = new List<(CharacterSync Item, string Stored)>();
        foreach(var item in settings.CharacterSyncs.Values)
            if(item != null && SealLegacy(item.Key, item.ProtectedKey) is { } stored) characters.Add((item, stored));
        string? dev = null;
        if(!string.IsNullOrEmpty(settings.DevKey)) {
            if(!string.IsNullOrEmpty(settings.ProtectedDevKey)) throw new InvalidDataException();
            dev = ProtectDeveloper(settings.DevKey);
        }
        if(main != null) {
            settings.ProtectedSyncKey = main;
            settings.SyncKey = string.Empty;
        }
        foreach(var (item, stored) in characters) {
            item.ProtectedKey = stored;
            item.Key = string.Empty;
        }
        if(dev != null) {
            settings.ProtectedDevKey = dev;
            settings.DevKey = string.Empty;
        }
        return main != null || characters.Count > 0 || dev != null;
    }

    private static readonly JsonSerializerOptions FileJson = new() { IncludeFields = true };

    internal CharacterSync ReadFile(string path) {
        var item = JsonSerializer.Deserialize<CharacterSync>(File.ReadAllText(path), FileJson)
            ?? throw new InvalidDataException();
        if(item.Pairs == null) throw new InvalidDataException();
        if(SealLegacy(item.Key, item.ProtectedKey) is { } stored) {
            var migrated = new CharacterSync { ProtectedKey = stored, Pairs = item.Pairs };
            Replace(path, Serialize(migrated), true);
            item = migrated;
        }
        if(item.ProtectedKey.Length == 0) throw new InvalidDataException();
        return item;
    }

    internal string Serialize(CharacterSync item) {
        if(!provider.IsAvailable || !string.IsNullOrEmpty(item.Key) || !item.ProtectedKey.StartsWith(provider.Scheme, StringComparison.Ordinal))
            throw new InvalidDataException();
        return JsonSerializer.Serialize(item, FileJson);
    }

    internal static void Replace(string path, string text, bool overwrite) {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite);
        } finally { File.Delete(temp); }
    }
}
