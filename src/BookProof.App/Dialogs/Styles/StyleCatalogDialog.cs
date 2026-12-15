using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>The book's styles a style dialog chooses from, and the style selected in the window.</summary>
internal sealed record StyleCatalogRequest( IReadOnlyList<NamedStyle> Styles, string? SelectedStyleId );

/// <summary>Shared choices and preview wording of the dialogs that move style references.</summary>
internal abstract class StyleCatalogDialog : StudioDialog
{
    protected static DialogOption<NamedStyle>[] StyleOptions( StyleCatalogRequest request ) =>
        [ .. request.Styles.Select( style => new DialogOption<NamedStyle>( style, BookStyles.DisplayName( style ) ) ) ];

    /// <summary>The preview line: the drafts that block the change, or the change's summary.</summary>
    protected static string PreviewStatus( ImmutableArray<string> draftConflicts, string summary ) => draftConflicts.IsEmpty
        ? summary
        : ErrorText.Format( ErrorText.StyleReplacementBlockedByDrafts, string.Join( ", ", draftConflicts ) );

    /// <summary>One check box per style, named by style ID, that enables <paramref name="action"/> while any box is checked.</summary>
    protected CheckBox[] StyleCheckList( IEnumerable<NamedStyle> styles, Func<NamedStyle, bool> initiallyChecked, string namePrefix, Button action )
    {
        CheckBox[] boxes = [ .. styles.Select( style => Register( namePrefix + style.Id,
            new CheckBox
        {
            Content = UiText.Format( FormattingText.UnusedStyleRow, BookStyles.DisplayName( style ), style.Selector ),
            IsChecked = initiallyChecked( style ),
            Tag = style.Id
        } ) ) ];
        foreach ( var box in boxes )
        {
            box.IsCheckedChanged += ( _, _ ) => Update();
        }

        Update();
        return boxes;
        void Update() => action.IsEnabled = boxes.Any( box => box.IsChecked == true );
    }

    protected static ImmutableArray<string> CheckedStyles( IEnumerable<CheckBox> boxes ) => [ .. boxes.Where( box => box.IsChecked == true ).Select( box => ( string ) box.Tag! ) ];

    protected static StackPanel StyleCheckFields( IEnumerable<CheckBox> boxes )
    {
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        fields.Children.AddRange( boxes );
        return fields;
    }
}
