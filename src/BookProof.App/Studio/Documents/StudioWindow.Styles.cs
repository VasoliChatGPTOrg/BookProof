using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Layout;
using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string SelectStylePrefix = "select-style:";
    private const string ModifyStyleCommand = "modify-style";
    private const string NewStyleCommand = "new-style";
    private const string DuplicateStyleCommand = "duplicate-style";
    private const string DeleteStyleCommand = "delete-style";
    private const string StyleUsageCommand = "style-usage";
    private const string StyleInventoryCommand = "style-inventory";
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

    private readonly SuppressionScope _updatingStyleControls = new();

    /// <summary>The Styles panel's live list of the book's styles, with the commands its rows registered.</summary>
    internal StackPanel StylesPanelList { get; } = new()
    {
        Name = "StudioStylesPanelList"
    };

    private List<( string Id, Control Control )> _stylesPanelCommands = [];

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
        var usage = Session.Project.After is { } book ? StyleUsage.Counts( book, styles ) : null;
        StylesPanelList.Children.Clear();
        foreach ( var style in styles )
        {
            var command = SelectStyleCommand( style.Id );
            var name = BookStyles.DisplayName( style );
            var button = Cmd( command, name );
            commands.Add( ( command, button ) );
            button.Content = Row( StyleSpecimenText( style ), Text( name ) );
            button.ContextMenu = StyleContextMenu( style, commands );
            button.Classes.Set( StudioClasses.Selected, _selectedStyleId == style.Id );
            button.IsEnabled = CanApplyNamedStyle();
            var uses = usage?.GetValueOrDefault( style.Id ) ?? 0;
            var count = Text( UiText.Format( UiText.StyleParagraphCount, uses ), StudioClasses.Muted );
            AutomationProperties.SetName( count, UiText.Format( UiText.StyleUsageDescription, name, uses ) );
            StylesPanelList.Children.Add( Row( button, count ) );
        }

        _stylesPanelCommands = commands;
    }

    private StyleGalleryPresentation StyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        List<( string Id, Control Control )> commands = [];
        var content = Strip( false );
        var quick = Strip( true );
        return new( content, quick, [ .. commands ] );
        Control Strip( bool forQuickAccess ) => RibbonGallery.Create( StyleCards( styles, commands ), UiText.RibbonMoreStyles, flyout => ExpandedStyles( styles, flyout ), ClearGalleryPreview, forQuickAccess );
    }

    /// <summary>One strip of style cards; every card applies its style, previews it on hover and offers the style's actions.</summary>
    private StackPanel StyleCards( IReadOnlyList<NamedStyle> styles, List<( string Id, Control Control )> commands )
    {
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.StyleGallery }
        };
        foreach ( var style in styles )
        {
            var command = SelectStyleCommand( style.Id );
            var button = Cmd( command, BookStyles.DisplayName( style ) );
            commands.Add( ( command, button ) );
            button.ContextMenu = StyleContextMenu( style, commands );
            button.Content = StyleCardContent( style );
            button.Classes.Remove( StudioClasses.Command );
            button.Classes.Add( StudioClasses.StyleCard );
            button.Classes.Set( StudioClasses.Selected, _selectedStyleId == style.Id );
            button.IsEnabled = CanApplyNamedStyle();
            PreviewOn( button, () => PreviewStyle( style ) );
            cards.Children.Add( button );
        }
        return cards;
    }

    /// <summary>The specimen above the style's name, as every gallery card shows it.</summary>
    private static StackPanel StyleCardContent( NamedStyle style ) => new()
    {
        Classes = { StudioClasses.StyleCardContent },
        Children =
        {
            StyleSpecimenText( style ),
            new TextBlock
            {
                Text = BookStyles.DisplayName( style ),
                Classes = { StudioClasses.StyleCardName }
            }
        }
    };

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
                item.Click += ( _, _ ) => StartCommand( command );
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
            if ( _rendering.Suppressed || _updatingStyleControls.Suppressed || _inspector.Style.SelectedItem is not NamedStyle style )
                return;
            _inspector.Style.AfterDropDownCloses( () => StartCommand( SelectStyleCommand( style.Id ) ) );
        };
    }

    internal void SelectParagraph( SourceBuffer buffer, int index, bool preserveSelection = false )
    {
        var selection = new ParagraphSelection( buffer.Side, buffer.Path, index, buffer.Revision );
        if ( StyleSelection == selection && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path && !PdfFocused )
        {
            UpdateStyleInspector();
            return;
        }
        StyleSelection = selection;
        ActivateBookSource( buffer.Side, buffer.Path );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( preserveSelection || view.Position?.BlockIndex == index || !Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var target ) || target.Tag is not DocumentLocation location )
            return;
        view.Position = location with
        {
            BlockIndex = index
        };
        view.Selection = new( view.Position, view.Position );
        NavigationChanged( buffer.Side, false );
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
        using ( _updatingStyleControls.Enter() )
        {
            var canApply = CanApplyNamedStyle();
            UpdateCommandAvailability( _styleSelectionCommands );
            foreach ( var control in StyleSelectionControls().Select( entry => entry.Control ).Concat( AlignmentControls ) )
            {
                control.IsEnabled = canApply;
            }

            var choice = _inspector.Style;
            var catalog = CurrentStyleCatalog();
            choice.ItemsSource = catalog;
            choice.SelectedItem = null;
            choice.IsEnabled = false;
            var selection = StyleSelection;
            var buffer = selection is null ? null : Session.FindBuffer( selection.Side, selection.Path );
            if ( selection is null || buffer is null || buffer.Revision != selection.Revision || PdfFocused || State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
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
    }

    private void ClearParagraphInspector()
    {
        _inspector.Selection.Text = UiText.SelectAParagraphInDesignOrPlaceTheCode;
        foreach ( var value in _inspector.Formatting.Values )
        {
            value.Text = InspectorPanel.NoValue;
            ShowValueSource( value, null, false );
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
        _inspector.Style.SelectedItem = catalog.FirstOrDefault( s => s.Id == styleId );
        var selectedCommand = SelectStyleCommand( styleId );
        foreach ( var ( id, control ) in StyleSelectionControls() )
        {
            control.Classes.Set( StudioClasses.Selected, id == selectedCommand );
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
            string.Join( " › ", inspected.Ancestors<IElement>().Reverse().Select( e => e.LocalName ).Append( inspected.LocalName ) ),
            inspected.Id ?? InspectorPanel.NoValue,
            inspected.ClassName );
        _inspector.Css.Text = string.Join( "\n", DesignDocument.Formatting( inspected ).OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => p.Key + ": " + p.Value + ";" ) );
        ShowDomStructure( selection.Side, selection.Path, model, inspected );
        ShowCssCascade( selection.Side, selection.Path, model, inspected );
    }

    private bool CanApplyNamedStyle() => !PdfFocused && StyleSelection is { Side: BookSide.Revision } selection && State.ActiveSide == selection.Side && State.ActivePath == selection.Path && Session.Buffers.Any( b => b.Side == selection.Side && b.Path == selection.Path && b.Revision == selection.Revision && b.Error is null );

    private async Task ApplySelectedStyleAsync( string id )
    {
        if ( StyleSelection is null || PdfFocused )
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
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.ParagraphStyleAppliedReusableCSSUndoAvailable;
    }

    private ImmutableArray<string> _styleManagementCommands = [];
    private ImmutableArray<string> _styleSelectionCommands = [];

    private void RegisterStyleCommands()
    {
        _styleManagementCommands = _commandRouter.RegisterGroup( RegisterStyleManagementCommands );
        _styleSelectionCommands = _commandRouter.RegisterGroup( RegisterStyleSelectionCommands );
    }

    private void RegisterStyleManagementCommands()
    {
        _commandRouter.Register( [ ModifyStyleCommand, NewStyleCommand, DuplicateStyleCommand ],
            id => EditNamedStyleAsync( id, _selectedStyleId ), _ => RevisionUnavailable() );
        _commandRouter.Register( DeleteStyleCommand, () => DeleteNamedStyleAsync( _selectedStyleId ), RevisionUnavailable );
        _commandRouter.Register( StyleUsageCommand, ShowStyleUsageAsync, RevisionUnavailable );
        _commandRouter.Register( "remove-unused-styles", RemoveUnusedStylesAsync, RevisionUnavailable );
        _commandRouter.Register( "find-style-instances", FindStyleInstancesAsync, RevisionUnavailable );
        _commandRouter.Register( StyleInventoryCommand, ShowStyleInventoryAsync, RevisionUnavailable );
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
    }

    private void RegisterStyleSelectionCommands()
    {
        _commandRouter.Register( UpdateStyleCommand, () => UpdateNamedStyleAsync( _selectedStyleId ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.Register( StyleFromSelectionCommand, CreateStyleFromSelectionAsync, () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( UpdateStylePrefix, id => UpdateNamedStyleAsync( id[ UpdateStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
        _commandRouter.RegisterPrefix( SelectStylePrefix, id => ApplySelectedStyleAsync( id[ SelectStylePrefix.Length .. ] ), () => CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst );
    }

    /// <summary>The source a style use is located in: the valid draft of an open document, else the committed source.</summary>
    private string LiveRevisionSource( Book book, string path ) => Session.FindBuffer( BookSide.Revision, path )?.ValidPreview ?? book.GetDocumentSource( path );

    /// <summary>Lists every use of each style and opens the chosen one.</summary>
    private Task ShowStyleUsageAsync() => OpenStyleUseAsync( usage => Dialogs.StyleUsageAsync( this, UiText.RibbonStyleUsage, usage, _selectedStyleId ) );

    /// <summary>Lists the elements that carry the selected style's class, not elements that merely look alike, and opens the chosen one.</summary>
    private Task FindStyleInstancesAsync() => OpenStyleUseAsync( usage =>
    {
        var selected = usage.FirstOrDefault( entry => entry.Style.Id == _selectedStyleId ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        return Dialogs.StyleUsageAsync( this, UiText.Format( UiText.StyleInstancesTitle, BookStyles.DisplayName( selected.Style ) ), [ selected ], selected.Style.Id );
    } );

    /// <summary>
    /// Lists every class of the book with its rules, uses and effect (#466), read from the live sources, and opens the
    /// rule or use that was chosen. Documents and stylesheets are read with their valid drafts (#599). A place is only
    /// opened in the source it was found in: a resource that changed meanwhile, or one with an invalid draft, is not
    /// navigated.
    /// </summary>
    private async Task ShowStyleInventoryAsync()
    {
        var session = Session;
        var book = session.Project.After!;
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );

        var selected = BookStyles.Catalog( book ).FirstOrDefault( style => style.Id == _selectedStyleId )?.ClassName;
        var choice = await Dialogs.StyleInventoryAsync( this, new( StyleInventory.Read( book, Source ), name => StyleInventory.Effect( book, name, Source ), selected ) );
        if ( choice is null )
            return;
        // A place holds for the source it was read from: the resource must still read the same, and an invalid draft,
        // whose text is not the one that was read, is not navigated.
        var current = !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( book, session.Project.After ) && book.Resources.ContainsKey( choice.Resource )
            && session.FindBuffer( BookSide.Revision, choice.Resource ) is not { Error: not null } && Live( choice.Resource ) == Source( choice.Resource );
        if ( !current )
        {
            GlobalStatus.Text = UiText.StyleUsageContextChanged;
            return;
        }

        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, choice.Resource )
        {
            SourceOffset = choice.SourceOffset,
            BlockIndex = choice.BlockIndex
        } );
        GlobalStatus.Text = UiText.Format( UiText.StyleInventoryOpened, choice.Resource );
        return;

        string Live( string path ) => book.FindDocument( path ) is not null ? LiveRevisionSource( book, path ) : session.FindBuffer( BookSide.Revision, path )?.ValidPreview ?? book.GetResourceSource( path );

        string Source( string path ) => sources.TryGetValue( path, out var known ) ? known : sources[ path ] = Live( path );
    }

    /// <summary>
    /// Locates the style uses in the live sources, lets the user choose one and opens it in place, keeping any draft. The
    /// chosen document's source is rechecked after the dialog closes, because a position only holds for the source it
    /// was located in.
    /// </summary>
    private async Task OpenStyleUseAsync( Func<IReadOnlyList<StyleUsageEntry>, Task<StyleUse?>> choose )
    {
        var session = Session;
        var book = session.Project.After!;
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        var usage = StyleUsage.Locate( book, BookStyles.Catalog( book ), path => sources[ path ] = LiveRevisionSource( book, path ) );
        var use = await choose( usage );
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
