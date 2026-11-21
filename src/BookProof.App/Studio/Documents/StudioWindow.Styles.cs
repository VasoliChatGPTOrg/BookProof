using Avalonia.Layout;
using AngleSharp.Dom;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string SelectStylePrefix = "select-style:";
    private const string StyleChoiceCommand = "apply-style-choice";
    private const string ModifyStyleCommand = "modify-style";
    private const string NewStyleCommand = "new-style";
    private const string NoInspectorValue = "—";
    private const string StyleSpecimen = "AaBbCc";
    private const string HeadingStyleSpecimen = "AaBb";
    private const double StyleSpecimenBasisSize = 14;
    private const double StyleSpecimenMinimumSize = 12;
    private const double StyleSpecimenMaximumSize = 21;
    private static readonly ImmutableArray<string> GalleryStyleIds = [ BookStyles.BodyId, BookStyles.HeadingId( 1 ), BookStyles.QuoteId ];

    private string _selectedStyleId = BookStyles.BodyId;
    private ImmutableArray<( string Id, Control Control )> _styleGalleryCommands = [];

    internal ParagraphSelection? StyleSelection { get; private set; }

    private bool _updatingStyleControls;

    /// <summary>Retires the previous gallery's command controls, including those built before actions were attached.</summary>
    private void ReplaceStyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        foreach ( var ( id, control ) in _styleGalleryCommands )
        {
            Commands.GetValueOrDefault( id )?.Remove( control );
        }

        ( _styleGalleryControl.Content, _styleGalleryCommands ) = StyleGallery( styles );
    }

    private ( Control Content, ImmutableArray<( string Id, Control Control )> Commands ) StyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        List<( string Id, Control Control )> commands = [];
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-style-gallery" }
        };
        foreach ( var id in GalleryStyleIds )
        {
            var style = styles.First( s => s.Id == id );
            var command = SelectStyleCommand( style.Id );
            var button = Cmd( command, BookStyles.DisplayName( style ) );
            commands.Add( ( command, button ) );
            button.ContextMenu = StyleUpdateContext( style, commands );
            button.Content = new StackPanel
            {
                Classes = { "studio-style-card-content" },
                Children =
                {
                    StyleSpecimenText( style ),
                    new TextBlock
                    {
                        Text = BookStyles.DisplayName( style ),
                        Classes = { "studio-style-card-name" }
                    }
                }
            };
            button.Classes.Remove( "studio-command" );
            button.Classes.Add( "studio-style-card" );
            button.Classes.Set( "selected", _selectedStyleId == id );
            button.IsEnabled = Mockup || CanApplyNamedStyle();
            cards.Children.Add( button );
        }
        var choices = new ComboBox
        {
            ItemsSource = styles,
            SelectedItem = styles.FirstOrDefault( s => s.Id == _selectedStyleId ),
            Classes = { "studio-style-gallery-choice" },
            IsEnabled = Mockup || CanApplyNamedStyle()
        };
        choices.ContextMenu = StyleUpdateContext( choices.SelectedItem as NamedStyle ?? styles[ 0 ], commands );
        Track( StyleChoiceCommand, choices );
        commands.Add( ( StyleChoiceCommand, choices ) );
        Avalonia.Automation.AutomationProperties.SetName( choices, UiText.AllParagraphStyles );
        choices.SelectionChanged += ( _, _ ) =>
        {
            if ( !_rendering && !_updatingStyleControls && choices.SelectedItem is NamedStyle style )
            {
                choices.AfterDropDownCloses( async () => await ExecuteAsync( SelectStyleCommand( style.Id ) ) );
            }
        };
        var modify = Cmd( ModifyStyleCommand, UiText.Modify, "stylesheet" );
        var create = Cmd( NewStyleCommand, UiText.New, "plus" );
        commands.Add( ( ModifyStyleCommand, modify ) );
        commands.Add( ( NewStyleCommand, create ) );
        foreach ( var button in new[] { modify, create } )
        {
            button.Classes.Add( "studio-style-gallery-action" );
        }
        cards.Children.Add( new StackPanel
        {
            Classes = { "studio-style-gallery-actions" },
            Children = { choices, Row( modify, create ) }
        } );
        return ( cards, [ .. commands ] );
    }

    private ContextMenu StyleUpdateContext( NamedStyle style, List<( string Id, Control Control )> commands )
    {
        var command = UpdateStylePrefix + style.Id;
        var item = new MenuItem
        {
            Header = UiText.Format( UiText.UpdateStyleToMatchSelection, BookStyles.DisplayName( style ) ),
            Tag = command
        };
        Track( command, item );
        commands.Add( ( command, item ) );
        if ( _actionsAttached )
        {
            item.Click += async ( _, _ ) => await ExecuteAsync( command );
        }

        return new ContextMenu
        {
            Items = { item }
        };
    }

    private static TextBlock StyleSpecimenText( NamedStyle style )
    {
        var properties = style.Properties;
        var size = StylePresentation.Length( properties.GetValueOrDefault( CssProperties.FontSize ), StyleSpecimenBasisSize );
        return new TextBlock
        {
            Text = style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) ? HeadingStyleSpecimen : StyleSpecimen,
            FontFamily = StylePresentation.Font( properties.GetValueOrDefault( CssProperties.FontFamily ) ),
            FontSize = Math.Clamp( size, StyleSpecimenMinimumSize, StyleSpecimenMaximumSize ),
            FontWeight = StylePresentation.Weight( properties.GetValueOrDefault( CssProperties.FontWeight ) ),
            FontStyle = StylePresentation.Slant( properties.GetValueOrDefault( CssProperties.FontStyle ) )
        };
    }

    private static string SelectStyleCommand( string styleId ) => SelectStylePrefix + styleId;

    private IReadOnlyList<NamedStyle> CurrentStyleCatalog() => Session.Project.After is { } book ? BookStyles.Catalog( book ) : BookStyles.Defaults;

    private IEnumerable<( string Id, Control Control )> StyleSelectionControls() => Commands
        .Where( pair => pair.Key.StartsWith( SelectStylePrefix, StringComparison.Ordinal ) )
        .SelectMany( pair => pair.Value.Select( control => ( pair.Key, control ) ) );

    private void UpdateStyleCatalog()
    {
        var catalog = CurrentStyleCatalog();
        UpdateStyleInspector();
        ReplaceStyleGallery( catalog );
    }

    private void AttachStyleActions()
    {
        _inspectorStyleControl.SelectionChanged += ( _, _ ) =>
        {
            if ( _rendering || _updatingStyleControls || _inspectorStyleControl.SelectedItem is not NamedStyle style )
                return;
            _inspectorStyleControl.AfterDropDownCloses( async () => await ExecuteAsync( SelectStyleCommand( style.Id ) ) );
        };
    }

    internal void SelectParagraph( SourceBuffer buffer, int index, bool preserveSelection = false )
    {
        var selection = new ParagraphSelection( buffer.Side, buffer.Path, index, buffer.Revision );
        if ( StyleSelection == selection && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path && !_pdfFocused )
        {
            UpdateStyleInspector();
            return;
        }
        StyleSelection = selection;
        ActivateBookSource( buffer.Side, buffer.Path );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( !preserveSelection && view.Position?.BlockIndex != index && Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var target ) && target.Tag is DocumentLocation location )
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
        if ( Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null
            || buffer.Error is not null )
        {
            StyleSelection = null;
            UpdateStyleInspector();
            return;
        }
        var model = SourceLocationModel( buffer );
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        var indices = model.SelectedBlockIndices( selection );
        var index = model.BlockAtSourceOffset( offset );
        if ( indices.Length > 0 )
        {
            index = selection?.Direction == SelectionDirection.Backward ? indices[ 0 ] : indices[ ^ 1 ];
        }
        if ( index is { } selected )
        {
            SelectParagraph( buffer, selected, preserveSelection: true );
        }
        else
        {
            StyleSelection = null;
            UpdateStyleInspector();
        }
    }

    private void UpdateStyleInspector()
    {
        if ( Mockup )
            return;
        _updatingStyleControls = true;
        try
        {
            var canApply = CanApplyNamedStyle();
            foreach ( var control in StyleSelectionControls().Select( entry => entry.Control ).Concat( Commands.GetValueOrDefault( StyleChoiceCommand ) ?? [] ).Concat( AlignmentControls ) )
            {
                control.IsEnabled = canApply;
            }

            var choice = _inspectorStyleControl;
            var catalog = CurrentStyleCatalog();
            choice.ItemsSource = catalog;
            choice.SelectedItem = null;
            choice.IsEnabled = false;
            var selection = StyleSelection;
            var buffer = selection is null ? null : Session.FindBuffer( selection.Side, selection.Path );
            if ( selection is null || buffer is null || buffer.Revision != selection.Revision || _pdfFocused || State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
            {
                ClearParagraphInspector();
                return;
            }
            var model = SourceLocationModel( buffer );
            if ( selection.Index >= model.Blocks.Count )
                return;
            var element = model.Blocks[ selection.Index ];
            var inspected = InspectedElement( model, selection, element );
            var style = catalog.FirstOrDefault( s => element.ClassList.Contains( s.ClassName ) );
            SelectParagraphStyle( catalog, style?.Id ?? BookStyles.DefaultIdFor( element.LocalName ) );
            choice.IsEnabled = selection.Side == BookSide.Revision && buffer.Error is null;
            ShowParagraphDetails( model, selection, element, inspected, style is not null );
            ShowParagraphIdentity( element, inspected, choice.IsEnabled );
        }
        finally
        {
            _updatingStyleControls = false;
        }
    }

    private void ClearParagraphInspector()
    {
        _paragraphSelectionControl.Text = UiText.SelectAParagraphInDesignOrPlaceTheCode;
        foreach ( var value in _paragraphFormattingControls.Values )
        {
            value.Text = NoInspectorValue;
        }
        _paragraphTagControl.Text = NoInspectorValue;
        ShowSelectionCharacters( _fontChoicesBook, null, null );
        ClearParagraphIdentity();

        _paragraphStructureControl.Text = UiText.NoParagraphSelected;
        ClearDomStructure();
        _paragraphCssControl.Text = "";
        _cssCascadeControl.Children.Clear();
    }

    /// <summary>The element at the selection's source position when it lies inside the paragraph; otherwise the paragraph.</summary>
    private IElement InspectedElement( DesignDocument model, ParagraphSelection selection, IElement element )
    {
        var view = State.ViewFor( selection.Side, selection.Path );
        var location = view.Position;
        var inspectedOffset = location is null ? null : location.SourceOffset ?? model.SourceOffsetAtLocation( location, view.Selection?.Direction == SelectionDirection.Forward );
        if ( view.Selection is { } range && range.Anchor != range.Active &&
            model.SourceOffsetAtLocation( range.Anchor ) is { } anchor && model.SourceOffsetAtLocation( range.Active ) is { } active )
        {
            inspectedOffset = Math.Min( anchor, active );
        }
        var inspected = inspectedOffset is { } offset ? model.ElementAtSourceOffset( offset ) : null;
        return inspected is null || inspected != element && !inspected.Ancestors<IElement>().Contains( element ) ? element : inspected;
    }

    /// <summary>Shows the paragraph's named style in the ribbon galleries, the Inspector choice and the style commands.</summary>
    private void SelectParagraphStyle( IReadOnlyList<NamedStyle> catalog, string styleId )
    {
        _selectedStyleId = styleId;
        foreach ( var control in Commands.GetValueOrDefault( StyleChoiceCommand ) ?? [] )
        {
            if ( control is ComboBox all )
            {
                all.SelectedItem = all.Items.OfType<NamedStyle>().FirstOrDefault( s => s.Id == styleId );
            }
        }

        _inspectorStyleControl.SelectedItem = catalog.FirstOrDefault( s => s.Id == styleId );
        var selectedCommand = SelectStyleCommand( styleId );
        foreach ( var ( id, control ) in StyleSelectionControls() )
        {
            control.Classes.Set( "selected", id == selectedCommand );
        }
    }

    /// <summary>Summarizes the paragraph's formatting and the inspected element's path, identity and computed CSS.</summary>
    private void ShowParagraphDetails( DesignDocument model, ParagraphSelection selection, IElement element, IElement inspected, bool named )
    {
        var paragraphCount = UpdateParagraphFormatting( model, selection, inspected );
        _paragraphSelectionControl.Text = paragraphCount > 1 ? UiText.Format( UiText.SelectedParagraphsSummary, selection.Side, paragraphCount ) : UiText.Format( UiText.SelectedParagraphSummary,
            selection.Side,
            selection.Index + 1,
            named ? "" : UiText.NoNamedClassSuffix,
            inspected != element ? UiText.Format( UiText.InspectedElementSuffix, inspected.LocalName ) : "" );
        _paragraphTagControl.Text = element.LocalName;
        _paragraphStructureControl.Text = UiText.Format( UiText.IDClass,
            string.Join( " › ", inspected.Ancestors<AngleSharp.Dom.IElement>().Reverse().Select( e => e.LocalName ).Append( inspected.LocalName ) ),
            ( inspected.Id ?? NoInspectorValue ),
            inspected.ClassName );
        _paragraphCssControl.Text = string.Join( "\n", model.Formatting( inspected ).OrderBy( p => p.Key ).Select( p => p.Key + ": " + p.Value + ";" ) );
        ShowDomStructure( selection.Side, selection.Path, model, inspected );
        ShowCssCascade( selection.Side, selection.Path, model, inspected );
    }

    private bool CanApplyNamedStyle() => Session is not null && !_pdfFocused && StyleSelection is { Side: BookSide.Revision } selection && State.ActiveSide == selection.Side && State.ActivePath == selection.Path && Session.Buffers.Any( b => b.Side == selection.Side && b.Path == selection.Path && b.Revision == selection.Revision && b.Error is null );

    private async Task ApplySelectedStyleAsync( string id )
    {
        if ( StyleSelection is null || _pdfFocused )
        {
            throw new BookOperationRefusedException( UiText.SelectARevisionParagraphInDesignOrCodeFirst );
        }

        var selection = StyleSelection;
        if ( State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
        {
            throw new BookOperationRefusedException( UiText.SelectAParagraphInTheActiveSourceFirst );
        }

        await Session.ApplyStyleAsync( selection, id );
        _selectedStyleId = id;
        StyleSelection = selection with
        {
            Revision = Session.Open( selection.Side, selection.Path ).Revision
        };
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.ParagraphStyleAppliedReusableCSSUndoAvailable;
    }

    private async Task EditNamedStyleAsync( bool create )
    {
        var book = Session.Project.After ?? throw new BookOperationRefusedException( UiText.OpenARevisionEPUBFirst );
        var template = BookStyles.Catalog( book ).FirstOrDefault( s => s.Id == _selectedStyleId ) ?? BookStyles.Defaults[ 0 ];
        var style = create ? BookStyles.CreateUserStyle( template, UiText.NewStyle ) : template;
        var selected = await Dialogs.StyleAsync( this, style, create );
        if ( selected is null )
            return;
        var currentSelection = StyleSelection is { } selection && Session.Open( selection.Side, selection.Path ).Revision == selection.Revision ? selection : null;
        await Session.ModifyStyleAsync( selected );
        _selectedStyleId = selected.Id;
        if ( currentSelection is not null )
        {
            StyleSelection = currentSelection with
            {
                Revision = Session.Open( currentSelection.Side, currentSelection.Path ).Revision
            };
        }

        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.SavedStyleReusableCSS, BookStyles.DisplayName( selected ), selected.Selector );
    }

    private void RegisterStyleCommands()
    {
        _commandRouter.Register( [ ModifyStyleCommand, NewStyleCommand ], id => EditNamedStyleAsync( id == NewStyleCommand ), _ => RevisionUnavailable() );
        _commandRouter.Register( UpdateStyleCommand, () => UpdateNamedStyleAsync( _selectedStyleId ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( UpdateStylePrefix, id => UpdateNamedStyleAsync( id[ UpdateStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( SelectStylePrefix, id => ApplySelectedStyleAsync( id[ SelectStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
    }
}
