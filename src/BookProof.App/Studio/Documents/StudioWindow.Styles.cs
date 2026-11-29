using Avalonia.Layout;
using AngleSharp.Dom;
using BookProof.App.Shell.Ribbon;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string SelectStylePrefix = "select-style:";
    private const string ModifyStyleCommand = "modify-style";
    private const string NewStyleCommand = "new-style";
    private const string DuplicateStyleCommand = "duplicate-style";
    private const string DeleteStyleCommand = "delete-style";
    private const string StyleUsageCommand = "style-usage";
    private const string RenameStyleCommand = "rename-style";
    private const string RenameStylePrefix = RenameStyleCommand + ":";
    private const string ModifyStylePrefix = ModifyStyleCommand + ":";
    private const string DuplicateStylePrefix = DuplicateStyleCommand + ":";
    private const string DeleteStylePrefix = DeleteStyleCommand + ":";
    private const string StyleSpecimen = "AaBbCc";
    private const string HeadingStyleSpecimen = "AaBb";
    private const double StyleSpecimenBasisSize = 14;
    private const double StyleSpecimenMinimumSize = 12;
    private const double StyleSpecimenMaximumSize = 21;

    private string _selectedStyleId = BookStyles.BodyId;

    internal ParagraphSelection? StyleSelection { get; private set; }

    private bool _updatingStyleControls;

    /// <summary>The Styles panel's live list of the book's styles, with the commands its rows registered.</summary>
    private readonly StackPanel _stylesPanelList = new()
    {
        Name = "StudioStylesPanelList",
        Classes = { "studio-styles-panel-list" }
    };

    private List<( string Id, Control Control )> _stylesPanelCommands = [];

    internal StackPanel StylesPanelList => _stylesPanelList;

    /// <summary>Retires the previous gallery's command controls, including those built before actions were attached.</summary>
    private void ReplaceStyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        foreach ( var ( id, control ) in _ribbon.CurrentGallery.Commands )
        {
            Commands.GetValueOrDefault( id )?.Remove( control );
        }

        ClearGalleryPreview();
        _ribbon.ReplaceGallery( StyleGallery( styles ) );
        RefreshDesignGallery();
        ReplaceStylesPanel( styles );
    }

    /// <summary>
    /// Lists every style of the book in the Styles panel with its name and paragraph count. A row applies its style through the
    /// gallery's own command and offers the gallery's style actions in its context menu.
    /// </summary>
    private void ReplaceStylesPanel( IReadOnlyList<NamedStyle> styles )
    {
        foreach ( var ( id, control ) in _stylesPanelCommands )
        {
            Commands.GetValueOrDefault( id )?.Remove( control );
        }

        List<( string Id, Control Control )> commands = [];
        var usage = Session?.Project.After is { } book ? StyleUsage.Counts( book, styles ) : null;
        _stylesPanelList.Children.Clear();
        foreach ( var style in styles )
        {
            var command = SelectStyleCommand( style.Id );
            var name = BookStyles.DisplayName( style );
            var button = Cmd( command, name );
            commands.Add( ( command, button ) );
            button.Content = Row( StyleSpecimenText( style ), Text( name ) );
            button.ContextMenu = StyleContextMenu( style, commands );
            button.Classes.Set( "selected", _selectedStyleId == style.Id );
            button.IsEnabled = Mockup || CanApplyNamedStyle();
            var uses = usage?.GetValueOrDefault( style.Id ) ?? 0;
            var count = Text( UiText.Format( UiText.StyleParagraphCount, uses ), "muted" );
            Avalonia.Automation.AutomationProperties.SetName( count, UiText.Format( UiText.StyleUsageDescription, name, uses ) );
            _stylesPanelList.Children.Add( Row( button, count ) );
        }

        _stylesPanelCommands = commands;
    }

    private StyleGalleryPresentation StyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        List<( string Id, Control Control )> commands = [];
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-style-gallery" }
        };
        foreach ( var style in styles )
        {
            var command = SelectStyleCommand( style.Id );
            var button = Cmd( command, BookStyles.DisplayName( style ) );
            commands.Add( ( command, button ) );
            button.ContextMenu = StyleContextMenu( style, commands );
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
            button.Classes.Set( "selected", _selectedStyleId == style.Id );
            button.IsEnabled = Mockup || CanApplyNamedStyle();
            PreviewOn( button, () => PreviewStyle( style ) );
            cards.Children.Add( button );
        }
        var choices = new ComboBox
        {
            ItemsSource = styles,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<NamedStyle>( ( style, _ ) =>
                style is null ? new TextBlock() : Row( StyleSpecimenText( style ), Text( BookStyles.DisplayName( style ) ) ) ),
            SelectedItem = styles.FirstOrDefault( s => s.Id == _selectedStyleId ),
            Classes = { "studio-style-gallery-choice" },
            IsEnabled = Mockup || CanApplyNamedStyle()
        };
        choices.ContextMenu = StyleContextMenu( choices.SelectedItem as NamedStyle ?? styles[ 0 ], commands );
        Avalonia.Automation.AutomationProperties.SetName( choices, UiText.AllParagraphStyles );
        choices.SelectionChanged += ( _, _ ) =>
        {
            if ( !_rendering && !_updatingStyleControls && choices.SelectedItem is NamedStyle style )
            {
                choices.AfterDropDownCloses( async () => await ExecuteAsync( SelectStyleCommand( style.Id ) ) );
            }
        };
        return new( new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-style-gallery-actions" },
            Children =
            {
                RibbonGallery.Create( cards, UiText.RibbonMoreStyles, flyout => ExpandedStyles( styles, flyout ), ClearGalleryPreview ),
                choices
            }
        },
            [ .. commands ],
            choices );
    }

    private ContextMenu StyleContextMenu( NamedStyle style, List<( string Id, Control Control )> commands )
    {
        var menu = new ContextMenu();
        foreach ( var definition in NamedStyleCommands( style ) )
        {
            var command = definition.Id;
            var item = new MenuItem
            {
                Header = definition.Title,
                Tag = command
            };
            Track( command, item );
            commands.Add( ( command, item ) );
            if ( _actionsAttached )
            {
                item.Click += async ( _, _ ) => await ExecuteAsync( command );
            }
            menu.Items.Add( item );
        }
        return menu;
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
        _inspector.Style.SelectionChanged += ( _, _ ) =>
        {
            if ( _rendering || _updatingStyleControls || _inspector.Style.SelectedItem is not NamedStyle style )
                return;
            _inspector.Style.AfterDropDownCloses( async () => await ExecuteAsync( SelectStyleCommand( style.Id ) ) );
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
            foreach ( var control in StyleSelectionControls().Select( entry => entry.Control ).Append( _ribbon.CurrentGallery.Choice ).Concat( AlignmentControls ) )
            {
                control.IsEnabled = canApply;
            }

            var choice = _inspector.Style;
            var catalog = CurrentStyleCatalog();
            _homeStyle.IsEnabled = canApply;
            _homeStyle.ItemsSource = catalog;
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
        _inspector.Selection.Text = UiText.SelectAParagraphInDesignOrPlaceTheCode;
        foreach ( var value in _inspector.Formatting.Values )
        {
            value.Text = InspectorPanel.NoValue;
        }
        _inspector.Tag.Text = InspectorPanel.NoValue;
        ShowSelectionCharacters( _fontChoicesBook, null, null );
        ClearParagraphIdentity();

        _inspector.Structure.Text = UiText.NoParagraphSelected;
        ClearDomStructure();
        _inspector.Css.Text = "";
        _inspector.Cascade.Children.Clear();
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
        _homeStyle.SelectedItem = catalog.FirstOrDefault( s => s.Id == styleId );
        var all = _ribbon.CurrentGallery.Choice;
        all.SelectedItem = all.Items.OfType<NamedStyle>().FirstOrDefault( style => style.Id == styleId );

        _inspector.Style.SelectedItem = catalog.FirstOrDefault( s => s.Id == styleId );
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
        _inspector.Selection.Text = paragraphCount > 1 ? UiText.Format( UiText.SelectedParagraphsSummary, selection.Side, paragraphCount ) : UiText.Format( UiText.SelectedParagraphSummary,
            selection.Side,
            selection.Index + 1,
            named ? "" : UiText.NoNamedClassSuffix,
            inspected != element ? UiText.Format( UiText.InspectedElementSuffix, inspected.LocalName ) : "" );
        _inspector.Tag.Text = element.LocalName;
        _inspector.Structure.Text = UiText.Format( UiText.IDClass,
            string.Join( " › ", inspected.Ancestors<AngleSharp.Dom.IElement>().Reverse().Select( e => e.LocalName ).Append( inspected.LocalName ) ),
            ( inspected.Id ?? InspectorPanel.NoValue ),
            inspected.ClassName );
        _inspector.Css.Text = string.Join( "\n", model.Formatting( inspected ).OrderBy( p => p.Key ).Select( p => p.Key + ": " + p.Value + ";" ) );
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

    private void RegisterStyleCommands()
    {
        _commandRouter.Register( [ ModifyStyleCommand, NewStyleCommand, DuplicateStyleCommand ],
            id => EditNamedStyleAsync( id, _selectedStyleId ), _ => RevisionUnavailable() );
        _commandRouter.Register( DeleteStyleCommand, () => DeleteNamedStyleAsync( _selectedStyleId ), RevisionUnavailable );
        _commandRouter.Register( StyleUsageCommand, ShowStyleUsageAsync, RevisionUnavailable );
        _commandRouter.Register( "remove-unused-styles", RemoveUnusedStylesAsync, RevisionUnavailable );
        _commandRouter.Register( "find-style-instances", FindStyleInstancesAsync, RevisionUnavailable );
        _commandRouter.Register( "replace-style", ReplaceStyleAsync, RevisionUnavailable );
        _commandRouter.Register( "merge-styles", MergeStylesAsync, RevisionUnavailable );
        _commandRouter.Register( "import-styles", ImportStylesAsync, RevisionUnavailable );
        _commandRouter.Register( "export-styles", ExportStylesAsync, () => RevisionUnavailable() ?? ( FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish : null ) );
        _commandRouter.Register( RenameStyleCommand, () => RenameNamedStyleAsync( _selectedStyleId ), RevisionUnavailable );
        _commandRouter.RegisterPrefix( RenameStylePrefix, id => RenameNamedStyleAsync( id[ RenameStylePrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( BookThemesCommand, ManageBookThemesAsync, RevisionUnavailable );
        _commandRouter.Register( OptimizeStylesCommand, OptimizeStylesAsync, RevisionUnavailable );
        _commandRouter.RegisterPrefix( ModifyStylePrefix, id => EditNamedStyleAsync( ModifyStyleCommand, id[ ModifyStylePrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.RegisterPrefix( DuplicateStylePrefix, id => EditNamedStyleAsync( DuplicateStyleCommand, id[ DuplicateStylePrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.RegisterPrefix( DeleteStylePrefix, id => DeleteNamedStyleAsync( id[ DeleteStylePrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( UpdateStyleCommand, () => UpdateNamedStyleAsync( _selectedStyleId ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.Register( StyleFromSelectionCommand, CreateStyleFromSelectionAsync, () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( UpdateStylePrefix, id => UpdateNamedStyleAsync( id[ UpdateStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( SelectStylePrefix, id => ApplySelectedStyleAsync( id[ SelectStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
    }

    /// <summary>The source a style use is located in: the valid draft of an open document, else the committed source.</summary>
    private string LiveRevisionSource( Book book, string path ) => Session.FindBuffer( BookSide.Revision, path )?.ValidPreview ?? book.GetDocumentSource( path );

    /// <summary>Lists every use of each style and opens the chosen one.</summary>
    private Task ShowStyleUsageAsync() => OpenStyleUseAsync( ( book, usage ) => Dialogs.StyleUsageAsync( this, UiText.RibbonStyleUsage, usage, _selectedStyleId ) );

    /// <summary>Lists the elements that carry the selected style's class, not elements that merely look alike, and opens the chosen one.</summary>
    private Task FindStyleInstancesAsync() => OpenStyleUseAsync( ( book, usage ) =>
    {
        var selected = usage.FirstOrDefault( entry => entry.Style.Id == _selectedStyleId ) ?? throw new BookOperationRefusedException( Core.Localization.ErrorText.TheNamedStyleNoLongerExists );
        return Dialogs.StyleUsageAsync( this, UiText.Format( UiText.StyleInstancesTitle, BookStyles.DisplayName( selected.Style ) ), [ selected ], selected.Style.Id );
    } );

    /// <summary>
    /// Locates the style uses in the live sources, lets the user choose one and opens it in place, keeping any draft. The
    /// chosen document's source is rechecked after the dialog closes, because a position only holds for the source it
    /// was located in.
    /// </summary>
    private async Task OpenStyleUseAsync( Func<Book, IReadOnlyList<StyleUsageEntry>, Task<StyleUse?>> choose )
    {
        var session = Session;
        var book = session.Project.After!;
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        var usage = StyleUsage.Locate( book, BookStyles.Catalog( book ), path => sources[ path ] = LiveRevisionSource( book, path ) );
        var use = await choose( book, usage );
        if ( use is null )
            return;
        if ( _closed || !ReferenceEquals( Session, session ) || !ReferenceEquals( book, session.Project.After ) || book.FindDocument( use.Path ) is null
            || LiveRevisionSource( book, use.Path ) != sources[ use.Path ] )
        {
            GlobalStatus.Text = UiText.StyleUsageContextChanged;
            return;
        }

        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, use.Path )
        {
            SourceOffset = use.SourceOffset,
            BlockIndex = use.BlockIndex
        } );
        GlobalStatus.Text = UiText.Format( UiText.StyleUseOpened, use.Path, use.BlockIndex + 1 );
    }
}
