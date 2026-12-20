using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Edits project bibliography settings (#392, #393), including the heading, placement, and records to include even when uncited.
/// It previews the heading and placement and returns the settings only after confirmation.
/// </summary>
public sealed class BibliographySettingsDialog : DialogView
{
    private readonly TextBox _heading;
    private readonly ComboBox _level;
    private readonly ComboBox _placement;
    private readonly ListBox _additionalItems;
    private readonly TextBlock _preview = WrappedText( "" );
    private readonly Button _use;

    public BibliographySettingsDialog( string title, BibliographySettings saved, CitationStyleOption? style, string? styleProblem, ImmutableArray<BibliographicItem> records )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        _heading = Forms.TextField( "BibliographySettingsHeading", saved.Heading, ReferenceUiText.BibliographyHeading );
        DialogOption<int>[] levels =
        [
            .. Enumerable.Range( BibliographySettings.MinimumHeadingLevel, BibliographySettings.MaximumHeadingLevel )
                .Select( level => new DialogOption<int>( level, ReferenceUiText.Format( ReferenceUiText.BibliographyHeadingLevelOption, level ) ) )
        ];
        _level = Forms.ChoiceField( "BibliographySettingsLevel", levels, saved.HeadingLevel, ReferenceUiText.BibliographyHeadingLevel );
        DialogOption<BibliographyPlacement>[] placements =
        [
            new( BibliographyPlacement.Caret, ReferenceUiText.BibliographyPlacementCaret ),
            new( BibliographyPlacement.EndOfBook, ReferenceUiText.BibliographyPlacementEndOfBook ),
            new( BibliographyPlacement.OwnDocument, ReferenceUiText.BibliographyPlacementOwnDocument )
        ];
        _placement = Forms.ChoiceField( "BibliographySettingsPlacement", placements, saved.Placement, ReferenceUiText.BibliographyPlacement );
        var rows = records.Select( item => new ViewChoice<BibliographicKey>( item.Key, CitationRecordText.Describe( item ) ) ).ToArray();
        _additionalItems = Forms.Register( "BibliographySettingsAdditionalItems", new ListBox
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
        Forms.Register( "BibliographySettingsPreview", _preview );
        _use = Forms.Register( "BibliographySettingsUse", Forms.PrimaryButton( ReferenceUiText.BibliographySettingsUse, Settings ) );

        var headingLabel = new TextBlock
        {
            Text = ReferenceUiText.BibliographyHeading
        };
        var fields = FormFields( headingLabel,
            _heading,
            Pair( ReferenceUiText.BibliographyHeadingLevel, _level, ReferenceUiText.BibliographyPlacement, _placement ),
            Forms.Register( "BibliographySettingsFormat", WrappedText( CitationStyleText.Bibliography( style, styleProblem ) ) ),
            DialogTitle( ReferenceUiText.BibliographySettingsPreview ),
            _preview,
            new TextBlock
            {
                Text = ReferenceUiText.BibliographyAdditionalItems,
                IsVisible = _additionalItems.IsVisible
            },
            _additionalItems );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.BibliographySettingsIntro ) ], _use, fields );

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
        _preview.Text = $"<{tag}>{Heading}</{tag}>" + Environment.NewLine + ReferenceUiText.Format( ReferenceUiText.BibliographySettingsPreviewPlacement, placement );
    }
}
