using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Data;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private enum SourcePaneKind
    {
        Original, Revision, Pdf, Code, Design
    }

    private static SourcePaneKind BookSourceKind( BookSide side ) =>
        side == BookSide.Original ? SourcePaneKind.Original : SourcePaneKind.Revision;

    private static string PdfSourceCaption => UiText.OriginalPDF.ToUpper( System.Globalization.CultureInfo.CurrentUICulture );

    private static string DesignSourceCaption => UiText.Design.ToUpper( System.Globalization.CultureInfo.CurrentUICulture );

    private static string SideSourceCaption( BookSide side ) => SideCaption( side ).ToUpper( System.Globalization.CultureInfo.CurrentUICulture );

    /// <summary>
    /// Code, Split and Design for one textual pane, in that pane's own header. A choice first makes the pane active, so it
    /// never changes another pane; a resource without a Design view offers Code only.
    /// </summary>
    private StackPanel PaneEditorModes( BookSide side )
    {
        var book = Session.BookFor( side );
        var path = book is null ? null : State.ResourceFor( side, book );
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
            var choice = new Avalonia.Controls.Primitives.ToggleButton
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
            row.Children.Add( PaneCommand( "maximize-editor", UiText.MaximizeEditor, "document" ) );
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

    private Border SourcePane( SourcePaneKind kind, string title, string filename, Control content, BookSide? bookSide = null, string? role = null )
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
        var header = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourcePane.HeaderColumns" ),
            Children = { Row( icon, Text( title, StudioClasses.Strong ) ) }
        };
        Place( header, new TrimmingRow( file, bookName, file, badge ), 0, 1 );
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
                Place( header, PaneEditorModes( side ), 0, 2 );
                heading.Name = $"Studio{side}SourceHeader";
                bookName.Name = $"Studio{side}SourceBook";
                file.Name = $"Studio{side}SourceFile";
                roleText.Name = $"Studio{side}SourceRole";
                Views[ side ].Header = new( heading, bookName, file, roleText, icon.Child as Avalonia.Controls.Shapes.Path );
                Views.UpdateHeaders( Session, PdfFocused );
            }
            else
            {
                Describe( heading, UiText.Format( UiText.ThreePartDetail, title, filename, role ) );
                if ( kind == SourcePaneKind.Pdf )
                {
                    heading.Name = "StudioPdfSourceHeader";
                    heading.Classes.Add( StudioClasses.ReadOnly );
                    heading.Classes.Set( StudioClasses.ActiveSource, PdfFocused );
                    Views.PdfHeader = heading;
                }
            }
        }
        var grid = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "SourcePane.Rows" ),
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
            if ( change.Property == IsVisibleProperty )
            {
                row.Height = header.IsVisible ? shown : new GridLength( 0 );
            }
        };
    }

    private static TextBlock SourceHeaderLabel( string value, string role )
    {
        var label = ChromeText( value, StudioClasses.Muted );
        label.Classes.Add( role );
        return label;
    }

    private static StackPanel SourcePlaceholder( string message, Button action ) => new()
    {
        Classes = { StudioClasses.SourcePlaceholder },
        Children = { WrappedText( message ), action }
    };

    private void UpdateDocumentTabState( TabItem tab, SourceBuffer? buffer, bool readOnly )
    {
        var location = ( DocumentLocation ) tab.Tag!;
        var draft = buffer?.Modified == true;
        var invalid = draft && buffer?.Error is not null;
        SetDocumentTabState( tab, Path.GetFileName( location.Path ), readOnly, draft, invalid );
        var pinned = State.IsPinned( location.Side, location.Path );
        tab.Classes.Set( StudioClasses.Pinned, pinned );
        // The tab's menu names the action that is possible now.
        tab.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault( item => Equals( item.Tag, PinMenuItem ) )?.Header = pinned ? UiText.UnpinTab : UiText.PinTab;
        if ( pinned )
        {
            AutomationProperties.SetHelpText( tab, UiText.PinnedTabHelpPrefix + AutomationProperties.GetHelpText( tab ) );
        }
    }

    private static void SetDocumentTabState( TabItem tab, string title, bool readOnly, bool draft, bool invalid )
    {
        tab.Classes.Set( StudioClasses.Draft, draft );
        tab.Classes.Set( StudioClasses.ReadOnly, readOnly );
        if ( tab.Header is TextBlock label )
        {
            label.Text = title + ( draft ? " ●" : "" );
        }

        var state = readOnly ? UiText.ReadOnlyTabHelp : invalid ? UiText.InvalidDraftTabHelp : draft ? UiText.UnappliedDraftTabHelp : UiText.WritableTabHelp;
        AutomationProperties.SetHelpText( tab, ( tab.IsSelected ? UiText.ActiveDocumentHelpPrefix : "" ) + state );
    }

    private void UpdateDocumentTabStates()
    {
        if ( State.Mode == WorkMode.Compare )
        {
            UpdateBookTabStates();
            return;
        }

        var buffers = Session.Buffers.ToDictionary( buffer => ( buffer.Side, buffer.Path ) );
        var editable = Session.Project.After?.AllDocuments.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal ) ?? [];
        foreach ( var tab in DocumentTabs.Items.OfType<TabItem>() )
        {
            if ( tab.Tag is not DocumentLocation location )
                continue;
            var buffer = buffers.GetValueOrDefault( ( location.Side, location.Path ) );
            UpdateDocumentTabState( tab, buffer, buffer?.ReadOnly ?? ( location.Side == BookSide.Original || !editable.Contains( location.Path ) ) );
        }
    }

    private TabItem DocumentTab( DocumentLocation location )
    {
        var header = ChromeText( Path.GetFileName( location.Path ), StudioClasses.DocumentTabTitle );
        var tab = new TabItem
        {
            Classes = { StudioClasses.DocumentTab },
            Header = header,
            Tag = location
        };
        var label = UiText.Format( UiText.BookTabIdentity, SideCaption( location.Side ), location.Path );
        Describe( tab, label );
        AttachDocumentTab( tab, location );
        return tab;
    }

    private static FuncDataTemplate<string?> TreeChromeHeader( TreeView tree, int depth ) => new( ( value, _ ) =>
    {
        var label = ChromeText( value ?? "" );
        label.Bind( MaxWidthProperty,
            new Binding( "Bounds.Width" )
            {
                Source = tree,
                Converter = new FuncValueConverter<double, double>( width => Math.Max( 24, width - 32 - depth * 18 ) )
            } );
        return label;
    } );

    private static void AttachOriginalReading( SelectableTextBlock display, SourceBuffer buffer )
    {
        AutomationProperties.SetHelpText( display, UiText.Format( UiText.ReadOnlyOriginalSelectTextToCopy, buffer.Path, ShortcutConvention.Current.Describe( Avalonia.Input.Key.C, ShortcutKeys.Command ) ) );
        var copy = new MenuItem
        {
            Header = UiText.CopySelectedText
        };
        var all = new MenuItem
        {
            Header = UiText.SelectParagraph
        };
        copy.Click += ( _, _ ) => display.Copy();
        all.Click += ( _, _ ) => display.SelectAll();
        var menu = new ContextMenu
        {
            Items = { copy, all }
        };
        menu.Opening += ( _, _ ) => copy.IsEnabled = display.CanCopy;
        display.ContextMenu = menu;
    }

    private TextBlock ResourceBoundary( SourceBuffer buffer, bool design = false )
    {
        var inSpine = Session.BookFor( buffer.Side )!.Documents.Any( document => document.Path == buffer.Path );
        var caption = inSpine ? design ? UiText.ChapterBoundarySuffix : UiText.SourceDocumentSuffix : UiText.AuxiliaryDocumentSuffix;
        var label = ChromeText( buffer.Path + caption, StudioClasses.Muted );
        if ( design )
        {
            label.Classes.Add( StudioClasses.DesignResourceBoundary );
        }

        label.Tag = new DocumentLocation( buffer.Side, buffer.Path );
        AutomationProperties.SetName( label, UiText.Format( UiText.ResourceBoundary, buffer.Side, buffer.Path ) );
        AutomationProperties.SetHelpText( label, UiText.ResourceEditingHelp );
        ToolTip.SetTip( label, buffer.Path + "\n" + UiText.ResourceEditingHelp );
        return label;
    }
}
