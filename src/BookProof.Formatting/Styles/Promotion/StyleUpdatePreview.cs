namespace Vipl.BookProof.Formatting;

/// <summary>Only values contributed by local generated edits are offered for explicit promotion.</summary>
public sealed record StyleUpdateProperty( string Property, ImmutableArray<string?> Values )
{
    public bool Mixed => Values.Length != 1 || Values[ 0 ] is null;
}

public sealed class StyleUpdatePreview
{
    public string StyleId => Inputs.StyleId;

    public string Name => Inputs.DisplayName;

    public string Selector => Inputs.Selector;

    public int Paragraphs { get; }
    public int Consumers { get; }

    public ImmutableArray<StyleUpdateProperty> Properties => Inputs.Offered;

    internal Guid SessionId { get; }
    internal long Version { get; }
    internal BookRevision Revision { get; }
    internal ParagraphSelection Selection { get; }
    internal StyleUpdateInputs Inputs { get; }

    internal StyleUpdatePreview( Guid sessionId, long version, BookRevision revision, ParagraphSelection selection,
        StyleUpdateInputs inputs, int paragraphs, int consumers )
    {
        SessionId = sessionId;
        Version = version;
        Revision = revision;
        Selection = selection;
        Inputs = inputs;
        Paragraphs = paragraphs;
        Consumers = consumers;
    }
}

internal sealed record StyleUpdateInputs( string Path,
    string Source,
    string StyleId,
    string Name,
    string DisplayName,
    string? Tag,
    string ClassName,
    string Selector,
    ImmutableSortedDictionary<string, string> Definition,
    ImmutableArray<int> Elements,
    ImmutableArray<StyleUpdateProperty> Offered );
