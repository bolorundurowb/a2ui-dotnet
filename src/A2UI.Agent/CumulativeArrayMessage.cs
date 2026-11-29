using System.Collections;
using System.Collections.Immutable;
using A2UI.Core;

namespace A2UI.Agent;

// Each emitted preview retains an immutable version of the array so it can
// be read after subsequent chunks without encoding earlier snapshots again.
internal sealed class CumulativeArrayMessage(string kind, string prefix, ImmutableList<string> entries) : IReadOnlyList<WireMessage>
{
    private readonly Lazy<WireMessage> _message = new(() =>
        WireMessage.FromValidatedArrayUpdate(kind, prefix + string.Join(',', entries) + "]}}"));

    public int Count => 1;
    public WireMessage this[int index] => index == 0 ? _message.Value : throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<WireMessage> GetEnumerator()
    {
        yield return _message.Value;
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
