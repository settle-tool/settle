using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Settle.Settings;

/// <summary>
/// Edits one member of a JSON text in place, leaving every other character as it was. Parsing and rewriting a file
/// that another program owns could change its numbers, escapes, or layout.
/// </summary>
internal static class JsonText
{
    /// <summary>Sets a member's value, adding the member at the start of its object if it is missing.</summary>
    /// <param name="path">The member's name, preceded by the names of the objects it is in, which must exist.</param>
    /// <param name="json">The value as JSON.</param>
    public static string Set(string text, IReadOnlyList<string> path, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var place = Find(bytes, path);
        if (place.Member is { } member)
            return Splice(bytes, member.Value, json);
        var name = JsonEncodedText.Encode(path[^1], JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        return Splice(bytes, place.ObjectStart..place.ObjectStart, $"\"{name}\":{json}{(place.ObjectIsEmpty ? "" : ",")}");
    }

    /// <summary>Removes a member and the comma that separates it from its neighbor. A missing member is not an error.</summary>
    public static string Remove(string text, IReadOnlyList<string> path)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return Find(bytes, path).Member is { } member ? Splice(bytes, member.WithComma, "") : text;
    }

    /// <param name="Value">Where the value is.</param>
    /// <param name="WithComma">What to remove to remove the member.</param>
    readonly record struct Member(Range Value, Range WithComma);

    /// <param name="ObjectStart">Just inside the object that holds, or would hold, the member.</param>
    readonly record struct Place(Member? Member, int ObjectStart, bool ObjectIsEmpty);

    static Place Find(byte[] bytes, IReadOnlyList<string> path)
    {
        var reader = new Utf8JsonReader(bytes);
        reader.Read();
        for (var depth = 0; ; depth++)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new InvalidOperationException($"There is no object to hold '{string.Join('.', path)}'.");
            var objectStart = (int)reader.BytesConsumed;
            var previousEnd = objectStart;
            var isEmpty = true;
            while (true)
            {
                reader.Read();
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    return depth == path.Count - 1
                        ? new Place(null, objectStart, isEmpty)
                        : throw new InvalidOperationException($"There is no object to hold '{string.Join('.', path)}'.");
                }
                var nameStart = (int)reader.TokenStartIndex;
                var found = reader.ValueTextEquals(path[depth]);
                reader.Read();
                if (found && depth < path.Count - 1)
                    break; // into this object
                var valueStart = (int)reader.TokenStartIndex;
                reader.Skip();
                var valueEnd = (int)reader.BytesConsumed;
                if (found)
                {
                    var next = valueEnd;
                    while (bytes[next] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                        next++;
                    var withComma = bytes[next] == (byte)',' ? nameStart..(next + 1)
                        : isEmpty ? nameStart..valueEnd
                        : previousEnd..valueEnd;
                    return new Place(new Member(valueStart..valueEnd, withComma), objectStart, isEmpty);
                }
                previousEnd = valueEnd;
                isEmpty = false;
            }
        }
    }

    static string Splice(byte[] bytes, Range range, string replacement) =>
        Encoding.UTF8.GetString([.. bytes[..range.Start], .. Encoding.UTF8.GetBytes(replacement), .. bytes[range.End..]]);
}
