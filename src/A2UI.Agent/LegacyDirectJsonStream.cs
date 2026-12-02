using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>One delta from a legacy Direct JSON response.</summary>
/// <param name="Text">Conversational text.</param>
/// <param name="Messages">Ordered, owned legacy agent envelopes.</param>
/// <param name="Error">A diagnostic for a rejected block when recovery is enabled.</param>
public sealed record LegacyStreamPart(string? Text = null, IReadOnlyList<JsonElement>? Messages = null, A2uiDiagnostic? Error = null);

/// <summary>Incrementally validates and reads A2UI 0.9 and 0.9.1 Direct JSON responses.</summary>
public sealed class LegacyDirectJsonStream
{
    private readonly DirectJsonStream _stream;

    /// <summary>Starts a response against the supplied headless legacy state.</summary>
    /// <param name="state">The state to update as deltas are emitted.</param>
    /// <param name="progressiveKeys">Property names whose string values may be emitted before completion.</param>
    /// <param name="wrapped">Whether the response uses Direct JSON sentinel tags.</param>
    /// <param name="continueAfterRejectedBlock">Whether a rejected block produces an error part and scanning resumes.</param>
    /// <param name="maxCharacters">Maximum UTF-16 code units per response.</param>
    public LegacyDirectJsonStream(LegacySurfaceState state, IEnumerable<string>? progressiveKeys = null, bool wrapped = true,
        bool continueAfterRejectedBlock = false, int maxCharacters = 1_048_576)
    {
        _stream = new DirectJsonStream(state, progressiveKeys, wrapped, continueAfterRejectedBlock, maxCharacters);
    }

    /// <summary>Preserves conversational whitespace and combines text immediately before a payload with that payload.</summary>
    public bool PreserveTextWhitespace
    {
        get => _stream.PreserveLegacyText;
        init => _stream.PreserveLegacyText = value;
    }

    /// <summary>Reports invalid complete messages when their JSON object closes.</summary>
    public bool ReportCompleteMessageErrors
    {
        get => _stream.ReportLegacyMessageErrors;
        init => _stream.ReportLegacyMessageErrors = value;
    }

    /// <summary>Repairs mismatched closing delimiters in complete legacy payloads and accepts a new block after an abandoned one.</summary>
    public bool RepairMalformedBlocks
    {
        get => _stream.RepairLegacyBlocks;
        init => _stream.RepairLegacyBlocks = value;
    }

    /// <summary>Suppresses deletions that target a surface absent from the legacy state.</summary>
    public bool IgnoreUnknownSurfaceDeletes
    {
        get => _stream.IgnoreLegacyUnknownDeletes;
        init => _stream.IgnoreLegacyUnknownDeletes = value;
    }

    /// <summary>Whether the parser is currently reading a payload block.</summary>
    public bool InBlock => _stream.InBlock;

    /// <summary>Consumes one chunk and transfers responsibility for delivering the returned deltas to the caller.</summary>
    /// <param name="chunk">The next response segment.</param>
    /// <param name="parts">The ordered deltas accepted at this boundary.</param>
    /// <param name="final">Whether this is the final chunk.</param>
    /// <param name="cancellationToken">Cancels before processing this chunk.</param>
    /// <returns>The terminal diagnostic, or null on success.</returns>
    public A2uiDiagnostic? Read(string chunk, out IReadOnlyList<LegacyStreamPart> parts, bool final = false,
        CancellationToken cancellationToken = default)
    {
        var error = _stream.Read(chunk, out var decoded, final, cancellationToken);
        var output = new List<LegacyStreamPart>(decoded.Count);
        foreach (var part in decoded)
        {
            var messages = part.Messages is null ? null :
                Array.AsReadOnly(part.Messages.Select(message => message.Envelope).ToArray());
            if (PreserveTextWhitespace && messages is not null && output.Count != 0 &&
                output[^1] is { Text: not null, Messages: null, Error: null } previous)
                output[^1] = previous with { Messages = messages };
            else
                output.Add(new(part.Text, messages, part.Error));
        }
        parts = output.AsReadOnly();
        return error;
    }
}

public sealed partial class DirectJsonStream
{
    internal bool PreserveLegacyText { get; set; }
    internal bool ReportLegacyMessageErrors { get; set; }
    internal bool RepairLegacyBlocks { get; set; }
    internal bool IgnoreLegacyUnknownDeletes { get; set; }

    internal DirectJsonStream(LegacySurfaceState state, IEnumerable<string>? progressiveKeys, bool wrapped,
        bool recover, int maxCharacters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);
        _legacy = state ?? throw new ArgumentNullException(nameof(state));
        _keys = new(progressiveKeys ?? [], StringComparer.Ordinal);
        _wrapped = wrapped;
        _recover = recover;
        _limit = maxCharacters;
        InBlock = !wrapped;
    }

    private static A2uiDiagnostic? DecodeLegacy(string raw, List<WireMessage> messages)
    {
        if (DirectJson.ParseV091Payload(raw, out var payload, normaliseApostrophes: false) is { } error)
            return error;
        foreach (var entry in payload.EnumerateArray())
        {
            if (LegacyWire.ReadAgentMessage(Encoding.UTF8.GetBytes(entry.GetRawText()), out var envelope) is { } diagnostic)
                return diagnostic;
            messages.Add(WireMessage.FromLegacyEnvelope(envelope));
        }
        return null;
    }

    private A2uiDiagnostic? FlushLegacy(bool closed, List<StreamPart> output, Func<A2uiDiagnostic, A2uiDiagnostic?> reject)
    {
        var raw = DirectJson.Clean(_body.ToString());
        if (raw.Length == 0 && !closed)
            return null;
        var candidates = new List<WireMessage>();
        var complete = 0;
        var diagnostic = closed ? DecodeLegacy(raw, candidates) : Preview(raw, candidates, out _, out complete);
        if (closed && RepairLegacyBlocks && diagnostic?.Code == "ParseError")
        {
            candidates.Clear();
            diagnostic = DecodeLegacy(RepairLegacyDelimiters(raw), candidates);
        }
        if (diagnostic is not null && (closed || ReportLegacyMessageErrors))
            return reject(ReportLegacyMessageErrors && diagnostic.Code == "ValidationError"
                ? diagnostic with { Message = "Validation failed: " + diagnostic.Message }
                : diagnostic);

        var accepted = new List<WireMessage>();
        LegacySurfaceState? candidate = null;
        var touched = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Count; i++)
        {
            var message = candidates[i];
            if (i < _emitted.Count && message.Envelope.GetRawText() == _emitted[i])
                continue;
            var surfaceId = message.Payload.GetProperty("surfaceId").GetString()!;
            if (IgnoreLegacyUnknownDeletes && message.Kind == "deleteSurface" &&
                !(candidate ?? _legacy!).TryGetSurface(surfaceId, out _, out _))
            {
                TrackLegacyMessage(i, message);
                continue;
            }
            candidate ??= _legacy!.ForkForStreaming();
            if (candidate.ApplyDecoded(message.Envelope, out _) is { } issue)
            {
                if (closed || ReportLegacyMessageErrors && i < complete)
                    return reject(issue with { Code = "ValidationError" });
                break;
            }
            touched.Add(surfaceId);
            accepted.Add(message);
            TrackLegacyMessage(i, message);
        }
        if (closed)
        {
            touched.UnionWith(_surfaces);
            foreach (var id in touched)
                if ((candidate ?? _legacy!).ValidateCompleteGraph(id) is { } graph)
                    return reject(graph with { Code = "ValidationError" });
        }
        if (accepted.Count != 0)
        {
            _legacy!.CommitFrom(candidate!);
            _surfaces.UnionWith(touched);
            output.Add(new(Messages: accepted.AsReadOnly()));
        }
        return null;
    }

    private void TrackLegacyMessage(int index, WireMessage message)
    {
        var raw = message.Envelope.GetRawText();
        if (index < _emitted.Count)
            _emitted[index] = raw;
        else
            _emitted.Add(raw);
    }

    private static string RepairLegacyDelimiters(string raw)
    {
        var output = new StringBuilder(raw.Length);
        var closers = new Stack<char>();
        var quoted = false;
        var escaped = false;
        for (var index = 0; index < raw.Length; index++)
        {
            var value = raw[index];
            if (quoted)
            {
                output.Append(value);
                if (escaped)
                    escaped = false;
                else if (value == '\\')
                    escaped = true;
                else if (value == '"')
                    quoted = false;
                continue;
            }
            switch (value)
            {
                case '"':
                    quoted = true;
                    break;
                case '[':
                    closers.Push(']');
                    break;
                case '{':
                    closers.Push('}');
                    break;
                case ']':
                case '}':
                    if (!closers.TryPeek(out var expected))
                        continue;
                    var following = raw.AsSpan(index + 1).TrimStart();
                    if (expected != value && !following.IsEmpty && following[0] == expected)
                        continue;
                    if (!closers.Contains(value))
                        continue;
                    while (closers.Peek() != value)
                        output.Append(closers.Pop());
                    closers.Pop();
                    break;
            }
            output.Append(value);
        }
        if (!quoted)
            foreach (var closing in closers)
                output.Append(closing);
        return output.ToString();
    }

    private static string HealLegacyString(string prefix, string partial)
    {
        // Trim a pending escape, including a high surrogate waiting for its low surrogate.
        for (var index = 0; index < partial.Length; index++)
        {
            if (partial[index] != '\\')
                continue;
            var start = index;
            if (++index == partial.Length)
                return prefix + partial[..start];
            if (partial[index] != 'u')
                continue;
            if (partial.Length - index <= 4)
                return prefix + partial[..start];
            if (ushort.TryParse(partial.AsSpan(index + 1, 4), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out var scalar) && char.IsHighSurrogate((char)scalar))
            {
                if (partial.Length - index < 11)
                    return prefix + partial[..start];
                index += 6;
            }
            index += 4;
        }
        return prefix + partial;
    }
}
