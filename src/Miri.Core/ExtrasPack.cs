using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Miri.Core;

/// <summary>
/// A file in layers. Each layer has its own random key, and that key is locked with the key before it plus some words:
/// only the right words open it (AES-GCM's check is the only test there is). Slow on purpose: call it off the UI thread.
/// </summary>
public sealed class ExtrasPack
{
    public const int Rounds = 600_000;
    private const int KeySize = 32, SaltSize = 16;

    /// <param name="Locks">One per accepted wording, each around the same layer key.</param>
    private sealed record Layer(List<Lock> Locks, byte[] Data);
    private sealed record Lock(byte[] Salt, int Rounds, byte[] Key);

    private readonly List<Layer> _layers;
    private ExtrasPack(List<Layer> layers) => _layers = layers;

    public int Count => _layers.Count;

    /// <summary>Null when the file is damaged.</summary>
    public static ExtrasPack? Read(byte[]? file)
    {
        try
        {
            return JsonSerializer.Deserialize<List<Layer>>(file ?? []) is { Count: > 0 } l &&
                   l.All(x => x is { Data: not null, Locks: not null } && x.Locks.All(k => k is { Salt: not null, Key: not null, Rounds: > 0 and <= 10 * Rounds }))
                ? new ExtrasPack(l) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The key of a layer, or null for the wrong words. The first layer needs no key before it.</summary>
    public byte[]? TryKey(int layer, byte[]? before, string words)
    {
        if (layer < 0 || layer >= _layers.Count) return null;
        foreach (var l in _layers[layer].Locks)
            if (Open(l.Key, Derive(before, words, l.Salt, l.Rounds)) is { } key) return key;
        return null;
    }

    public byte[]? Open(int layer, byte[] key) => layer >= 0 && layer < _layers.Count ? Open(_layers[layer].Data, key) : null;

    /// <summary>The other direction: every layer with the wordings that open it.</summary>
    public static byte[] Write(IEnumerable<(string[] Words, byte[] Data)> layers, int rounds = Rounds)
    {
        var all = new List<Layer>();
        byte[]? before = null;
        foreach (var (words, data) in layers)
        {
            var key = RandomNumberGenerator.GetBytes(KeySize);
            var locks = words.Select(w =>
            {
                var salt = RandomNumberGenerator.GetBytes(SaltSize);
                return new Lock(salt, rounds, Seal(key, Derive(before, w, salt, rounds)));
            }).ToList();
            all.Add(new Layer(locks, Seal(data, key)));
            before = key;
        }
        return JsonSerializer.SerializeToUtf8Bytes(all);
    }

    private static byte[] Derive(byte[]? before, string words, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2((byte[])[.. before ?? [], .. Encoding.UTF8.GetBytes(words)], salt, rounds, HashAlgorithmName.SHA256, KeySize);

    private const int NonceSize = 12, TagSize = 16;

    private static byte[] Seal(byte[] plain, byte[] key)
    {
        var box = new byte[NonceSize + TagSize + plain.Length];
        RandomNumberGenerator.Fill(box.AsSpan(0, NonceSize));
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(box.AsSpan(0, NonceSize), plain, box.AsSpan(NonceSize + TagSize), box.AsSpan(NonceSize, TagSize));
        return box;
    }

    private static byte[]? Open(byte[] box, byte[] key)
    {
        if (box.Length < NonceSize + TagSize || key.Length != KeySize) return null;
        var plain = new byte[box.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        try { aes.Decrypt(box.AsSpan(0, NonceSize), box.AsSpan(NonceSize + TagSize), box.AsSpan(NonceSize, TagSize), plain); }
        catch (CryptographicException) { return null; }
        return plain;
    }
}
