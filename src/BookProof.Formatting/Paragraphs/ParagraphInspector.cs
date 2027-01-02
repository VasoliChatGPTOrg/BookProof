using AngleSharp.Dom;
using Avalonia.Automation;
using Vipl.BookProof.SourceEditing.Localization;

namespace Vipl.BookProof.Formatting;

public interface IParagraphInspectorHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }
    IParagraphFields Fields { get; }
    bool Rendering { get; }
    bool PdfFocused { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }
    IEnumerable<Control> AlignmentControls { get; }
    string FormattingHelp { get; }

    void ActivateBookSource( BookSide side, string path );

    void NavigationChanged( BookSide side );

    void StartCommand( string id );

    void UpdateSelectionCommands();

    void ShowParagraphIdentity( IElement paragraph, IElement inspected, bool editable );

    void ShowStructure( BookSide side, string path, DesignDocument model, IElement inspected );

    void ShowCharacters( IReadOnlyDictionary<string, string>? characters, Book? book, string? family, string? size );

    void ClearSelection();

    Task OpenCssRuleAsync( DocumentLocation location );

    Task RefreshAsync( bool structureChanged );

    void Report( string status );
}

/// <summary>Resolves Code and Design selections against the same paragraph, named style and CSS cascade.</summary>
public sealed class ParagraphInspector( IParagraphInspectorHost host )
{
    private readonly SuppressionScope _updatingStyleControls = new();
    private ( BookRevision Book, IReadOnlyList<NamedStyle> Styles )? _styleCatalog;

    private ShownContent Cascade => field ??= new( host.Fields.Cascade );

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>The paragraph that the style and paragraph commands act on.</summary>
    public ParagraphSelection? StyleSelection { get; set; }

    /// <summary>The style that a command without a style of its own acts on.</summary>
    public string SelectedStyleId { get; set; } = BookStyles.BodyId;

    private static string SelectStyleCommand( string styleId ) => StyleCommands.SelectPrefix + styleId;

    /// <summary>The styles of the committed book. They are read from all its documents, so they are kept until one of these changes (#63).</summary>
    public IReadOnlyList<NamedStyle> CurrentStyleCatalog()
    {
        if ( Session.Project.After is not { } book )
        {
            _styleCatalog = null;
            return BookStyles.Defaults;
        }

        if ( _styleCatalog is not { } known || !known.Book.MatchesCurrent( book ) )
        {
            _styleCatalog = known = ( BookRevision.Capture( book ), BookStyles.Catalog( book ) );
        }

        return known.Styles;
    }

    private IEnumerable<( string Id, Control Control )> StyleSelectionControls() => host.Commands
        .Where( pair => pair.Key.StartsWith( StyleCommands.SelectPrefix, StringComparison.Ordinal ) )
        .SelectMany( pair => pair.Value.Select( control => ( pair.Key, control ) ) );

    public void Attach()
    {
        host.Fields.Style.SelectionChanged += ( _, _ ) =>
        {
            if ( host.Rendering || _updatingStyleControls.Suppressed || host.Fields.Style.SelectedItem is not NamedStyle style )
                return;
            host.Fields.Style.AfterDropDownCloses( () => host.StartCommand( SelectStyleCommand( style.Id ) ) );
        };
    }

    public void SelectParagraph( SourceBuffer buffer, int index, bool preserveSelection = false )
    {
        var selection = new ParagraphSelection( buffer.Side, buffer.Path, index, buffer.Revision );
        if ( StyleSelection == selection && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path && !host.PdfFocused )
        {
            Refresh();
            return;
        }
        StyleSelection = selection;
        host.ActivateBookSource( buffer.Side, buffer.Path );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        if ( preserveSelection || view.Position?.BlockIndex == index || !host.Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var target ) || target.Tag is not DocumentLocation location )
            return;
        view.Position = location with
        {
            BlockIndex = index
        };
        view.Selection = new( view.Position, view.Position );
        host.NavigationChanged( buffer.Side );
    }

    public void SelectCodeParagraph( SourceBuffer buffer, int offset )
    {
        if ( Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null
            || buffer.Error is not null )
        {
            StyleSelection = null;
            Refresh();
            return;
        }
        var model = host.Linked.SourceLocationModel( buffer );
        var selection = State.ViewInUse( buffer.Side, buffer.Path ).Selection;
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
            Refresh();
        }
    }

    public void Refresh()
    {
        using ( _updatingStyleControls.Enter() )
        {
            var canApply = CanApplyNamedStyle();
            host.UpdateSelectionCommands();
            foreach ( var control in StyleSelectionControls().Select( entry => entry.Control ).Concat( host.AlignmentControls ) )
            {
                control.IsEnabled = canApply;
            }

            var choice = host.Fields.Style;
            var catalog = CurrentStyleCatalog();
            choice.ItemsSource = catalog;
            choice.SelectedItem = null;
            choice.IsEnabled = false;
            var selection = StyleSelection;
            var buffer = selection is null ? null : Session.FindBuffer( selection.Side, selection.Path );
            if ( selection is null || buffer is null || buffer.Revision != selection.Revision || host.PdfFocused || State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
            {
                ClearParagraphInspector();
                return;
            }
            var model = host.Linked.SourceLocationModel( buffer );
            if ( selection.Index >= model.Blocks.Count )
                return;
            var element = model.Blocks[ selection.Index ];
            var inspected = InspectedElement( model, selection, element );
            var style = catalog.FirstOrDefault( s => element.ClassList.Contains( s.ClassName ) );
            SelectParagraphStyle( catalog, style?.Id ?? BookStyles.DefaultIdFor( element.LocalName ) );
            choice.IsEnabled = selection.Side == BookSide.Revision && buffer.Error is null;
            ShowParagraphDetails( model, selection, element, inspected, style is not null );
            host.ShowParagraphIdentity( element, inspected, choice.IsEnabled );
        }
    }

    private void ClearParagraphInspector()
    {
        host.Fields.Selection.Text = FormattingText.SelectAParagraphInDesignOrPlaceTheCode;
        foreach ( var value in host.Fields.Formatting.Values )
        {
            value.Text = NoValue;
            ShowValueSources( value, [], false );
        }
        host.Fields.Tag.Text = NoValue;
        host.ClearSelection();

        host.Fields.ParagraphStructure.Text = FormattingText.NoParagraphSelected;
        host.Fields.Css.Text = "";
        Cascade.Forget();
        host.Fields.Cascade.Children.Clear();
    }

    /// <summary>The element at the selection's source position when it lies inside the paragraph; otherwise the paragraph.</summary>
    private IElement InspectedElement( DesignDocument model, ParagraphSelection selection, IElement element )
    {
        var view = State.ViewInUse( selection.Side, selection.Path );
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
        SelectedStyleId = styleId;
        host.Fields.Style.SelectedItem = catalog.FirstOrDefault( s => s.Id == styleId );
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
        var side = selection.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision;
        host.Fields.Selection.Text = paragraphCount > 1 ? ControlsText.Format( FormattingText.SelectedParagraphsSummary, side, paragraphCount ) : ControlsText.Format( FormattingText.SelectedParagraphSummary,
            side,
            selection.Index + 1,
            named ? "" : FormattingText.NoNamedClassSuffix,
            inspected != element ? ControlsText.Format( FormattingText.InspectedElementSuffix, inspected.LocalName ) : "" );
        host.Fields.Tag.Text = element.LocalName;
        host.Fields.ParagraphStructure.Text = ControlsText.Format( FormattingText.IDClass,
            string.Join( " › ", inspected.Ancestors<IElement>().Reverse().Select( e => e.LocalName ).Append( inspected.LocalName ) ),
            inspected.Id ?? NoValue,
            inspected.ClassName );
        host.Fields.Css.Text = string.Join( "\n", DesignDocument.Formatting( inspected ).OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => p.Key + ": " + p.Value + ";" ) );
        host.ShowStructure( selection.Side, selection.Path, model, inspected );
        Cascade.Show( () => ShowCssCascade( selection.Side, selection.Path, model, inspected ) );
    }

    public bool CanApplyNamedStyle() => !host.PdfFocused && StyleSelection is { Side: BookSide.Revision } selection && State.ActiveSide == selection.Side && State.ActivePath == selection.Path && Session.Buffers.Any( b => b.Side == selection.Side && b.Path == selection.Path && b.Revision == selection.Revision && b.Error is null );

    public async Task ApplySelectedStyleAsync( string id )
    {
        if ( StyleSelection is not { } selection || host.PdfFocused )
        {
            throw new BookOperationRefusedException( SourceEditingText.SelectARevisionParagraphInDesignOrCodeFirst );
        }

        if ( State.ActiveSide != selection.Side || State.ActivePath != selection.Path )
        {
            throw new BookOperationRefusedException( FormattingText.SelectAParagraphInTheActiveSourceFirst );
        }

        await Session.ApplyStyleAsync( selection, id );
        SelectedStyleId = id;
        StyleSelection = selection with
        {
            Revision = Session.Open( selection.Side, selection.Path ).Revision
        };
        await host.RefreshAsync( true );
        host.Report( FormattingText.ParagraphStyleAppliedReusableCSSUndoAvailable );
    }

    private int UpdateParagraphFormatting( DesignDocument model, ParagraphSelection selection, IElement inspected )
    {
        var indices = model.SelectedBlockIndices( State.ViewInUse( selection.Side, selection.Path ).Selection, selection.Index );
        var formatting = ParagraphFormatting.ReadBlocks( model, indices );
        var cascade = formatting.Count == 1 ? CssInspection.Inspect( model, inspected, selection.Path ) : [];
        var characters = formatting.Count == 1 ? WithAuthoredFontSize( inspected, cascade ) : null;
        host.ShowCharacters( characters, Session.BookFor( selection.Side ), Shown( CssProperties.FontFamily ), Shown( CssProperties.FontSize ) );
        var sources = host.Fields.Formatting.Keys.ToDictionary( property => property, _ => new HashSet<ValueSource>(), StringComparer.Ordinal );
        switch ( formatting.Count )
        {
            case > 1:
                foreach ( var row in CssInspection.InspectSelection( model, indices.Select( index => model.Blocks[ index ] ), selection.Path ) )
                {
                    Collect( row );
                }

                break;
            case 1:
                Collect( cascade );
                break;
        }

        foreach ( var ( property, control ) in host.Fields.Formatting )
        {
            var value = formatting.Values[ property ];
            control.Text = formatting.Count == 0 ? NoValue : value.Mixed ? FormattingText.MixedFormattingValues : value.Value ?? ControlsText.Inherited;
            ShowValueSources( control, sources[ property ], value.Mixed );
        }
        return formatting.Count;

        void Collect( ImmutableArray<CssPropertyInspection> row )
        {
            foreach ( var ( property, origins ) in sources )
            {
                origins.Add( SourceOf( row.FirstOrDefault( entry => entry.Property == property ) ) );
            }
        }

        string? Shown( string property ) => characters is not null ? characters.GetValueOrDefault( property ) : formatting.Count > 1 && formatting.Values[ property ] is { Mixed: false } value ? value.Value : null;
    }

    private readonly record struct ValueSource( bool Inherited, bool Local, string Help );

    private ValueSource SourceOf( CssPropertyInspection? property )
    {
        var applied = property?.Declarations.FirstOrDefault( declaration => declaration.Applied );
        var inherited = property?.InheritedFrom is not null;
        var local = !inherited && applied?.Selector == MarkupAttributes.Style;
        var help = property switch
        {
            { InheritedFrom: { } ancestor } => ControlsText.Format( FormattingText.PropertySourceInherited, ancestor, property.Specified ),
            _ when local => ControlsText.Format( FormattingText.PropertySourceLocal, applied!.Value ),
            _ when applied is not null => ControlsText.Format( FormattingText.PropertySourceRule, applied.Selector, applied.Origin, applied.Line, applied.Value ),
            _ => host.FormattingHelp
        };
        return new( inherited, local, help );
    }

    /// <summary>
    /// Marks where a shown value comes from and says so in its tip: an ancestor it is inherited from, the rule that
    /// declares it, or the element's own style attribute, which is a local override of its styles.
    /// </summary>
    private void ShowValueSources( TextBlock control, HashSet<ValueSource> sources, bool mixed )
    {
        control.Classes.Set( StudioClasses.PropertyInherited, sources.Count > 0 && sources.All( source => source.Inherited ) );
        control.Classes.Set( StudioClasses.PropertyLocal, sources.Count > 0 && sources.All( source => source.Local ) );
        control.Classes.Set( StudioClasses.PropertyMixed, mixed || sources.Count > 1 );
        Explain( control, sources.Count == 0 ? host.FormattingHelp : string.Join( "\n", sources.Select( source => source.Help ) ) );
    }

    /// <summary>
    /// The inspected element's formatting with its font size as authored. A size the element declares itself keeps its
    /// unit, so the size choice shows 1.1em instead of the pixels it computes to and a step continues on that unit's
    /// ladder; an inherited size stays computed.
    /// </summary>
    private static IReadOnlyDictionary<string, string> WithAuthoredFontSize( IElement inspected, ImmutableArray<CssPropertyInspection> cascade )
    {
        var computed = DesignDocument.Formatting( inspected );
        var size = cascade.FirstOrDefault( property => property.Property == CssProperties.FontSize );
        if ( size is not { InheritedFrom: null, Specified: { Length: > 0 } authored } )
            return computed;
        return new Dictionary<string, string>( computed, StringComparer.Ordinal )
        {
            [ CssProperties.FontSize ] = authored
        };
    }

    /// <summary>
    /// Lists each property of the inspected element with its computed value, the value the cascade specifies and its
    /// rule, the ancestor an inherited value comes from, and the declarations it overrides. A rule's location opens
    /// that rule in its stylesheet or document.
    /// </summary>
    private void ShowCssCascade( BookSide side, string path, DesignDocument model, IElement inspected )
    {
        host.Fields.Cascade.Children.Clear();
        foreach ( var property in CssInspection.Inspect( model, inspected, path ) )
        {
            var row = new StackPanel
            {
                Classes = { StudioClasses.CssProperty },
                Children =
                {
                    Text( ControlsText.Format( FormattingText.CssPropertyComputed, property.Property, property.Computed ), StudioClasses.Strong ),
                    Text( property.InheritedFrom is { } ancestor
                        ? ControlsText.Format( FormattingText.CssPropertyInherited, property.Specified, ancestor )
                        : ControlsText.Format( FormattingText.CssPropertySpecified, property.Specified ), StudioClasses.Muted )
                }
            };
            foreach ( var declaration in property.Declarations )
            {
                row.Children.Add( CssDeclarationLink( side, declaration ) );
            }

            AutomationProperties.SetName( row, ControlsText.Format( FormattingText.CssPropertyAccessibleName, property.Property, property.Computed, property.Specified, property.InheritedFrom ?? "" ) );
            host.Fields.Cascade.Children.Add( row );
        }
    }

    /// <summary>A declaration's selector and value with its location; choosing it opens the rule.</summary>
    private Button CssDeclarationLink( BookSide side, CssDeclaration declaration )
    {
        var text = ControlsText.Format( declaration.Applied ? FormattingText.CssDeclarationApplied : FormattingText.CssDeclarationOverridden,
            declaration.Selector,
            declaration.Property + ": " + declaration.Value + ( declaration.Important ? " !important" : "" ),
            declaration.Origin,
            declaration.Line );
        var link = new Button
        {
            Content = WrappedText( text ),
            Classes = { StudioClasses.CssSource }
        };
        Describe( link, ControlsText.Format( FormattingText.OpenCssRule, text ) );
        link.Click += ( _, _ ) => _ = host.OpenCssRuleAsync( new DocumentLocation( side, declaration.Origin )
        {
            SourceOffset = declaration.Offset
        } );
        return link;
    }
}
