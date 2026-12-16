using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed partial class DocumentPanes
{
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
        var row = Row();
        // One open book offers the comparison from its own header; a comparison already shows both.
        if ( State.Mode == WorkMode.Edit )
        {
            row.Children.Add( PaneCommand( "mode-compare", host.Caption( "RibbonStartComparison" ), "compare" ) );
        }

        foreach ( var ( command, titleKey, icon ) in DocumentViewCommands.Editors )
        {
            var view = DocumentViewCommands.EditorFor( command );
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
            Describe( choice, host.Caption( titleKey ), EditorViewHelp( view ) );
            choice.Click += ( _, _ ) => host.Events.Start( async () =>
            {
                // The toggle shows the pane's state; the command decides it and the pane is rebuilt with the result.
                choice.IsChecked = view == current;
                if ( host.Closed || path is null )
                    return;
                host.ActivateBookSource( side, path );
                await host.ExecuteAsync( command );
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
            IsEnabled = host.Enabled( id ),
            Classes =
            {
                StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.Markers.PaneCommand
            }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( !host.Closed )
            {
                await host.ExecuteAsync( id );
            }
        } );
        return button;
    }

    /// <summary>Marks the active Code, Split or Design command and describes each for assistive technology.</summary>
    private static string EditorViewHelp( EditorView view ) => view switch
    {
        EditorView.Code => DocumentSurfacesText.CodeViewHelp,
        EditorView.Split => DocumentSurfacesText.SplitViewHelp,
        _ => DocumentSurfacesText.DesignViewHelp
    };

    public void UpdateEditorViewCommands( IReadOnlyDictionary<string, List<Control>> commands )
    {
        var hasDocument = !host.PdfFocused && State.ActivePath is { } path && Session.BookFor( State.ActiveSide )?.Resources.ContainsKey( path ) == true;
        foreach ( var ( id, _, _ ) in DocumentViewCommands.Editors )
        {
            var view = DocumentViewCommands.EditorFor( id );
            var enabled = host.Enabled( id );
            var active = hasDocument && State.Editor == view;
            foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = enabled;
                control.IsVisible = !host.PdfFocused;
                control.Classes.Set( StudioClasses.EditorActive, active );
                AutomationProperties.SetName( control, ControlsText.Format( DocumentSurfacesText.View2, host.Caption( view.ToString() ), active ? DocumentSurfacesText.ActiveViewSuffix : "" ) );
                var description = EditorViewHelp( view );
                if ( view == EditorView.Design )
                {
                    ToolTip.SetTip( control, description );
                }
                AutomationProperties.SetHelpText( control, ControlsText.Format( DocumentSurfacesText.ViewChangesPreserveDrafts, active ? DocumentSurfacesText.ActiveViewPrefix : "", description, control.IsEnabled ? "" : DocumentSurfacesText.SelectHtmlResourceFirstSuffix ) );
            }
        }
    }
}
