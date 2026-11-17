using Avalonia.Controls;
using BookProof.Core;
using TextEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

/// <summary>Owns rendered panes independently of document drafts.</summary>
internal sealed class DocumentViews
{
    private readonly Dictionary<BookSide, BookPaneViews> _panes = Enum.GetValues<BookSide>().ToDictionary( side => side, _ => new BookPaneViews() );
    private readonly List<Action> _workspaceCleanup = [];
    private BookPaneViews? _buildingPane;
    internal BookPaneViews this[ BookSide side ] => _panes[ side ];
    internal IEnumerable<TextEditor> Editors => _panes.Values.SelectMany( pane => pane.Editors.Values );
    internal IEnumerable<( ( BookSide Side, string Path, int Index ) Key, Control Value )> Blocks =>
        _panes.SelectMany( pane => pane.Value.DesignBlocks.Select( block => ( ( pane.Key, block.Key.Path, block.Key.Index ), block.Value ) ) );

    internal ContentControl Render( BookSide side, Func<Control> build )
    {
        var previousPane = _buildingPane;
        _buildingPane = this[ side ];
        try
        {
            return _buildingPane.Render( build );
        }
        finally
        {
            _buildingPane = previousPane;
        }
    }

    internal bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => this[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path ) == editor;

    internal void Register( Action cleanup )
    {
        if ( _buildingPane == null )
        {
            _workspaceCleanup.Add( cleanup );
        }
        else
        {
            _buildingPane.Register( cleanup );
        }
    }

    internal void Clear()
    {
        foreach ( var pane in _panes.Values )
        {
            pane.Retire();
            pane.Book = null;
        }
        foreach ( var cleanup in _workspaceCleanup )
        {
            cleanup();
        }
        _workspaceCleanup.Clear();
    }
}

internal sealed class BookPaneViews
{
    internal readonly Dictionary<string, TextEditor> Editors = [];
    internal readonly Dictionary<string, ScrollViewer> DesignScrolls = [];
    internal readonly Dictionary<( string Path, int Index ), Control> DesignBlocks = [];
    internal readonly Dictionary<string, int> DesignRevisions = [];
    private readonly Dictionary<SourceBuffer, ( int Revision, DesignDocument Model )> _sourceModels = [];
    private readonly HashSet<DesignDocument> _designModels = [];
    private readonly List<Action> _cleanup = [];
    internal ScrollViewer? CodeScroll;
    internal Book? Book;
    internal ContentControl? Host { get; private set; }

    internal ContentControl Render( Func<Control> build )
    {
        var host = Retire() ?? new ContentControl();
        Host = host;
        try
        {
            host.Content = build();
            return host;
        }
        catch
        {
            Retire();
            throw;
        }
    }

    internal void Register( Action cleanup ) => _cleanup.Add( cleanup );
    internal void OwnDesign( DesignDocument model ) => _designModels.Add( model );
    internal bool Owns( DesignDocument model ) => _designModels.Contains( model );
    internal bool HasCurrentDesign( SourceBuffer buffer ) => DesignRevisions.GetValueOrDefault( buffer.Path, - 1 ) == buffer.Revision;

    internal void ReleaseDesign( DesignDocument model )
    {
        if ( _designModels.Remove( model ) )
        {
            model.Dispose();
        }
    }

    internal DesignDocument SourceModel( SourceBuffer buffer, Book? book )
    {
        if ( !_sourceModels.TryGetValue( buffer, out var cached ) || cached.Revision != buffer.Revision )
        {
            cached.Model?.Dispose();
            cached = ( buffer.Revision, new DesignDocument( buffer.ValidPreview, book, buffer.Path ) );
            _sourceModels[ buffer ] = cached;
        }
        return cached.Model;
    }

    internal ContentControl? Retire()
    {
        foreach ( var cleanup in _cleanup )
        {
            cleanup();
        }
        _cleanup.Clear();
        var host = Host;
        Host = null;
        if ( host != null )
        {
            host.Content = null;
        }
        Editors.Clear();
        DesignScrolls.Clear();
        DesignBlocks.Clear();
        DesignRevisions.Clear();
        CodeScroll = null;
        foreach ( var cached in _sourceModels.Values )
        {
            cached.Model.Dispose();
        }
        _sourceModels.Clear();
        foreach ( var model in _designModels.ToArray() )
        {
            ReleaseDesign( model );
        }
        return host;
    }
}
