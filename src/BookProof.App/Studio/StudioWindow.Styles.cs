using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;
using AngleSharp.Dom;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string _selectedStyleId = "body";
    internal ParagraphSelection? StyleSelection
    {
        get; private set;
    }
    private bool _updatingStyleControls;
    private readonly Dictionary<SourceBuffer, ( int Revision, DesignDocument Model )> _codeStyleModels = [ ];
    internal Func<NamedStyle, Task<NamedStyle?>>? StyleDialogOverride;

    private Control StyleGalleryContent( IReadOnlyList<NamedStyle> styles )
    {
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4
        };
        foreach ( var id in new[ ]
        {
            "body",
            "heading-1",
            "quote"
        } )
        {
            var style = styles.First( s=>s.Id == id );
            var button = Cmd( "select-style:" + style.Id, style.Name );
            button.Content = new StackPanel
            {
                Spacing = 3,
                Children =
                {
                    new TextBlock
                    {
                        Text = style.Id == "heading-1" ? "AaBb":"AaBbCc",
                        FontFamily = StylePresentation.Font( style.Properties.GetValueOrDefault( "font-family" ) ),
                        FontSize = Math.Clamp( StylePresentation.Length( style.Properties.GetValueOrDefault( "font-size" ), 14 ), 12, 21 ),
                        FontWeight = style.Properties.GetValueOrDefault( "font-weight" ) == "bold" ? FontWeight.Bold:FontWeight.Normal,
                        FontStyle = style.Properties.GetValueOrDefault( "font-style" ) == "italic" ? FontStyle.Italic:FontStyle.Normal
                    },
                    new TextBlock
                    {
                        Text = style.Name,
                        FontSize = 10
                    }
                }
            };
            button.Classes.Remove( "studio-command" );
            button.Classes.Add( "studio-style-card" );
            button.Classes.Set( "selected", _selectedStyleId == id );
            button.MinWidth = 86;
            button.IsEnabled = Mockup || CanApplyNamedStyle( );
            cards.Children.Add( button );
        }
        var choices = new ComboBox
        {
            ItemsSource = styles,
            SelectedItem = styles.FirstOrDefault( s=>s.Id == _selectedStyleId ),
            Width = 155,
            MinHeight = 27,
            IsEnabled = Mockup || CanApplyNamedStyle( )
        };
        Track( "apply-style-choice", choices );
        if ( _actionsAttached )
        {
            _viewCleanup.Add( ( )=>Commands[ "apply-style-choice" ].Remove( choices ) );
        }

        Avalonia.Automation.AutomationProperties.SetName( choices, "All paragraph styles" );
        choices.SelectionChanged += async ( _, _ )=>
        {
            if ( ! _rendering && ! _updatingStyleControls && choices.SelectedItem is NamedStyle style )
            {
                await ExecuteAsync( "select-style:" + style.Id );
            }
        };
        var modify = Cmd( "modify-style", "Modify…", "stylesheet" );
        var create = Cmd( "new-style", "New…", "plus" );
        foreach ( var button in new[ ]
        {
            modify,
            create
        } )
        {
            button.MinHeight = 24;
            button.Padding = new Thickness( 6, 1 );
        }
        cards.Children.Add( new StackPanel
        {
            Spacing = 2,
            Children =
            {
                choices,
                Row( modify, create )
            }
        } );
        return cards;
    }

    private void UpdateStyleCatalog( )
    {
        var catalog = Session.Project.After is { } book ? BookStyles.Catalog( book ):BookStyles.Defaults;
        UpdateStyleInspector( );
        this.FindControl<ContentControl>( "StudioStyleGallery" ) !.Content = StyleGalleryContent( catalog );
    }

    private void AttachStyleActions( )
    {
        this.FindControl<ComboBox>( "StudioInspectorStyle" ) !.SelectionChanged += async ( _, _ )=>
        {
            if ( _rendering || _updatingStyleControls )
                return;
            if ( this.FindControl<ComboBox>( "StudioInspectorStyle" ) !.SelectedItem is NamedStyle style )
            {
                await ExecuteAsync( "select-style:" + style.Id );
            }
        };
    }

    internal void SelectParagraph( SourceBuffer buffer, int index )
    {
        var selection = new ParagraphSelection( buffer.Side, buffer.Path, index, buffer.Revision );
        if ( StyleSelection == selection && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path && ! _pdfFocused )
        {
            UpdateStyleInspector( );
            return;
        }
        StyleSelection = selection;
        ActivateBookSource( buffer.Side, buffer.Path );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( view.Position?.BlockIndex != index && _designAnchors.TryGetValue( ( buffer.Side, buffer.Path, index ), out var target ) && target.Tag is DocumentLocation location )
        {
            view.Position = location with
            {
                BlockIndex = index
            };
            view.Selection = new( view.Position, view.Position );
            NavigationChanged( buffer.Side, false );
        }
    }

    private void SelectCodeParagraph( SourceBuffer buffer, int offset )
    {
        if ( Session.BookFor( buffer.Side )?.AllDocuments.Any( d=>d.Path == buffer.Path ) != true )
        {
            StyleSelection = null;
            UpdateStyleInspector( );
            return;
        }
        if ( buffer.Error != null )
        {
            StyleSelection = null;
            UpdateStyleInspector( );
            return;
        }
        if ( SourceLocationModel( buffer ).BlockAtSourceOffset( offset ) is { } index )
        {
            SelectParagraph( buffer, index );
        }
        else
        {
            StyleSelection = null;
            UpdateStyleInspector( );
        }
    }

    private void UpdateStyleInspector( )
    {
        if ( Mockup )
            return;
        _updatingStyleControls = true;
        try
        {
            foreach ( var pair in Commands.Where( p=>p.Key.StartsWith( "select-style:", StringComparison.Ordinal ) || p.Key == "apply-style-choice" ) )
            {
                foreach ( var control in pair.Value )
                {
                    control.IsEnabled = CanApplyNamedStyle( );
                }
            }

            var choice = this.FindControl<ComboBox>( "StudioInspectorStyle" ) !;
            var catalog = Session.Project.After is { } revision ? BookStyles.Catalog( revision ):BookStyles.Defaults;
            choice.ItemsSource = catalog;
            choice.SelectedItem = null;
            choice.IsEnabled = false;
            var selection = StyleSelection;
            var buffer = selection == null ? null:Session.Buffers.FirstOrDefault( b=>b.Side == selection.Side && b.Path == selection.Path );
            if ( selection == null || buffer == null || buffer.Revision != selection.Revision || _pdfFocused || State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
            {
                this.FindControl<TextBlock>( "StudioParagraphSelection" ) !.Text = "Select a paragraph in Design or place the Code caret inside one.";
                foreach ( var name in new[ ]
                {
                    "StudioParagraphFont",
                    "StudioParagraphSize",
                    "StudioParagraphSpacing",
                    "StudioParagraphTag"
                } )
                {
                    this.FindControl<TextBlock>( name ) !.Text = "—";
                }

                this.FindControl<TextBlock>( "StudioParagraphStructure" ) !.Text = "No paragraph selected.";
                this.FindControl<TextBox>( "StudioParagraphCss" ) !.Text = "";
                return;
            }
            var model = SourceLocationModel( buffer );
            if ( selection.Index >= model.Blocks.Count )
                return;
            var element = model.Blocks[ selection.Index ];
            var formatting = model.Formatting( element );
            var location = State.ViewFor( selection.Side, selection.Path ).Position;
            var inspectedOffset = location == null ? null:location.SourceOffset ?? model.SourceOffsetAtLocation( location, State.ViewFor( selection.Side, selection.Path ).Selection?.Direction == SelectionDirection.Forward );
            var inspected = inspectedOffset is { } offset ? model.ElementAtSourceOffset( offset ):null;
            if ( inspected == null || inspected != element && ! inspected.Ancestors<IElement>( ).Contains( element ) )
            {
                inspected = element;
            }

            var style = catalog.FirstOrDefault( s=>element.ClassList.Contains( s.ClassName ) );
            _selectedStyleId = style?.Id ?? ( element.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" ? "heading-" + element.LocalName[ 1 ]:element.LocalName == "blockquote" ? "quote":"body" );
            foreach ( var control in Commands.GetValueOrDefault( "apply-style-choice" ) ?? [ ] )
            {
                if ( control is ComboBox all )
                {
                    all.SelectedItem = all.Items.OfType<NamedStyle>( ).FirstOrDefault( s=>s.Id == _selectedStyleId );
                }
            }

            choice.SelectedItem = catalog.FirstOrDefault( s=>s.Id == _selectedStyleId );
            choice.IsEnabled = selection.Side == BookSide.Revision && buffer.Error == null;
            this.FindControl<TextBlock>( "StudioParagraphSelection" ) !.Text = $"{selection.Side} · paragraph {selection.Index + 1}" + ( style == null ? " · no named class":"" ) + ( inspected != element ? " · element " + inspected.LocalName:"" );
            this.FindControl<TextBlock>( "StudioParagraphFont" ) !.Text = formatting.GetValueOrDefault( "font-family" ) ?? "Inherited";
            this.FindControl<TextBlock>( "StudioParagraphSize" ) !.Text = formatting.GetValueOrDefault( "font-size" ) ?? "Inherited";
            this.FindControl<TextBlock>( "StudioParagraphSpacing" ) !.Text = formatting.GetValueOrDefault( "line-height" ) ?? "Inherited";
            this.FindControl<TextBlock>( "StudioParagraphTag" ) !.Text = element.LocalName;
            this.FindControl<TextBlock>( "StudioParagraphStructure" ) !.Text = string.Join( " › ", inspected.Ancestors<AngleSharp.Dom.IElement>( ).Reverse( ).Select( e=>e.LocalName ).Append( inspected.LocalName ) ) + "\n\nID: " + ( inspected.Id ?? "—" ) + "\nClass: " + inspected.ClassName;
            this.FindControl<TextBox>( "StudioParagraphCss" ) !.Text = string.Join( "\n", model.Formatting( inspected ).OrderBy( p=>p.Key ).Select( p=>p.Key + ": " + p.Value + ";" ) );
            foreach ( var ( id, view ) in Commands.Where( p=>p.Key.StartsWith( "select-style:", StringComparison.Ordinal ) ) )
            {
                foreach ( var control in view )
                {
                    control.Classes.Set( "selected", id == "select-style:" + _selectedStyleId );
                }
            }
        }
        finally
        {
            _updatingStyleControls = false;
        }
    }

    private bool CanApplyNamedStyle( )=>Session != null && ! _pdfFocused && StyleSelection is { Side:BookSide.Revision } selection && State.ActiveSide == selection.Side && State.ActivePath == selection.Path && Session.Buffers.Any( b=>b.Side == selection.Side && b.Path == selection.Path && b.Revision == selection.Revision && b.Error == null );

    private async Task ApplySelectedStyleAsync( string id )
    {
        if ( StyleSelection == null || _pdfFocused )
        {
            throw new InvalidOperationException( "Select a revision paragraph in Design or Code first." );
        }

        var selection = StyleSelection;
        if ( State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
        {
            throw new InvalidOperationException( "Select a paragraph in the active source first." );
        }

        await Session.ApplyStyleAsync( selection, id );
        _selectedStyleId = id;
        StyleSelection = selection with
        {
            Revision = Session.Open( selection.Side, selection.Path ).Revision
        };
        await RefreshLiveAsync( );
        GlobalStatus.Text = "Paragraph style applied · reusable CSS · Undo available";
    }

    private async Task EditNamedStyleAsync( bool create )
    {
        var book = Session.Project.After ?? throw new InvalidOperationException( "Open a revision EPUB first." );
        var style = BookStyles.Catalog( book ).FirstOrDefault( s=>s.Id == _selectedStyleId ) ?? BookStyles.Defaults[ 0 ];
        if ( create )
        {
            var id = Guid.NewGuid( ).ToString( "N" );
            style = BookStyles.Copy( style ) with
            {
                Id = "user-" + id,
                Name = "New style",
                ClassName = "bp-user-" + id,
                Tag = style.Tag ?? "p"
            };
        }
        var selected = StyleDialogOverride != null ? await StyleDialogOverride( style ):await new StyleEditorDialog( style, create ).ShowDialog<NamedStyle?>( this );
        if ( selected == null )
            return;
        var selection = StyleSelection;
        var selectionCurrent = selection != null && Session.Open( selection.Side, selection.Path ).Revision == selection.Revision;
        await Session.ModifyStyleAsync( selected );
        _selectedStyleId = selected.Id;
        if ( selectionCurrent )
        {
            StyleSelection = selection ! with
            {
                Revision = Session.Open( selection !.Side, selection.Path ).Revision
            };
        }

        await RefreshLiveAsync( );
        GlobalStatus.Text = $"Saved style: {selected.Name} · {selected.Selector} · reusable CSS";
    }
}
