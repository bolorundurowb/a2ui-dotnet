using System.Text;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>An ordered part of a streamed answer.</summary>
/// <param name="Text">Conversational text, when this is a text part.</param>
/// <param name="Surface">The current surface snapshot, when this is a surface part.</param>
/// <param name="Error">The rejected block's diagnostic, when this is an error part.</param>
public sealed record AnswerPart(string? Text = null, SurfaceSnapshot? Surface = null, A2uiDiagnostic? Error = null);

/// <summary>Reads model output as an ordered sequence of text, live surfaces and rejected blocks.</summary>
/// <remarks>The supplied renderer state is the committed state for the answer. Serialise access to both objects.</remarks>
public sealed class StreamedAnswer
{
    private readonly RendererState _renderer;
    private readonly DirectJsonStream? _direct;
    private readonly ExpressStream? _express;
    private readonly List<(StringBuilder? Text, string? SurfaceId, A2uiDiagnostic? Error)> _parts = new();
    private StringBuilder? _currentText;

    internal StreamedAnswer(RendererState renderer, InferenceFormatKind format)
    {
        _renderer = renderer;
        if (format == InferenceFormatKind.Express)
            _express = new(renderer, continueAfterRejectedBlock: true);
        else
            _direct = new(renderer, continueAfterRejectedBlock: true);
    }

    /// <summary>Whether the parser is currently inside a UI block.</summary>
    public bool InBlock => _express?.InBlock ?? _direct!.InBlock;

    /// <summary>Returns the answer so far, with current snapshots of its surviving surfaces.</summary>
    public IReadOnlyList<AnswerPart> Parts
    {
        get
        {
            var parts = new List<AnswerPart>(_parts.Count);
            foreach (var (text, surfaceId, error) in _parts)
            {
                if (text is not null)
                {
                    var value = text.ToString().Trim();
                    if (value.Length != 0)
                        parts.Add(new(Text: value));
                }
                else if (error is not null)
                    parts.Add(new(Error: error));
                else if (_renderer.TryGetSurface(surfaceId!, out var surface))
                    parts.Add(new(Surface: surface));
            }
            return parts.AsReadOnly();
        }
    }

    /// <summary>Consumes a chunk of model output and updates the answer parts.</summary>
    /// <param name="chunk">The next text chunk.</param>
    /// <param name="final">Whether this is the last chunk.</param>
    /// <param name="cancellationToken">Cancels processing at a chunk boundary.</param>
    /// <returns>A terminal stream diagnostic, or null if reading can proceed or has finished successfully.</returns>
    public A2uiDiagnostic? Read(string chunk, bool final = false, CancellationToken cancellationToken = default)
    {
        var diagnostic = _express is not null
            ? _express.Read(chunk, out var deltas, final, cancellationToken)
            : _direct!.Read(chunk, out deltas, final, cancellationToken);
        foreach (var delta in deltas)
        {
            if (delta.Text is { } text)
            {
                if (_currentText is null)
                {
                    _currentText = new();
                    _parts.Add((_currentText, null, null));
                }
                _currentText.Append(text);
                continue;
            }

            _currentText = null;
            if (delta.Error is { } error)
                _parts.Add((null, null, error));
            if (delta.Messages is not { } messages)
                continue;
            foreach (var message in messages)
            {
                if (message.Kind is not ("createSurface" or "deleteSurface"))
                    continue;
                var id = message.Payload.GetProperty("surfaceId").GetString()!;
                if (message.Kind == "createSurface")
                    _parts.Add((null, id, null));
                else
                    _parts.RemoveAll(part => part.SurfaceId == id);
            }
        }

        if (diagnostic is not null)
        {
            _currentText = null;
            _parts.Add((null, null, diagnostic));
        }
        return diagnostic;
    }
}
