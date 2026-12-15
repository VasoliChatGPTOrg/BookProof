using Avalonia.Controls;
using Avalonia.Layout;

namespace Vipl.BookProof.References;

/// <summary>The shared parts of the citation dialogs: the locator term and value fields and the editor of a cluster's cited records.</summary>
public abstract class CitationDialog : DialogView
{
    private readonly DialogOption<string?>[] _locators = [ .. CitationRecordText.Locators().Select( locator => new DialogOption<string?>( locator.Type, locator.Label ) ) ];

    /// <summary>The locator term choice and its value field, named after the dialog that owns them.</summary>
    protected ( ComboBox Type, TextBox Value ) LocatorFields( string owner ) =>
        ( Forms.ChoiceField( owner + "LocatorType", _locators, null, ReferenceUiText.CitationLocatorType ), Forms.TextField( owner + "LocatorValue", "", ReferenceUiText.CitationLocatorValue ) );

    protected static string? LocatorOf( ComboBox type ) => ( type.SelectedItem as DialogOption<string?> )?.Value;

    private void ShowLocator( ComboBox type, string? locator ) => type.SelectedItem = _locators.First( option => option.Value == locator );

    /// <summary>Whether every cited record has either no locator or a locator with a value, and at least one record is cited.</summary>
    protected static bool CompleteCluster( IReadOnlyCollection<CitationItem> items ) =>
        items.Count > 0 && items.All( item => item.LocatorType is null || item.LocatorValue is not null );

    /// <summary>
    /// The cited records of one cluster, edited in place in <paramref name="items"/>: their order, additions from the project library and
    /// removals, and each record's locator, prefix, suffix and suppress-author flag. Its controls are named after <paramref name="owner"/>;
    /// <paramref name="changed"/> runs after every edit.
    /// </summary>
    protected Control[] ClusterEditor( string owner, List<CitationItem> items, IReadOnlyList<BibliographicItem> records, Action changed )
    {
        var names = records.ToDictionary( record => record.Key, CitationRecordText.Describe );
        var cited = Forms.Register( owner + "Items", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, ReferenceUiText.CitationEditItems );
        var library = Forms.Register( owner + "Records",
            new ComboBox
            {
                ItemsSource = records.Select( record => new ViewChoice<BibliographicItem>( record, names[ record.Key ] ) ).ToArray(),
                HorizontalAlignment = HorizontalAlignment.Stretch
            },
            ReferenceUiText.CitationLinkRecords );
        var ( locatorType, locatorValue ) = LocatorFields( owner );
        var prefix = Forms.TextField( owner + "Prefix", "", ReferenceUiText.CitationPrefix );
        var suffix = Forms.TextField( owner + "Suffix", "", ReferenceUiText.CitationSuffix );
        // The free-text fields show what they hold, since the form names them only for assistive technology.
        ( locatorValue.PlaceholderText, prefix.PlaceholderText, suffix.PlaceholderText ) = ( ReferenceUiText.CitationLocatorValue, ReferenceUiText.CitationPrefix, ReferenceUiText.CitationSuffix );
        var suppress = Forms.Register( owner + "SuppressAuthor", new CheckBox
        {
            Content = ReferenceUiText.CitationSuppressAuthor
        } );
        var up = EditorButton( "Up", ReferenceUiText.CitationMoveUp );
        var down = EditorButton( "Down", ReferenceUiText.CitationMoveDown );
        var remove = EditorButton( "Remove", ReferenceUiText.CitationRemoveRecord );
        var add = EditorButton( "Add", ReferenceUiText.CitationAddRecord );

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
        return [ cited, Row( up, down, remove ), Row( library, add ), locatorType, locatorValue, prefix, suffix, suppress ];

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
            if ( library.SelectedItem is not ViewChoice<BibliographicItem> choice || items.Any( item => item.Key == choice.Value.Key ) )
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
            changed();
        }

        Button EditorButton( string name, string label ) => Forms.Register( owner + name, new Button
        {
            Content = label
        }, label );

        string Caption( CitationItem item )
        {
            var name = names.GetValueOrDefault( item.Key ) ?? item.Key.Item;
            return item.LocatorType is null ? name : ReferenceUiText.Format( ControlsText.TwoPartDetail, name, item.LocatorValue );
        }
    }

    private static string? Optional( string? text ) => string.IsNullOrWhiteSpace( text ) ? null : text.Trim();
}
