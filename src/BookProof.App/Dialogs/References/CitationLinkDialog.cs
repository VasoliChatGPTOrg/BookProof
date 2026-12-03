namespace BookProof.App.Dialogs.References;

/// <summary>
/// Chooses the project records that selected printed or OCR citation text refers to, with an optional shared locator. The text itself is
/// shown read-only; nothing is matched automatically, so similar editions stay a reader's explicit choice.
/// </summary>
internal sealed class CitationLinkDialog : StudioDialog
{
    internal CitationLinkDialog( CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
    {
        Title = UiText.RibbonLinkExistingCitation;
        Classes.Add( "studio-presentation-dialog" );
        var rows = records.Select( record => new ViewChoice<BibliographicItem>( record, Describe( record ) ) ).ToArray();
        var filter = TextField( "CitationLinkFilter", "", UiText.CitationLinkFilter );
        var list = Register( "CitationLinkRecords", new ListBox
        {
            SelectionMode = SelectionMode.Multiple,
            ItemsSource = rows,
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, UiText.CitationLinkRecords );
        DialogOption<string?>[] locators = [ new( null, UiText.CitationLocatorNone ), .. CitationLinks.LocatorTypes.Select( type => new DialogOption<string?>( type, LocatorLabel( type ) ) ) ];
        var locatorType = ChoiceField( "CitationLinkLocatorType", locators, null, UiText.CitationLocatorType );
        var locatorValue = TextField( "CitationLinkLocatorValue", "", UiText.CitationLocatorValue );
        var link = Register( "CitationLinkApply", PrimaryButton( UiText.LinkCitation, Result ) );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.CitationLinkSelectedText, target.Text, target.Path ) ) ],
            link,
            FormFields( filter, list, locatorType, locatorValue ) );

        filter.TextChanged += ( _, _ ) =>
        {
            var selected = list.SelectedItems?.OfType<ViewChoice<BibliographicItem>>().ToArray() ?? [];
            var query = filter.Text?.Trim() ?? "";
            list.ItemsSource = rows.Where( row => row.Caption.Contains( query, StringComparison.CurrentCultureIgnoreCase ) || selected.Contains( row ) ).ToArray();
            foreach ( var row in selected )
            {
                list.SelectedItems?.Add( row );
            }
        };
        list.SelectionChanged += ( _, _ ) => Update();
        locatorType.SelectionChanged += ( _, _ ) => Update();
        locatorValue.TextChanged += ( _, _ ) => Update();
        Update();

        string? Locator() => ( locatorType.SelectedItem as DialogOption<string?> )?.Value;

        void Update() => link.IsEnabled = list.SelectedItems?.Count > 0 && ( Locator() is null || !string.IsNullOrWhiteSpace( locatorValue.Text ) );

        CitationItem[]? Result()
        {
            var type = Locator();
            var value = type is null ? null : locatorValue.Text?.Trim();
            return list.SelectedItems?.OfType<ViewChoice<BibliographicItem>>()
                .Select( row => new CitationItem( row.Value.Key, type, value ) )
                .ToArray();
        }
    }

    /// <summary>Creators, date, title and edition, so editions of one work can be told apart.</summary>
    private static string Describe( BibliographicItem record )
    {
        var metadata = record.Metadata;
        var creators = string.Join( "; ",
            metadata.Creators.Select( creator => creator.Literal ?? string.Join( ", ", new[] { creator.Family, creator.Given }.Where( part => !string.IsNullOrWhiteSpace( part ) ) ) ) );
        string?[] parts = [ creators, metadata.Date, metadata.Title ?? record.Key.Item, metadata.Edition is null ? null : UiText.Format( UiText.CitationRecordEdition, metadata.Edition ) ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }

    private static string LocatorLabel( string type ) => type switch
    {
        "page" => UiText.CitationLocatorPage,
        "chapter" => UiText.CitationLocatorChapter,
        "section" => UiText.CitationLocatorSection,
        "paragraph" => UiText.CitationLocatorParagraph,
        _ => UiText.CitationLocatorVolume
    };
}
