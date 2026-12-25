using System.Collections.Immutable;
using Avalonia.Automation;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>
/// Lists the interface languages that this edition has text for, found by their own or their English name (#521). An alias
/// appears with its target and says that it is no translation. A language whose script this device cannot draw stays
/// visible but cannot be chosen, because its interface would be empty boxes that also hide the way back.
/// </summary>
public sealed class InterfaceLanguageDialog : DialogView
{
    /// <summary>One row: the choice it makes, the names a search finds it by, and what it shows.</summary>
    private sealed record Row( InterfaceLanguage Language, string Name, string Detail, Func<string, bool> Matches, InterfaceScript Script, bool Drawable, bool Alias = false );

    private readonly ImmutableArray<Row> _rows;
    private readonly ListBox _list;
    private readonly TextBlock _note;
    private readonly Button _choose;

    public InterfaceLanguageDialog( InterfaceLanguageRequest request )
    {
        CanResize = true;
        Title = ShellText.InterfaceLanguageTitle;
        Classes.Add( StudioClasses.InterfaceLanguageDialog );
        _rows = [ .. Rows( request ) ];
        _list = Forms.Register( "InterfaceLanguages", new ListBox(), Title );
        _note = Forms.Register( "InterfaceLanguageNote", WrappedText( ShellText.InterfaceLanguageScope ) );
        var search = Forms.TextField( "InterfaceLanguageSearch", "", ShellText.SearchInterfaceLanguages );
        search.PlaceholderText = ShellText.SearchInterfaceLanguages;
        _choose = Forms.Register( "InterfaceLanguageApply", Forms.PrimaryButton( ControlsText.Apply, () => Selected ) );
        _list.SelectionChanged += ( _, _ ) => _choose.IsEnabled = Selected is not null;
        _list.DoubleTapped += ( _, _ ) =>
        {
            if ( Selected is { } language )
            {
                Close( language );
            }
        };
        search.TextChanged += ( _, _ ) => Show( search.Text ?? "", Selected ?? request.Current );
        Show( "", request.Current );
        Opened += ( _, _ ) =>
        {
            search.Focus();
            if ( _list.SelectedItem is { } current )
            {
                _list.ScrollIntoView( current );
            }
        };
        Content = Forms.PreviewForm( [ DialogTitle( Title ), _note, search ], _choose, _list );
    }

    private InterfaceLanguage? Selected => ( ( _list.SelectedItem as ListBoxItem )?.Tag as Row )?.Language;

    /// <summary>System first, then the languages and aliases in the order of their own names.</summary>
    private static IEnumerable<Row> Rows( InterfaceLanguageRequest request )
    {
        yield return new( InterfaceLanguage.System,
            ControlsText.Format( ShellText.SystemInterfaceLanguageChoice, request.System.Name ),
            request.System.EnglishName,
            search => ShellText.System.Contains( search.Trim(), StringComparison.CurrentCultureIgnoreCase ) || request.System.Matches( search ),
            request.System.Script,
            true );
        var languages = request.Available.Select( locale => RowOf( locale, locale.Name, locale.EnglishName, locale.Matches ) );
        var aliases = InterfaceLocales.Aliases.Where( alias => request.Available.Contains( alias.Target ) )
            .Select( alias => RowOf( alias.Target, alias.Name, ControlsText.Format( ShellText.InterfaceLanguageAliasNote, alias.EnglishName, alias.Target.Name ), alias.Matches ) with
            {
                Alias = true
            } );
        foreach ( var row in languages.Concat( aliases ).OrderBy( row => row.Name, StringComparer.InvariantCultureIgnoreCase ) )
        {
            yield return row;
        }
    }

    private static Row RowOf( InterfaceLocale locale, string name, string detail, Func<string, bool> matches )
    {
        var drawable = InterfaceFonts.CanDraw( locale );
        return new( new( locale ), name, drawable ? detail : ControlsText.Format( ShellText.InterfaceLanguageFontNote, detail ), matches, locale.Script, drawable );
    }

    private void Show( string search, InterfaceLanguage selected )
    {
        _list.Items.Clear();
        foreach ( var row in _rows.Where( row => row.Matches( search ) ) )
        {
            _list.Items.Add( new ListBoxItem
            {
                Tag = row,
                IsEnabled = row.Drawable,
                [ AutomationProperties.NameProperty ] = row.Name + ", " + row.Detail,
                Content = new StackPanel
                {
                    Classes = { StudioClasses.InterfaceLanguageRow },
                    Children =
                    {
                        new TextBlock
                        {
                            Text = row.Name,
                            FontFamily = InterfaceFonts.NameFamily( row.Script )
                        },
                        new TextBlock
                        {
                            Text = row.Detail,
                            TextWrapping = TextWrapping.Wrap,
                            Classes = { StudioClasses.Muted }
                        }
                    }
                }
            } );
        }
        var rows = _list.Items.OfType<ListBoxItem>().Where( item => item.IsEnabled ).ToArray();
        // An alias makes the same choice as its target, whose own row shows what is in force.
        _list.SelectedItem = rows.Where( item => ( ( Row ) item.Tag! ).Language == selected ).OrderBy( item => ( ( Row ) item.Tag! ).Alias ).FirstOrDefault() ?? rows.FirstOrDefault();
        _choose.IsEnabled = Selected is not null;
        _note.Text = _list.Items.Count > 0 ? ShellText.InterfaceLanguageScope : ShellText.InterfaceLanguageNoMatch;
    }
}
