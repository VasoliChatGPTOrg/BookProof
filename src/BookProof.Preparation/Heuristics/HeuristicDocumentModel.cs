namespace Vipl.BookProof.Preparation;

/// <summary>
/// One parsed content document for the heuristics: its elements in document order with their parents and siblings, and the
/// phrasing-only text blocks the rules read. The model is immutable and never edits its source.
/// </summary>
internal sealed class HeuristicDocumentModel
{
    private const int None = - 1;

    private readonly int[] _parents;
    private readonly int[] _nextSiblings;
    private readonly int[] _previousSiblings;
    private readonly Dictionary<int, int> _indexByStart;
    private readonly Dictionary<int, HeuristicTextBlock> _blocksByElement;

    internal string Path { get; }
    internal string Source { get; }
    internal ImmutableArray<SourceElement> Elements { get; }
    internal ImmutableArray<HeuristicTextBlock> Blocks { get; }

    /// <summary>Whether a base URI changes how the document's links resolve, so its link targets cannot be known.</summary>
    internal bool DeclaresBase { get; }

    private HeuristicDocumentModel( string path, string source, ImmutableArray<SourceElement> elements, CancellationToken ct )
    {
        Path = path;
        Source = source;
        Elements = elements;
        _parents = new int[ elements.Length ];
        _nextSiblings = new int[ elements.Length ];
        _previousSiblings = new int[ elements.Length ];
        _indexByStart = new( elements.Length );
        LinkFamily();
        DeclaresBase = elements.Any( SourceNavigation.DeclaresBase );

        var phrasingOnly = PhrasingOnly();
        var blocks = ImmutableArray.CreateBuilder<HeuristicTextBlock>();
        for ( var index = 0; index < elements.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( phrasingOnly[ index ] && IsTextBlock( index ) )
            {
                blocks.Add( HeuristicTextBlock.Read( this, index, RunsText( index ), ct ) );
            }
        }

        Blocks = blocks.ToImmutable();
        _blocksByElement = Blocks.ToDictionary( block => block.Index );
    }

    /// <exception cref="System.Xml.XmlException">The source is not well-formed XML.</exception>
    internal static HeuristicDocumentModel Read( HeuristicDocument document, CancellationToken ct ) =>
        new( document.Path, document.Source, [ .. SourceXml.Read( document.Source, ct ).OrderBy( element => element.Start ) ], ct );

    internal SourceElement? Parent( int index ) => _parents[ index ] == None ? null : Elements[ _parents[ index ] ];

    /// <summary>The next element with the same parent, or none.</summary>
    internal int NextSibling( int index ) => _nextSiblings[ index ];

    internal int PreviousSibling( int index ) => _previousSiblings[ index ];

    /// <summary>The elements inside a block, in document order.</summary>
    internal IEnumerable<SourceElement> Descendants( HeuristicTextBlock block )
    {
        for ( var index = block.Index + 1; index < Elements.Length && Elements[ index ].Start < block.Element.CloseStart; index ++ )
        {
            yield return Elements[ index ];
        }
    }

    internal HeuristicTextBlock? BlockAt( int index ) => index == None ? null : _blocksByElement.GetValueOrDefault( index );

    internal bool TryElementAt( int start, out SourceElement element )
    {
        if ( _indexByStart.TryGetValue( start, out var index ) )
        {
            element = Elements[ index ];
            return true;
        }

        element = null!;
        return false;
    }

    /// <summary>Whether only XML white space, and no text, comment or other markup, separates two source offsets.</summary>
    internal bool OnlySpaceBetween( int start, int end )
    {
        for ( var offset = start; offset < end; offset ++ )
        {
            if ( !IsXmlSpace( Source[ offset ] ) )
                return false;
        }

        return true;
    }

    internal static bool IsXmlSpace( char character ) => character is ' ' or '\t' or '\r' or '\n';

    private void LinkFamily()
    {
        var open = new Stack<int>();
        var lastChild = new Dictionary<int, int>();
        for ( var index = 0; index < Elements.Length; index ++ )
        {
            var element = Elements[ index ];
            while ( open.Count > 0 && Elements[ open.Peek() ].End <= element.Start )
            {
                open.Pop();
            }

            var parent = open.Count > 0 ? open.Peek() : None;
            var previous = lastChild.GetValueOrDefault( parent, None );
            _parents[ index ] = parent;
            _previousSiblings[ index ] = previous;
            _nextSiblings[ index ] = None;
            if ( previous != None )
            {
                _nextSiblings[ previous ] = index;
            }

            lastChild[ parent ] = index;
            _indexByStart[ element.Start ] = index;
            open.Push( index );
        }
    }

    /// <summary>Marks each element whose descendants are all XHTML phrasing elements, so its content is one run of text.</summary>
    private bool[] PhrasingOnly()
    {
        var phrasingOnly = Enumerable.Repeat( true, Elements.Length ).ToArray();
        for ( var index = 0; index < Elements.Length; index ++ )
        {
            var element = Elements[ index ];
            if ( element.Namespace == XmlNamespaces.Xhtml && HtmlGrammar.Phrasing.Contains( element.Local ) )
                continue;
            for ( var ancestor = _parents[ index ]; ancestor != None; ancestor = _parents[ ancestor ] )
            {
                phrasingOnly[ ancestor ] = false;
            }
        }

        return phrasingOnly;
    }

    private bool IsTextBlock( int index )
    {
        var element = Elements[ index ];
        if ( !element.InBody || element.Namespace != XmlNamespaces.Xhtml || !HeuristicTextBlock.Tags.Contains( element.Local ) )
            return false;

        for ( var ancestor = _parents[ index ]; ancestor != None; ancestor = _parents[ ancestor ] )
        {
            if ( Elements[ ancestor ].Local is HtmlTags.Nav or HtmlTags.Preformatted or HtmlTags.Template )
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the block is running body text: every container up to the body is a sectioning or grouping container that is
    /// not a note, a list, a table, a quotation, a figure, an aside or navigation.
    /// </summary>
    private bool RunsText( int index )
    {
        if ( Elements[ index ].IsNote )
            return false;

        for ( var ancestor = _parents[ index ]; ancestor != None; ancestor = _parents[ ancestor ] )
        {
            var container = Elements[ ancestor ];
            if ( container.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.RunningTextContainers.Contains( container.Local ) || container.IsNote ||
                NoteSemantics.IsCollection( container.Types, container.Role ) )
                return false;
            if ( container.Local == HtmlTags.Body )
                return true;
        }

        return false;
    }
}
