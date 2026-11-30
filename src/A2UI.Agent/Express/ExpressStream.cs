using System.Text.Json;
using System.Text.RegularExpressions;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Incrementally processes one Express response. Callers serialise reads and delivery.</summary>
public sealed class ExpressStream
{
    private const string OpenTag = "<a2ui";
    private const string CloseTag = "</a2ui";
    private static readonly Regex OuterFence = new(@"(?:^|\r?\n)[ \t]*\x60{3}[A-Za-z0-9_-]*\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex InnerOpenFence = new(@"^\s*\x60{3}[A-Za-z0-9_-]*[ \t]*(?:\r?\n|$)", RegexOptions.CultureInvariant);
    private static readonly Regex InnerCloseFence = new(@"(?:^|\r?\n)[ \t]*\x60{3}[ \t]*\s*$", RegexOptions.CultureInvariant);
    private readonly RendererState _state;
    private readonly ExpressCompiler _compiler;
    private readonly HashSet<string> _keys;
    private readonly bool _wrapped;
    private readonly bool _recover;
    private readonly int _limit;
    private readonly string _surfaceId;
    private readonly HashSet<string> _touched = new(StringComparer.Ordinal);
    private List<UnitProgress> _progress = [];
    private string _pending = "";
    private bool _textStarted;
    private bool _completed;
    private bool _rejected;
    private int _openingTicks;
    private int _closingTicks;
    private long _readCharacters;

    /// <summary>Starts a stream using the renderer's current state and active catalogues.</summary>
    /// <param name="state">The mirror used across turns.</param>
    /// <param name="progressiveKeys">Component properties and final data path segments eligible for partial string emission. Defaults to text.</param>
    /// <param name="wrapped">Whether the response separates Express blocks from prose using sentinel tags.</param>
    /// <param name="continueAfterRejectedBlock">Whether a rejected block produces an error part and reading resumes.</param>
    /// <param name="maxCharacters">Maximum UTF-16 code units accepted per response.</param>
    /// <param name="surfaceId">The surface used by statements that name none.</param>
    /// <exception cref="ArgumentException">The renderer state has no active catalogues.</exception>
    public ExpressStream(RendererState state, IEnumerable<string>? progressiveKeys = null, bool wrapped = true,
        bool continueAfterRejectedBlock = false, int maxCharacters = 1_048_576, string surfaceId = "default_surface")
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);
        _state = state ?? throw new ArgumentNullException(nameof(state));
        if (state.Catalogs.CatalogIds.Count == 0)
            throw new ArgumentException("The renderer state needs at least one active catalogue.", nameof(state));
        _surfaceId = surfaceId ?? throw new ArgumentNullException(nameof(surfaceId));
        _compiler = new(Express.ActiveCatalogs(state.Catalogs));
        _keys = new(progressiveKeys ?? ["text"], StringComparer.Ordinal);
        _wrapped = wrapped;
        _recover = continueAfterRejectedBlock;
        _limit = maxCharacters;
        InBlock = !wrapped;
    }

    /// <summary>Whether the stream is currently inside an Express block.</summary>
    public bool InBlock { get; private set; }

    /// <summary>Consumes a chunk and commits its validated UI deltas before returning them.</summary>
    /// <param name="chunk">The next segment of model output.</param>
    /// <param name="parts">Ordered deltas, including the accepted prefix before a terminal error.</param>
    /// <param name="final">Whether no more input will arrive.</param>
    /// <param name="cancellationToken">Cancels processing at a chunk boundary.</param>
    /// <returns>A terminal diagnostic, or null on success.</returns>
    /// <remarks>Returning a delta transfers delivery responsibility to the host.</remarks>
    public A2uiDiagnostic? Read(string chunk, out IReadOnlyList<StreamPart> parts, bool final = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        cancellationToken.ThrowIfCancellationRequested();
        if (_completed)
            throw new InvalidOperationException("The response stream has ended.");
        var output = new List<StreamPart>();
        parts = output.AsReadOnly();
        _readCharacters += chunk.Length;
        if (_readCharacters > _limit)
        {
            _completed = true;
            return new("ResourceLimit", "", "The response exceeds the configured size limit.");
        }

        var input = _pending + chunk;
        _pending = "";
        if (!_wrapped)
        {
            _pending = final ? "" : input;
            var problem = _rejected ? null : Process(input, final, output);
            InBlock = !final;
            _completed = final;
            return problem is null ? null : Reject(problem, output);
        }

        while (InBlock || input.Length > 0)
        {
            if (!InBlock)
            {
                if (!StripClosingTicks(ref input, final))
                    break;
                var open = ExpressBlockLexer.FindOpen(input);
                if (!open.Success)
                {
                    var hold = final ? input.Length : TextBoundary(input);
                    _pending = EmitText(input[..hold], final, output) + input[hold..];
                    break;
                }
                var before = input[..open.Index];
                var fence = OuterFence.Match(before);
                _openingTicks = fence.Success ? 3 : InlineOpeningTick(before) ? 1 : 0;
                if (fence.Success)
                    before = before[..fence.Index];
                else if (_openingTicks == 1)
                    before = before.TrimEnd()[..^1];
                EmitText(before, true, output);
                _textStarted = false;
                InBlock = true;
                input = input[(open.Index + open.Length)..];
            }

            var close = ExpressBlockLexer.ScanBlock(input, 0);
            if (close is { } complete)
            {
                var problem = _rejected ? null : Process(ExpressBlockLexer.CleanRaw(input[..complete.Start]), true, output);
                InBlock = false;
                _closingTicks = _openingTicks;
                _progress.Clear();
                _touched.Clear();
                if (problem is not null && Reject(problem, output) is { } terminal)
                    return terminal;
                _rejected = false;
                input = input[complete.End..];
                continue;
            }

            if (final)
            {
                InBlock = false;
                _completed = true;
                return _rejected ? null : Reject(new("ParseError", "", "Missing closing Express tag."), output);
            }

            _pending = input;
            if (!_rejected)
            {
                var partialTag = TagBoundary(input, CloseTag);
                var prefix = InnerOpenFence.Replace(input[..partialTag], "", 1);
                prefix = InnerCloseFence.Replace(prefix, "\n", 1);
                if (Process(prefix, false, output) is { } problem)
                    return Reject(problem, output);
            }
            break;
        }
        _completed = final;
        return null;
    }

    private A2uiDiagnostic? Reject(A2uiDiagnostic problem, List<StreamPart> output)
    {
        if (!_recover)
        {
            _completed = true;
            return problem;
        }
        output.Add(new(Error: problem));
        _rejected = true;
        return null;
    }

    private bool StripClosingTicks(ref string input, bool final)
    {
        if (_closingTicks == 0)
            return true;
        var trimmed = input.TrimStart();
        var ticks = trimmed.Length - trimmed.TrimStart('\x60').Length;
        if (!final && ticks == trimmed.Length && ticks < _closingTicks)
        {
            _pending = input;
            return false;
        }
        if (ticks >= _closingTicks)
            input = trimmed[_closingTicks..];
        _closingTicks = 0;
        return true;
    }

    private string EmitText(string input, bool final, List<StreamPart> output)
    {
        if (!_textStarted)
            input = input.TrimStart();
        var text = input.TrimEnd();
        if (text.Length != 0)
        {
            output.Add(new(Text: text));
            _textStarted = true;
        }
        return final ? "" : input[text.Length..];
    }

    private static bool InlineOpeningTick(string text)
    {
        text = text.TrimEnd();
        return text.EndsWith('\x60') && (text.Length == 1 || char.IsWhiteSpace(text[^2]));
    }

    private static int TextBoundary(string value)
    {
        var boundary = TagBoundary(value, OpenTag);
        var text = value[..boundary];
        var fence = OuterFence.Match(text);
        if (fence.Success)
            return fence.Index;
        if (InlineOpeningTick(text))
            return text.TrimEnd().Length - 1;
        var trimmed = text.TrimEnd();
        var tick = trimmed.Length;
        while (tick > 0 && trimmed[tick - 1] == '\x60')
            tick--;
        return trimmed.Length - tick == 2 && (tick == 0 || char.IsWhiteSpace(trimmed[tick - 1])) ? tick : boundary;
    }

    private static int TagBoundary(string input, string tag)
    {
        var index = input.LastIndexOf('<');
        if (index < 0)
            return input.Length;
        var tail = input.AsSpan(index);
        if (tag.AsSpan().StartsWith(tail, StringComparison.OrdinalIgnoreCase) ||
            tail.Length > tag.Length && tail.StartsWith(tag, StringComparison.OrdinalIgnoreCase) &&
            char.IsWhiteSpace(tail[tag.Length]) && !tail.Contains('>'))
            return index;
        return input.Length;
    }

    private A2uiDiagnostic? Process(string input, bool final, List<StreamPart> output)
    {
        var (source, healed) = final ? (input, null) : ExpressStreamStatements.Inspect(input, _compiler, _keys);
        try
        {
            var completed = _compiler.CompileUnits(source, _surfaceId, !final, SurfaceExists);
            if (healed is not null)
            {
                // A speculative repair can still leave a mandatory property missing. Fall back to the complete statements.
                try
                {
                    if (Publish(_compiler.CompileUnits(healed, _surfaceId, true, SurfaceExists), false, output) is null)
                        return null;
                }
                catch (ExpressException)
                {
                }
            }
            return Publish(completed, final, output);
        }
        catch (ExpressException problem)
        {
            return new(problem.Code, "", problem.Message);
        }
    }

    private bool SurfaceExists(string id) => _state.TryGetSurface(id, out _);

    private A2uiDiagnostic? Publish(List<ExpressCompiler.CompilationUnit> units, bool final, List<StreamPart> output)
    {
        var next = new List<UnitProgress>(units.Count);
        var messages = new List<WireMessage>();
        var superseded = new List<(string SurfaceId, string ComponentId, JsonElement Original)>();
        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var previous = i < _progress.Count ? _progress[i] : UnitProgress.Empty;
            var componentState = new Dictionary<string, ComponentProgress>(StringComparer.Ordinal);
            var emittedCreate = previous.Created;
            var additions = new List<PlainMap>();
            foreach (var message in unit.Messages)
            {
                var kind = message.Keys[1];
                var payload = (PlainMap)message[kind]!;
                if (kind == "updateDataModel")
                    continue;
                if (payload.Get("components") is List<object?> components)
                {
                    var changed = new List<object?>();
                    foreach (var item in components)
                    {
                        var component = (PlainMap)item!;
                        var id = (string)component["id"]!;
                        if (!previous.Components.TryGetValue(id, out var prior))
                        {
                            JsonElement original = default;
                            if (kind != "createSurface" && unit.SurfaceId is { } surfaceId &&
                                _state.TryGetSurface(surfaceId, out var snapshot))
                                snapshot!.Components.TryGetValue(id, out original);
                            prior = new(null, original);
                        }
                        if (!SameValue(prior.Content, component))
                            changed.Add(component);
                        componentState.Add(id, prior with { Content = component });
                    }
                    if (kind == "createSurface" && !previous.Created)
                    {
                        emittedCreate = true;
                        additions.Add(message);
                    }
                    else if (changed.Count > 0)
                    {
                        additions.Add(Message("updateComponents", new()
                        {
                            ["surfaceId"] = unit.SurfaceId,
                            ["components"] = changed,
                        }));
                    }
                }
                else if (!previous.EmittedOperation)
                {
                    additions.Add(message);
                }
            }
            if (previous.Created == emittedCreate)
            {
                // If an ancestor and a descendant both changed position, replay the affected suffix in source order.
                var unchanged = 0;
                while (unchanged < previous.Data.Count && unchanged < unit.DataUpdates.Count &&
                    SameValue(previous.Data[unchanged], unit.DataUpdates[unchanged]))
                    unchanged++;
                additions.AddRange(unit.DataUpdates.Skip(unchanged));
            }

            var variableIds = unit.VariableIds ?? new Dictionary<string, string>(StringComparer.Ordinal);
            if (unit.SurfaceId is { } touched)
            {
                var renamed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (name, id) in previous.VariableIds)
                {
                    if (variableIds.TryGetValue(name, out var replacement) && id != replacement &&
                        !componentState.ContainsKey(id) && previous.Components.TryGetValue(id, out var prior))
                    {
                        superseded.Add((touched, id, prior.Original));
                        renamed.Add(id);
                    }
                    else
                    {
                        variableIds.TryAdd(name, id);
                    }
                }
                foreach (var (id, prior) in previous.Components)
                    if (!renamed.Contains(id))
                        componentState.TryAdd(id, prior);
            }

            foreach (var addition in additions)
            {
                if (!WireMessage.TryDecode(PlainJson.ToUtf8(addition), WireDirection.AgentToRenderer,
                    out var wire, out var error))
                    return error! with { Code = "ValidationError" };
                messages.Add(wire!);
            }
            next.Add(new(emittedCreate, previous.EmittedOperation || additions.Count > 0, unit.DataUpdates, componentState, variableIds));
        }

        if (messages.Count > 0 || superseded.Count > 0 || final && _touched.Count > 0)
        {
            var problem = _state.Prepare(messages, out var turn, _touched, final, default, superseded);
            if (problem is not null)
                return problem with { Code = "ValidationError" };
            using (turn)
            {
                turn!.Commit();
                foreach (var message in messages)
                {
                    if (message.Payload.TryGetProperty("surfaceId", out var id))
                        _touched.Add(id.GetString()!);
                    turn.Acknowledge(message);
                }
            }
            if (messages.Count > 0)
                output.Add(new(Messages: messages.AsReadOnly()));
        }
        _progress = next;
        return null;
    }

    private static PlainMap Message(string operation, PlainMap body) =>
        new() { ["version"] = WireMessage.Version, [operation] = body };

    private static bool SameValue(object? left, object? right) => (left, right) switch
    {
        (PlainMap a, PlainMap b) => a.Count == b.Count && a.All(pair =>
            b.TryGetValue(pair.Key, out var value) && SameValue(pair.Value, value)),
        (List<object?> a, List<object?> b) => a.Count == b.Count &&
            a.Zip(b).All(pair => SameValue(pair.First, pair.Second)),
        _ => Equals(left, right),
    };

    private sealed record ComponentProgress(PlainMap? Content, JsonElement Original);

    private sealed record UnitProgress(bool Created, bool EmittedOperation, List<PlainMap> Data,
        Dictionary<string, ComponentProgress> Components, Dictionary<string, string> VariableIds)
    {
        internal static UnitProgress Empty { get; } = new(false, false, [], new(StringComparer.Ordinal), new(StringComparer.Ordinal));
    }
}
