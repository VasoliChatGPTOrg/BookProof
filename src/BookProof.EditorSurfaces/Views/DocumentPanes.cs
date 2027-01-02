using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.EditorSurfaces;

public enum SourcePaneKind
{
    Original, Revision, Pdf, Code, Design
}

/// <summary>Connects a document pane to the active editor session and the window that owns navigation.</summary>
public interface IDocumentPaneHost
{
    Control Theme { get; }
    EditingSession Session { get; }
    DocumentViews Views { get; }
    bool PdfFocused { get; }
    bool Closed { get; }
    EventWork Events { get; }

    string Caption( string key );

    bool Enabled( string id );

    Task ExecuteAsync( string id );

    Button Command( string id, string label, string icon );

    Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views );

    void CancelChangeNavigation();

    void EndReveal( BookSide side );

    void ActivateBookSource( BookSide side, string path );
}

/// <summary>Owns book pane identity, source selection, document boundaries and the lifetime of the rendered editors.</summary>
public sealed partial class DocumentPanes( IDocumentPaneHost host, SplitSurface splitView, DesignSurface designView )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private DocumentViews Views => host.Views;

    /// <summary>Book panes in visual order, excluding the optional scan and print preview.</summary>
    public static BookSide[] VisibleSides( WorkspaceState state, bool hasRevision )
    {
        var triple = state is { ThreeWay: true, Mode: WorkMode.Compare };
        BookSide[] order = state is { Mode: WorkMode.Compare, TextPanesSwapped: true } ? [ BookSide.Revision, BookSide.Original ] : [ BookSide.Original, BookSide.Revision ];
        return [ .. order
            .Where( side => state.Mode != WorkMode.Edit || side != BookSide.Original && hasRevision )
            // A reference out of view stays attached and compared; only its pane is left out.
            .Where( side => side != BookSide.Original || !triple || state.OriginalPaneShown ) ];
    }

    public void AttachLiveBooks( Book? before, Book? after )
    {
        if ( before is not null )
        {
            Views[ BookSide.Original ].Book = before;
        }

        if ( after is not null )
        {
            Views[ BookSide.Revision ].Book = after;
        }
    }

    public Control LivePane( BookSide side )
    {
        var book = Session.BookFor( side );
        var title = State.Mode == WorkMode.Edit ? DocumentSurfacesText.CurrentEpubTitle : SourceTitle( side, book );
        if ( book is not null )
            return Views.Render( side, () => BuildBookPane( side, title ) );
        var original = side == BookSide.Original;
        var source = original ? DocumentSurfacesText.OriginalSourceName : DocumentSurfacesText.RevisionSourceName;
        return Frame( BookSourceKind( side ),
            title,
            ControlsText.Format( DocumentSurfacesText.NoLoaded, source ),
            host.Command( original ? "open-original" : "open-revision", ControlsText.Format( DocumentSurfacesText.Open, source ), "document" ) );
    }

    /// <summary>A source is named by its role in the comparison, never by where its pane stands.</summary>
    public static string SourceTitle( BookSide side, Book? book ) =>
        side == BookSide.Revision ? DocumentSurfacesText.CurrentEpubSourceHeader
        : book?.IsEpub != false ? DocumentSurfacesText.OriginalEpubSourceHeader
        : DocumentSurfacesText.OriginalOcrSourceHeader;

    private Control BuildBookPane( BookSide side, string title )
    {
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book );
        if ( path is null )
        {
            return Frame( BookSourceKind( side ),
                title,
                book.Name,
                Placeholder( DocumentSurfacesText.NoDocumentOpenChooseAResourceFromBook, host.Command( "focus-book", DocumentSurfacesText.ChooseADocument, "outline" ) ),
                role: side == BookSide.Original ? ControlsText.ReadOnly : ControlsText.Editable );
        }

        var buffers = State.ScopeFor( side, book ) == BookViewScope.EntireEpub
            ? book.Documents
                .Concat( book.AuxiliaryDocuments.Where( d => d.Path == path || State.OpenDocuments.GetValueOrDefault( side )?.Contains( d.Path ) == true ) )
                .Select( d => Session.Open( side, d.Path ) )
                .ToArray()
            : [ Session.Open( side, path ) ];
        var presentation = State.ViewFor( side, path ).Editor ?? EditorView.Design;
        var view = host.WithFloatingDocument( buffers, () => presentation switch
        {
            EditorView.Code => splitView.CodeDocuments( buffers ),
            EditorView.Split => splitView.Split( buffers ),
            _ => designView.Render( buffers )
        } );
        var pane = Frame( BookSourceKind( side ), title, path, view, bookSide: side );
        pane.AddHandler( InputElement.PointerPressedEvent,
            ( _, _ ) =>
        {
            host.CancelChangeNavigation();
            host.EndReveal( side );
            host.ActivateBookSource( side, State.ActiveResources.GetValueOrDefault( side, path ) );
        },
            RoutingStrategies.Bubble,
            true );
        pane.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) =>
        {
            host.EndReveal( side );
            host.CancelChangeNavigation();
        }, RoutingStrategies.Tunnel, true );
        pane.AddHandler( InputElement.KeyDownEvent, ( _, _ ) => host.EndReveal( side ), RoutingStrategies.Tunnel, true );
        return pane;
    }

    private static SourcePaneKind BookSourceKind( BookSide side ) =>
        side == BookSide.Original ? SourcePaneKind.Original : SourcePaneKind.Revision;

    public Border Frame( SourcePaneKind kind, string title, string filename, Control content, BookSide? bookSide = null, string? role = null, Control? accessory = null )
    {
        var icon = Glyph( kind switch
        {
            SourcePaneKind.Original or SourcePaneKind.Pdf => "lock",
            SourcePaneKind.Code => "code",
            _ => "edit"
        } );
        var file = SourceHeaderLabel( filename, StudioClasses.SourceFilename );
        // The identity reads title, book file, resource and edit state from the left; the pane's own commands stay right.
        var bookName = SourceHeaderLabel( "", StudioClasses.SourceBook );
        bookName.IsVisible = false;
        var roleText = SourceHeaderLabel( role ?? "", StudioClasses.Markers.SourceRole );
        var badge = new Border
        {
            Child = roleText,
            IsVisible = bookSide is not null || role is not null,
            Classes = { StudioClasses.SourceBadge }
        };
        var caption = ChromeText( title, StudioClasses.Strong );
        var identity = new TrimmingRow( caption, icon, caption )
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        var header = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourcePane.HeaderColumns" )
        };
        var labels = new TrimmingRow( file, identity, bookName, file, badge );
        Grid.SetColumnSpan( labels, 2 );
        header.Children.Add( labels );
        if ( accessory is not null )
        {
            Place( header, accessory, 0, 2 );
        }

        var heading = new Border
        {
            Classes = { StudioClasses.Source },
            Child = header
        };
        heading.Classes.Set( StudioClasses.RevisionHeader, kind == SourcePaneKind.Revision );
        if ( bookSide is not null || role is not null )
        {
            if ( bookSide is { } side )
            {
                var modes = PaneEditorModes( side );
                Place( header, modes, 0, 2 );
                header.SizeChanged += ( _, size ) => FitModes( modes, size.NewSize.Width );
                heading.Name = $"Studio{side}SourceHeader";
                bookName.Name = $"Studio{side}SourceBook";
                file.Name = $"Studio{side}SourceFile";
                roleText.Name = $"Studio{side}SourceRole";
                Views[ side ].Header = new( heading, bookName, file, roleText, icon.Child as Path );
                Views.UpdateHeaders( Session, host.PdfFocused );
            }
            else
            {
                Describe( heading, ControlsText.Format( ControlsText.ThreePartDetail, title, filename, role ) );
                if ( kind == SourcePaneKind.Pdf )
                {
                    heading.Name = "StudioPdfSourceHeader";
                    heading.Classes.Add( StudioClasses.ReadOnly );
                    heading.Classes.Set( StudioClasses.ActiveSource, host.PdfFocused );
                    Views.PdfHeader = heading;
                }
            }
        }
        var grid = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "SourcePane.Rows", host.Theme ),
            Children = { heading }
        };
        Place( grid, content, 1 );
        CollapseRowWith( grid.RowDefinitions[ 0 ], heading );
        return Surface( grid );
    }

    /// <summary>A header row takes no height while a style hides its header, as clean reading screen does (#434).</summary>
    private static void CollapseRowWith( RowDefinition row, Control header )
    {
        var shown = row.Height;
        header.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == Visual.IsVisibleProperty )
            {
                row.Height = header.IsVisible ? shown : new GridLength( 0 );
            }
        };
    }

    internal static TextBlock SourceHeaderLabel( string value, string role )
    {
        var label = ChromeText( value, StudioClasses.Muted );
        label.Classes.Add( role );
        return label;
    }

    public static StackPanel Placeholder( string message, Button action ) => new()
    {
        Classes = { StudioClasses.SourcePlaceholder },
        Children = { WrappedText( message ), action }
    };

    public TextBlock ResourceBoundary( SourceBuffer buffer, bool design = false )
    {
        var inSpine = Session.BookFor( buffer.Side )!.Documents.Any( document => document.Path == buffer.Path );
        var caption = inSpine ? design ? DocumentSurfacesText.ChapterBoundarySuffix : DocumentSurfacesText.SourceDocumentSuffix : DocumentSurfacesText.AuxiliaryDocumentSuffix;
        var label = ChromeText( buffer.Path + caption, StudioClasses.Muted );
        if ( design )
        {
            label.Classes.Add( StudioClasses.DesignResourceBoundary );
        }

        label.Tag = new DocumentLocation( buffer.Side, buffer.Path );
        AutomationProperties.SetName( label, ControlsText.Format( DocumentSurfacesText.ResourceBoundary, buffer.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, buffer.Path ) );
        AutomationProperties.SetHelpText( label, ControlsText.ResourceEditingHelp );
        ToolTip.SetTip( label, buffer.Path + "\n" + ControlsText.ResourceEditingHelp );
        return label;
    }
}
