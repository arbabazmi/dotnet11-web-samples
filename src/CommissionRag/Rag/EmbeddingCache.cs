using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CommissionRag.Rag;

/// <summary>
/// Persists embeddings in a JSON file so re-runs do not call the embedding model again.
/// The key is a hash of (model, text), so changing the model or editing a chunk
/// invalidates exactly the entries that need it.
/// </summary>
public sealed class EmbeddingCache
{
    private readonly string? _path;
    private readonly Dictionary<string, float[]> _entries;
    private bool _dirty;

    public EmbeddingCache(string? path)
    {
        _path = path;
        _entries = Load(path);
    }

    public int Count => _entries.Count;

    public static string KeyFor(string model, string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(model + "\n" + text)));

    public bool TryGet(string key, out float[] vector) => _entries.TryGetValue(key, out vector!);

    public void Set(string key, float[] vector)
    {
        _entries[key] = vector;
        _dirty = true;
    }

    public void Save()
    {
        if (_path is null || !_dirty) return;
        var dir = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_path, JsonSerializer.Serialize(_entries));
        _dirty = false;
    }

    private static Dictionary<string, float[]> Load(string? path)
    {
        if (path is null || !File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(path)) ?? new();
        }
        catch (JsonException)
        {
            return new(); // a corrupt cache just means we re-embed
        }
    }
}
