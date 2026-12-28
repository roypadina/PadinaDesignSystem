using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PadinaKit;

/// <summary>
/// What the parts remember (guide pages seen, a skipped version, when a card was shown): one small JSON file, keys like
/// "guide.newsSeenVersion". It is not for the app's own settings. Safe from several threads. A file that cannot be read counts as
/// empty and is kept beside the new one; a value that cannot be saved stays in memory and is saved with the next one.
/// </summary>
public sealed class KitStore
{
    private readonly Lock gate = new();
    private readonly string? path;
    private readonly JsonObject values = [];

    /// <param name="path">Null: only in memory, for tests and previews.</param>
    public KitStore(string? path)
    {
        if (path is null || !File.Exists(path)) { this.path = path; return; }
        // There, but it cannot be read: only in memory then. An empty store would be saved over it.
        if (KitFiles.ReadIfThere(path) is not { } data) { Unreadable = true; return; }
        this.path = path;
        if (Parse(data) is { } found) { values = found; return; }
        Unreadable = true;
        try { File.Copy(path, path + ".unreadable", overwrite: true); }
        catch (Exception e) when (KitFiles.IsFileError(e)) { }
    }

    /// <summary>The file was there and could not be read, or was damaged: what the user chose earlier is not known.</summary>
    internal bool Unreadable { get; }

    public static KitStore For(KitApp app) => new(Path.Combine(app.DataFolder, "kit.json"));

    public string? Text(string key) => Read<string>(key);
    public bool? Flag(string key) => Read<bool?>(key);
    public long? Number(string key) => Read<long?>(key);

    public DateTimeOffset? Date(string key) =>
        DateTimeOffset.TryParse(Text(key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date : null;

    /// <summary>A copy: change it and give it back with <see cref="Set(string, JsonNode?)"/>.</summary>
    public JsonNode? Node(string key)
    {
        lock (gate) return values[key]?.DeepClone();
    }

    public void Set(string key, string? value) => Set(key, value is null ? null : JsonValue.Create(value));
    public void Set(string key, bool value) => Set(key, JsonValue.Create(value));
    public void Set(string key, long value) => Set(key, JsonValue.Create(value));
    public void Set(string key, DateTimeOffset value) => Set(key, value.ToString("O", CultureInfo.InvariantCulture));

    /// <summary>Null removes the key.</summary>
    public void Set(string key, JsonNode? value)
    {
        lock (gate)
        {
            if (value is null) values.Remove(key);
            else values[key] = value.Parent is null ? value : value.DeepClone();
            Save();
        }
    }

    public void Remove(params ReadOnlySpan<string> keys)
    {
        lock (gate)
        {
            foreach (var key in keys) values.Remove(key);
            Save();
        }
    }

    private T? Read<T>(string key)
    {
        lock (gate)
        {
            try { return values[key] is JsonValue value && value.TryGetValue<T>(out var found) ? found : default; }
            catch (InvalidOperationException) { return default; }
        }
    }

    private static JsonObject? Parse(byte[] data)
    {
        try
        {
            if (JsonNode.Parse(data) is not JsonObject found) return null;
            _ = found.Count;  // a key that is there twice shows only now
            return found;
        }
        catch (Exception e) when (e is JsonException or ArgumentException) { return null; }
    }

    private void Save()
    {
        if (path is null) return;
        try { KitFiles.Write(path, Encoding.UTF8.GetBytes(values.ToJsonString(new JsonSerializerOptions { WriteIndented = true }))); }
        catch (Exception e) when (KitFiles.IsFileError(e)) { }
    }
}
