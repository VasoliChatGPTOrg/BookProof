namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Edits project bibliography settings (#392, #393), including the heading, placement, and records to include even when uncited.
/// It previews the heading and placement and returns the settings only after confirmation.
/// </summary>
internal sealed class BibliographySettingsDialog : StudioDialog
{
    private readonly TextBox _heading;
    private readonly ComboBox _level;
    private readonly ComboBox _placement;
    private readonly ListBox _additionalItems;
    private readonly TextBlock _preview = WrappedText( "" );
    private readonly Button _use;

    internal BibliographySettingsDialog( BibliographySettings saved, CitationStyleOption? style, string? styleProblem, ImmutableArray<BibliographicItem> records )
    {
        Title = UiText.RibbonBibliographySettings;
        Classes.Add( StudioClasses.PresentationDialog );
        _heading = TextField( "BibliographySettingsHeading", saved.Heading, ReferenceUiText.BibliographyHeading );
        DialogOption<int>[] levels =
        [
            .. Enumerable.Range( BibliographySettings.MinimumHeadingLevel, BibliographySettings.MaximumHeadingLevel )
                .Select( level => new DialogOption<int>( level, UiText.Format( ReferenceUiText.BibliographyHeadingLevelOption, level ) ) )
        ];
        _level = ChoiceField( "BibliographySettingsLevel", levels, saved.HeadingLevel, ReferenceUiText.BibliographyHeadingLevel );
        DialogOption<BibliographyPlacement>[] placements =
        [
            new( BibliographyPlacement.Caret, ReferenceUiText.BibliographyPlacementCaret ),
            new( BibliographyPlacement.EndOfBook, ReferenceUiText.BibliographyPlacementEndOfBook ),
            new( BibliographyPlacement.OwnDocument, ReferenceUiText.BibliographyPlacementOwnDocument )
        ];
        _placement = ChoiceField( "BibliographySettingsPlacement", placements, saved.Placement, ReferenceUiText.BibliographyPlacement );
        var rows = records.Select( item => new ViewChoice<BibliographicKey>( item.Key, CitationRecordText.Describe( item ) ) ).ToArray();
        _additionalItems = Register( "BibliographySettingsAdditionalItems", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
            ItemsSource = rows,
            MaxHeight = StudioLayout.Number( "CitationStyleDialog.ListHeight" ),
            IsVisible = rows.Length > 0
        }, ReferenceUiText.BibliographyAdditionalItems );
        var included = saved.AdditionalItems.ToHashSet();
        foreach ( var row in rows.Where( row => included.Contains( row.Value ) ) )
        {
            _additionalItems.SelectedItems?.Add( row );
        }
        Register( "BibliographySettingsPreview", _preview );
        _use = Register( "BibliographySettingsUse", PrimaryButton( ReferenceUiText.BibliographySettingsUse, Settings ) );

        var headingLabel = new TextBlock
        {
            Text = ReferenceUiText.BibliographyHeading
        };
        var fields = FormFields( headingLabel,
            _heading,
            Pair( ReferenceUiText.BibliographyHeadingLevel, _level, ReferenceUiText.BibliographyPlacement, _placement ),
            Register( "BibliographySettingsFormat", WrappedText( StyleText( style, styleProblem ) ) ),
            DialogTitle( ReferenceUiText.BibliographySettingsPreview ),
            _preview,
            new TextBlock
            {
                Text = ReferenceUiText.BibliographyAdditionalItems,
                IsVisible = _additionalItems.IsVisible
            },
            _additionalItems );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.BibliographySettingsIntro ) ], _use, fields );

        _heading.TextChanged += ( _, _ ) => Changed();
        _level.SelectionChanged += ( _, _ ) => Changed();
        _placement.SelectionChanged += ( _, _ ) => Changed();
        Changed();
    }

    private string Heading => _heading.Text?.Trim() ?? "";

    private int Level => ( _level.SelectedItem as DialogOption<int> )?.Value ?? BibliographySettings.DefaultHeadingLevel;

    private BibliographyPlacement Placement => ( _placement.SelectedItem as DialogOption<BibliographyPlacement> )?.Value ?? BibliographyPlacement.Caret;

    private object? Settings()
    {
        if ( BibliographySettings.HeadingProblem( Heading ) is not null )
            return null;
        var selected = _additionalItems.SelectedItems?.OfType<ViewChoice<BibliographicKey>>().ToHashSet() ?? [];
        return new BibliographySettings( Heading, Level, Placement )
        {
            AdditionalItems = [ .. _additionalItems.Items.OfType<ViewChoice<BibliographicKey>>().Where( selected.Contains ).Select( item => item.Value ) ]
        };
    }

    /// <summary>The citation format the project style defines, and whether it has a bibliography at all; a saved style that cannot be read names its problem.</summary>
    private static string StyleText( CitationStyleOption? style, string? problem )
    {
        if ( style is null )
            return problem ?? "";
        var text = UiText.Format( ReferenceUiText.BibliographySettingsCitationFormat, CitationStyleDialog.FormatName( style.Style.CitationFormat ),
            style.Style.IsNoteStyle ? ReferenceUiText.BibliographySettingsNoteStyle : ReferenceUiText.BibliographySettingsInTextStyle, style.Title );
        return style.Style.HasBibliography ? text : text + Environment.NewLine + UiText.Format( ReferenceUiText.BibliographySettingsNoBibliography, style.Title );
    }

    /// <summary>Shows the heading markup the settings write and where Insert bibliography places it; Use needs a valid heading.</summary>
    private void Changed()
    {
        var problem = BibliographySettings.HeadingProblem( Heading );
        _use.IsEnabled = problem is null;
        if ( problem is not null )
        {
            _preview.Text = problem;
            return;
        }

        var tag = BibliographySettings.TagFor( Level );
        var placement = ( _placement.SelectedItem as DialogOption<BibliographyPlacement> )?.Label ?? "";
        _preview.Text = $"<{tag}>{Heading}</{tag}>" + Environment.NewLine + UiText.Format( ReferenceUiText.BibliographySettingsPreviewPlacement, placement );
    }
}
