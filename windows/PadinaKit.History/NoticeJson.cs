using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PadinaKit;

internal sealed class NoticeFields : IEquatable<NoticeFields>
{
    internal static readonly NoticeFields Empty = new(new(StringComparer.Ordinal));
    private readonly SortedDictionary<string, string> fields;

    private NoticeFields(SortedDictionary<string, string> fields) => this.fields = fields;

    internal static NoticeFields Read(JsonElement value, params string[] known)
    {
        SortedDictionary<string, string>? fields = null;
        foreach (var item in value.EnumerateObject())
        {
            if (known.Contains(item.Name)) continue;
            using var data = new MemoryStream();
            using (var writer = NoticeJson.Writer(data)) WriteValue(writer, item.Value);
            (fields ??= new(StringComparer.Ordinal))[item.Name] =
                System.Text.Encoding.UTF8.GetString(data.GetBuffer(), 0, (int)data.Length);
        }
        return fields is null ? Empty : new(fields);
    }

    private static void WriteValue(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var item in value.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(item.Name);
                    WriteValue(writer, item.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) WriteValue(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    internal bool IsEmpty => fields.Count == 0;

    internal void Write(Utf8JsonWriter writer, SortedDictionary<string, Action> known)
    {
        foreach (var key in fields.Keys.Concat(known.Keys).Order(StringComparer.Ordinal))
        {
            writer.WritePropertyName(key);
            if (known.TryGetValue(key, out var write)) write();
            else writer.WriteRawValue(fields[key], skipInputValidation: true);
        }
    }

    public bool Equals(NoticeFields? other) => ReferenceEquals(this, other) ||
        other is not null && fields.SequenceEqual(other.fields);

    public override bool Equals(object? value) => value is NoticeFields other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var pair in fields) hash.Add(pair);
        return hash.ToHashCode();
    }
}

internal static class NoticeJson
{
    internal static Utf8JsonWriter Writer(Stream stream) =>
        new(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    internal static NoticeEntry Entry(JsonElement value)
    {
        var refs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in value.GetProperty("refs").EnumerateObject()) refs[item.Name] = Required(item.Value);
        return new()
        {
            Id = value.GetProperty("id").GetGuid(),
            Kind = Required(value.GetProperty("kind")),
            Title = Required(value.GetProperty("title")),
            Place = Required(value.GetProperty("place")),
            Text = Optional(value, "text"),
            Refs = refs,
            Steps = value.GetProperty("steps").EnumerateArray().Select(Step).ToArray(),
            Extra = NoticeFields.Read(value, "id", "kind", "title", "place", "text", "refs", "steps")
        };
    }

    internal static NoticeStep Step(JsonElement value) =>
        new(value.GetProperty("at").GetDateTimeOffset(), Required(value.GetProperty("what")),
            Required(value.GetProperty("who")), Optional(value, "code"), Optional(value, "name"),
            value.TryGetProperty("until", out var until) && until.ValueKind != JsonValueKind.Null
                ? until.GetDateTimeOffset() : null)
        {
            Extra = NoticeFields.Read(value, "at", "what", "who", "code", "name", "until")
        };

    private static string Required(JsonElement value) => value.GetString() ?? throw new JsonException();
    private static string? Optional(JsonElement value, string key) =>
        value.TryGetProperty(key, out var item) ? item.GetString() : null;
    private static string Id(Guid id) => id.ToString("D").ToUpperInvariant();
    private static string Date(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    internal static void Header(Stream file, NoticeFields extra, bool limited) => Line(file, writer =>
    {
        var fields = new SortedDictionary<string, Action>(StringComparer.Ordinal)
        {
            ["notices"] = () => writer.WriteNumberValue(1)
        };
        if (limited) fields["limited"] = () => writer.WriteBooleanValue(true);
        extra.Write(writer, fields);
    });

    internal static void Entry(Stream file, NoticeEntry entry)
    {
        // Keep added fields on step records at their original level when rewriting.
        var embedded = entry.Steps.TakeWhile(step => step.RecordExtra.IsEmpty).ToArray();
        Line(file, writer => entry.RecordExtra.Write(writer, new(StringComparer.Ordinal)
        {
            ["entry"] = () => WriteEntry(writer, entry, embedded)
        }));
        foreach (var step in entry.Steps.Skip(embedded.Length)) Step(file, entry.Id, step);
    }

    private static void WriteEntry(Utf8JsonWriter writer, NoticeEntry entry, IReadOnlyList<NoticeStep> embedded)
    {
        writer.WriteStartObject();
        var fields = new SortedDictionary<string, Action>(StringComparer.Ordinal)
        {
            ["id"] = () => writer.WriteStringValue(Id(entry.Id)),
            ["kind"] = () => writer.WriteStringValue(entry.Kind),
            ["place"] = () => writer.WriteStringValue(entry.Place),
            ["refs"] = () => WriteRefs(writer, entry),
            ["steps"] = () =>
            {
                writer.WriteStartArray();
                foreach (var step in embedded) WriteStep(writer, step);
                writer.WriteEndArray();
            },
            ["title"] = () => writer.WriteStringValue(entry.Title)
        };
        if (entry.Text is not null) fields["text"] = () => writer.WriteStringValue(entry.Text);
        entry.Extra.Write(writer, fields);
        writer.WriteEndObject();
    }

    internal static void Step(Stream file, Guid id, NoticeStep step) =>
        Line(file, writer => step.RecordExtra.Write(writer, new(StringComparer.Ordinal)
        {
            ["id"] = () => writer.WriteStringValue(Id(id)),
            ["step"] = () => WriteStep(writer, step)
        }));

    private static void WriteStep(Utf8JsonWriter writer, NoticeStep step)
    {
        writer.WriteStartObject();
        var fields = new SortedDictionary<string, Action>(StringComparer.Ordinal)
        {
            ["at"] = () => writer.WriteStringValue(Date(step.At)),
            ["what"] = () => writer.WriteStringValue(step.What),
            ["who"] = () => writer.WriteStringValue(step.Who)
        };
        if (step.Code is not null) fields["code"] = () => writer.WriteStringValue(step.Code);
        if (step.Name is not null) fields["name"] = () => writer.WriteStringValue(step.Name);
        if (step.Until is { } until) fields["until"] = () => writer.WriteStringValue(Date(until));
        step.Extra.Write(writer, fields);
        writer.WriteEndObject();
    }

    private static void WriteRefs(Utf8JsonWriter writer, NoticeEntry entry)
    {
        writer.WriteStartObject();
        foreach (var item in entry.Refs.OrderBy(item => item.Key, StringComparer.Ordinal))
            writer.WriteString(item.Key, item.Value);
        writer.WriteEndObject();
    }

    private static void Line(Stream file, Action<Utf8JsonWriter> write)
    {
        using (var writer = Writer(file))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        file.WriteByte((byte)'\n');
    }
}
