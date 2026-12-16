using System.Globalization;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static string PdfSourceCaption => UiText.OriginalPDF.ToUpper( CultureInfo.CurrentUICulture );

    private static string DesignSourceCaption => UiText.Design.ToUpper( CultureInfo.CurrentUICulture );

    private static string SideSourceCaption( BookSide side ) => UiText.Caption( side ).ToUpper( CultureInfo.CurrentUICulture );

    /// <summary>
    /// Code, Split and Design for one textual pane, in that pane's own header. A choice first makes the pane active, so it
    /// never changes another pane; a resource without a Design view offers Code only.
    /// </summary>
    private StackPanel PaneEditorModes( BookSide side )
    {
        var book = Session.BookFor( side );
        var path = book is null ? null : State.PeekResourceFor( side, book );
        var current = path is null ? EditorView.Design : State.ViewFor( side, path ).Editor ?? EditorView.Design;
        var designable = path is not null && book!.FindDocument( path ) is not null;
        ( EditorView View, string Command, string Label, string Icon )[] modes =
        [
            ( EditorView.Code, "view-code", UiText.CodeViewHTMLXMLCSS, "code" ),
            ( EditorView.Split, "view-split", UiText.SplitViewCodeAndDesign, "split" ),
            ( EditorView.Design, "view-design", UiText.DesignView, "design" )
        ];
        var row = Row();
        // One open book offers the comparison from its own header; a comparison already shows both.
        if ( State.Mode == WorkMode.Edit )
        {
            row.Children.Add( PaneCommand( "mode-compare", UiText.RibbonStartComparison, "compare" ) );
        }

        foreach ( var ( view, command, label, icon ) in modes )
        {
            var choice = new ToggleButton
            {
                Name = $"Studio{side}Mode{view}",
                Content = Glyph( icon ),
                IsChecked = path is not null && view == current,
                IsEnabled = path is not null && ( designable || view == EditorView.Code ),
                Classes =
                {
                    StudioClasses.CommandSurface, StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.PaneMode
                }
            };
            Describe( choice, label, EditorViewHelp( view ) );
            choice.Click += ( _, _ ) => Events.Start( async () =>
            {
                // The toggle shows the pane's state; the command decides it and the pane is rebuilt with the result.
                choice.IsChecked = view == current;
                if ( _closed || path is null )
                    return;
                ActivateBookSource( side, path );
                await ExecuteAsync( command );
            } );
            row.Children.Add( choice );
        }

        // Comparison panes are narrow and keep their whole identity; the editing pane has room for its own maximize.
        if ( State.Mode == WorkMode.Edit )
        {
            row.Children.Add( PaneCommand( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "document" ) );
        }
        return row;
    }

    /// <summary>
    /// A command in a pane header. Panes are rebuilt with their documents, so these buttons run the command without
    /// joining its registered controls.
    /// </summary>
    private Button PaneCommand( string id, string title, string icon )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            IsEnabled = CommandUnavailable( id ) is null,
            Classes =
            {
                StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.Markers.PaneCommand
            }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => Events.Start( async () =>
        {
            if ( !_closed )
            {
                await ExecuteAsync( id );
            }
        } );
        return button;
    }
}
