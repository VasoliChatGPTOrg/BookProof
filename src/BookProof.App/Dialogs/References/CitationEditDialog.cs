namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Edits the records one linked citation cites: their order, additions and removals, and each record's locator, prefix, suffix and
/// suppress-author flag. The citation keeps its identity and anchor; its text in the book is shown read-only.
/// </summary>
internal sealed class CitationEditDialog : CitationDialog
{
    internal CitationEditDialog( CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
    {
        Title = UiText.RibbonEditCitation;
        Classes.Add( "studio-presentation-dialog" );
        List<CitationItem> items = [ .. occurrence.Items ];
        var names = records.ToDictionary( record => record.Key, CitationRecordText.Describe );
        var cited = Register( "CitationEditItems", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, UiText.CitationEditItems );
        var library = Register( "CitationEditRecords",
            new ComboBox
            {
                ItemsSource = records.Select( record => new ViewChoice<BibliographicItem>( record, names[ record.Key ] ) ).ToArray(),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            },
            UiText.CitationLinkRecords );
        var ( locatorType, locatorValue ) = LocatorFields( "CitationEdit" );
        var prefix = TextField( "CitationEditPrefix", "", UiText.CitationPrefix );
        var suffix = TextField( "CitationEditSuffix", "", UiText.CitationSuffix );
        var suppress = Register( "CitationEditSuppressAuthor", new CheckBox
        {
            Content = UiText.CitationSuppressAuthor
        } );
        var save = Register( "CitationEditSave", PrimaryButton( UiText.Save, () => items.ToArray() ) );
        var up = Register( "CitationEditUp", new Button
        {
            Content = UiText.CitationMoveUp
        }, UiText.CitationMoveUp );
        var down = Register( "CitationEditDown", new Button
        {
            Content = UiText.CitationMoveDown
        }, UiText.CitationMoveDown );
        var remove = Register( "CitationEditRemove", new Button
        {
            Content = UiText.CitationRemoveRecord
        }, UiText.CitationRemoveRecord );
        var add = Register( "CitationEditAdd", new Button
        {
            Content = UiText.CitationAddRecord
        }, UiText.CitationAddRecord );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.CitationLinkSelectedText, occurrence.Anchor.Text, occurrence.Anchor.Path ) ) ],
            save,
            FormFields( cited, StudioControls.Row( [ up, down, remove ] ), StudioControls.Row( [ library, add ] ), locatorType, locatorValue, prefix, suffix, suppress ) );

        var showing = false;
        up.Click += ( _, _ ) => Move( - 1 );
        down.Click += ( _, _ ) => Move( 1 );
        remove.Click += ( _, _ ) => Remove();
        add.Click += ( _, _ ) => Add();
        cited.SelectionChanged += ( _, _ ) => ShowSelected();
        locatorType.SelectionChanged += ( _, _ ) => Store();
        foreach ( var field in new[] { locatorValue, prefix, suffix } )
        {
            field.TextChanged += ( _, _ ) => Store();
        }

        suppress.IsCheckedChanged += ( _, _ ) => Store();
        library.SelectionChanged += ( _, _ ) => Update();
        ShowCitedItems( 0 );

        void ShowCitedItems( int selected )
        {
            showing = true;
            cited.ItemsSource = items.Select( item => new ViewChoice<CitationItem>( item, Caption( item ) ) ).ToArray();
            cited.SelectedIndex = Math.Min( selected, items.Count - 1 );
            showing = false;
            ShowSelected();
        }

        void ShowSelected()
        {
            showing = true;
            var item = cited.SelectedIndex >= 0 ? items[ cited.SelectedIndex ] : null;
            ShowLocator( locatorType, item?.LocatorType );
            locatorValue.Text = item?.LocatorValue ?? "";
            prefix.Text = item?.Prefix ?? "";
            suffix.Text = item?.Suffix ?? "";
            suppress.IsChecked = item?.SuppressAuthor == true;
            showing = false;
            Update();
        }

        void Store()
        {
            if ( showing || cited.SelectedIndex < 0 )
                return;
            var type = LocatorOf( locatorType );
            items[ cited.SelectedIndex ] = items[ cited.SelectedIndex ] with
            {
                LocatorType = type,
                LocatorValue = type is null ? null : Optional( locatorValue.Text ),
                Prefix = string.IsNullOrEmpty( prefix.Text ) ? null : prefix.Text,
                Suffix = string.IsNullOrEmpty( suffix.Text ) ? null : suffix.Text,
                SuppressAuthor = suppress.IsChecked == true
            };
            Update();
        }

        void Move( int direction )
        {
            var index = cited.SelectedIndex;
            var target = index + direction;
            if ( index < 0 || target < 0 || target >= items.Count )
                return;
            ( items[ index ], items[ target ] ) = ( items[ target ], items[ index ] );
            ShowCitedItems( target );
        }

        void Remove()
        {
            if ( cited.SelectedIndex < 0 )
                return;
            items.RemoveAt( cited.SelectedIndex );
            ShowCitedItems( cited.SelectedIndex );
        }

        void Add()
        {
            if ( library.SelectedItem is not ViewChoice<BibliographicItem> { } choice || items.Any( item => item.Key == choice.Value.Key ) )
                return;
            items.Add( new( choice.Value.Key ) );
            ShowCitedItems( items.Count - 1 );
        }

        void Update()
        {
            up.IsEnabled = cited.SelectedIndex > 0;
            down.IsEnabled = cited.SelectedIndex >= 0 && cited.SelectedIndex < items.Count - 1;
            remove.IsEnabled = cited.SelectedIndex >= 0;
            add.IsEnabled = library.SelectedItem is ViewChoice<BibliographicItem> choice && items.All( item => item.Key != choice.Value.Key );
            save.IsEnabled = items.Count > 0 && items.All( item => item.LocatorType is null || item.LocatorValue is not null );
        }

        string Caption( CitationItem item )
        {
            var name = names.GetValueOrDefault( item.Key ) ?? item.Key.Item;
            return item.LocatorType is null ? name : UiText.Format( UiText.TwoPartDetail, name, item.LocatorValue );
        }
    }

    private static string? Optional( string? text ) => string.IsNullOrWhiteSpace( text ) ? null : text.Trim();
}
