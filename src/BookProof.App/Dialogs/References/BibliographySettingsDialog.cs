using Vipl.BookProof.Core.Localization;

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
        _heading = TextField( "BibliographySettingsHeading", saved.Heading, UiText.BibliographyHeading );
        DialogOption<int>[] levels =
        [
            .. Enumerable.Range( BibliographySettings.MinimumHeadingLevel, BibliographySettings.MaximumHeadingLevel )
                .Select( level => new DialogOption<int>( level, UiText.Format( UiText.BibliographyHeadingLevelOption, level ) ) )
        ];
        _level = ChoiceField( "BibliographySettingsLevel", levels, saved.HeadingLevel, UiText.BibliographyHeadingLevel );
        DialogOption<BibliographyPlacement>[] placements =
        [
            new( BibliographyPlacement.Caret, UiText.BibliographyPlacementCaret ),
            new( BibliographyPlacement.EndOfBook, UiText.BibliographyPlacementEndOfBook ),
            new( BibliographyPlacement.OwnDocument, UiText.BibliographyPlacementOwnDocument )
        ];
        _placement = ChoiceField( "BibliographySettingsPlacement", placements, saved.Placement, UiText.BibliographyPlacement );
        var rows = records.Select( item => new ViewChoice<BibliographicKey>( item.Key, CitationRecordText.Describe( item ) ) ).ToArray();
        _additionalItems = Register( "BibliographySettingsAdditionalItems", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
            ItemsSource = rows,
            MaxHeight = StudioLayout.Number( "CitationStyleDialog.ListHeight" ),
            IsVisible = rows.Length > 0
        }, UiText.BibliographyAdditionalItems );
        var included = saved.AdditionalItems.ToHashSet();
        foreach ( var row in rows.Where( row => included.Contains( row.Value ) ) )
        {
            _additionalItems.SelectedItems?.Add( row );
        }
        Register( "BibliographySettingsPreview", _preview );
        _use = Register( "BibliographySettingsUse", PrimaryButton( UiText.BibliographySettingsUse, Settings ) );

        var headingLabel = new TextBlock
        {
            Text = UiText.BibliographyHeading
        };
        var fields = FormFields( headingLabel,
            _heading,
            Pair( UiText.BibliographyHeadingLevel, _level, UiText.BibliographyPlacement, _placement ),
            Register( "BibliographySettingsFormat", WrappedText( StyleText( style, styleProblem ) ) ),
            DialogTitle( UiText.BibliographySettingsPreview ),
            _preview,
            new TextBlock
            {
                Text = UiText.BibliographyAdditionalItems,
                IsVisible = _additionalItems.IsVisible
            },
            _additionalItems );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.BibliographySettingsIntro ) ], _use, fields );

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
        if ( Heading.Length is 0 or > BibliographyGeneration.MaximumHeadingLength )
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
        var text = UiText.Format( UiText.BibliographySettingsCitationFormat, CitationStyleDialog.FormatName( style.Style.CitationFormat ),
            style.Style.IsNoteStyle ? UiText.BibliographySettingsNoteStyle : UiText.BibliographySettingsInTextStyle, style.Title );
        return style.Style.HasBibliography ? text : text + Environment.NewLine + UiText.Format( UiText.BibliographySettingsNoBibliography, style.Title );
    }

    /// <summary>Shows the heading markup the settings write and where Insert bibliography places it; Use needs a valid heading.</summary>
    private void Changed()
    {
        var valid = Heading.Length is > 0 and <= BibliographyGeneration.MaximumHeadingLength;
        _use.IsEnabled = valid;
        if ( !valid )
        {
            _preview.Text = ErrorText.Format( ErrorText.BibliographyHeadingInvalid, BibliographyGeneration.MaximumHeadingLength );
            return;
        }

        var tag = BibliographySettings.TagFor( Level );
        var placement = ( _placement.SelectedItem as DialogOption<BibliographyPlacement> )?.Label ?? "";
        _preview.Text = $"<{tag}>{Heading}</{tag}>" + Environment.NewLine + UiText.Format( UiText.BibliographySettingsPreviewPlacement, placement );
    }
}
