using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.EditorSurfaces;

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
            var choice = EditorChoice( $"Studio{side}Mode{view}",
                host.Caption( titleKey ),
                icon,
                view,
                path is not null && view == current,
                () => host.Events.Start( ChooseAsync ),
                State.Mode == WorkMode.Edit );
            choice.IsEnabled = path is not null && ( designable || view == EditorView.Code );
            row.Children.Add( choice );
            continue;

            async Task ChooseAsync()
            {
                if ( host.Closed || path is null )
                    return;
                host.ActivateBookSource( side, path );
                await host.ExecuteAsync( command );
            }
        }

        // Comparison panes are narrow and keep their whole identity; the editing pane has room for its own maximize.
        if ( State.Mode == WorkMode.Edit )
        {
            row.Children.Add( PaneCommand( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "document" ) );
        }
        return row;
    }

    /// <summary>
    /// A header too narrow for all its commands, as half of a phone is, keeps the choices of its view (#471). The comparison and the
    /// maximized editor are on the ribbon as well.
    /// </summary>
    private void FitModes( StackPanel modes, double width )
    {
        var wide = width >= StudioLayout.Number( "SourcePane.AllModesFrom", host.Theme );
        var labeled = width >= StudioLayout.Number( "SourcePane.LabelModesFrom", host.Theme );
        foreach ( var command in modes.Children )
        {
            if ( command is ToggleButton choice )
            {
                if ( choice.Content is StackPanel row )
                {
                    row.Children[ 1 ].IsVisible = labeled;
                    choice.Classes.Set( StudioClasses.IconCommand, !labeled );
                    choice.Classes.Set( StudioClasses.EditorMode, labeled );
                }
            }
            else
            {
                command.IsVisible = wide;
            }
        }
    }

    /// <summary>One of the choices between Code, Split and Design in the header of a view. It shows the state of the view, which is built again with the choice.</summary>
    internal static ToggleButton EditorChoice( string name, string title, string icon, EditorView view, bool shown, Action choose, bool showCaption = false )
    {
        var glyph = Glyph( icon );
        var choice = new ToggleButton
        {
            Name = name,
            Content = showCaption ? Row( glyph, new TextBlock
            {
                Text = view switch
                {
                    EditorView.Code => DocumentSurfacesText.Code,
                    EditorView.Split => DocumentSurfacesText.Split,
                    _ => ControlsText.Text
                },
                IsVisible = false
            } ) : glyph,
            IsChecked = shown,
            Classes =
            {
                StudioClasses.CommandSurface, StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.PaneMode
            }
        };
        Describe( choice, title, EditorViewHelp( view ) );
        choice.Click += ( _, _ ) =>
        {
            choice.IsChecked = shown;
            choose();
        };
        return choice;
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
