namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed record ProofingDictionariesEdit( ProofingTerm[] Project, ProofingTerm[] Personal );

internal sealed class ProofingDictionariesDialog : StudioDialog
{
    /// <summary>The remove button, which the selection enables; it exists once the constructor created it.</summary>
    private Button? _remove;

    internal ProofingDictionariesDialog( IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = UiText.RibbonManageDictionaries;
        Classes.Add( "studio-presentation-dialog" );
        var lists = new[] { project.ToList(), personal.ToList() };
        var scope = ChoiceField( "DictionaryScope", [ new( 0, UiText.RibbonProjectDictionary ), new( 1, UiText.RibbonPersonalDictionary ) ], 0, UiText.ProofingDictionaryScope );
        var entries = Register( "DictionaryEntries", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, UiText.RibbonDictionaries );
        var language = TextField( "DictionaryLanguage", "", UiText.Language );
        var term = TextField( "DictionaryTerm", "", UiText.ProofingDictionaryTerm );
        var status = StudioControls.WrappedText( "" );
        var update = ActionButton( "DictionaryUpdate", UiText.ProofingDictionaryUpdate, UpdateEntry );
        _remove = ActionButton( "DictionaryRemove", UiText.ProofingDictionaryRemove, RemoveEntry );
        var add = ActionButton( "DictionaryNew",
            UiText.ProofingDictionaryNew,
            () =>
        {
            entries.SelectedItem = null;
            language.Text = "";
            term.Text = "";
            status.Text = "";
            term.Focus();
        } );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ProofingProviderDictionariesReadOnly ) ],
            PrimaryButton( UiText.Apply, () => new ProofingDictionariesEdit( lists[ 0 ].ToArray(), lists[ 1 ].ToArray() ) ),
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    scope, entries, StudioControls.Text( UiText.Language ), language,
                    StudioControls.Text( UiText.ProofingDictionaryTerm ), term, status, StudioControls.Row( add, update, _remove )
                }
            } );
        scope.SelectionChanged += ( _, _ ) => Refresh();
        entries.SelectionChanged += ( _, _ ) => Display();
        Refresh();
        return;

        List<ProofingTerm> Current() => lists[ Math.Max( scope.SelectedIndex, 0 ) ];

        ProofingTerm? Selected() => ( entries.SelectedItem as ViewChoice<ProofingTerm> )?.Value;

        void Refresh( ProofingTerm? keep = null )
        {
            var rows = Current()
                .OrderBy( entry => entry.Language, StringComparer.Ordinal )
                .ThenBy( entry => entry.Text, StringComparer.CurrentCultureIgnoreCase )
                .Select( entry => new ViewChoice<ProofingTerm>( entry, UiText.Format( UiText.TwoPartDetail, entry.Language, entry.Text ) ) )
                .ToArray();
            entries.ItemsSource = rows;
            entries.SelectedItem = rows.FirstOrDefault( row => row.Value == keep );
            Display();
        }

        void Display()
        {
            var selected = Selected();
            language.Text = selected?.Language ?? "";
            term.Text = selected?.Text ?? "";
            if ( _remove is not null )
            {
                _remove.IsEnabled = selected is not null;
            }

            status.Text = "";
        }

        void UpdateEntry()
        {
            try
            {
                var entry = ProofingTerm.Create( language.Text ?? "", term.Text ?? "" );
                var current = Current();
                var selected = Selected();
                if ( current.Any( other => other != selected && other.SameAs( entry ) ) )
                {
                    status.Text = UiText.ProofingDictionaryDuplicate;
                    return;
                }
                if ( selected is not null )
                {
                    current.Remove( selected );
                }
                current.Add( entry );
                Refresh( entry );
            }
            catch ( InvalidDataException error )
            {
                status.Text = error.Message;
            }
        }

        void RemoveEntry()
        {
            if ( Selected() is { } selected )
            {
                Current().Remove( selected );
                Refresh();
            }
        }
    }
}
