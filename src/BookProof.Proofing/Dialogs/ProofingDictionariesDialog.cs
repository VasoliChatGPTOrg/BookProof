namespace Vipl.BookProof.Proofing;

public sealed record ProofingDictionariesEdit( ProofingTerm[] Project, ProofingTerm[] Personal );

public sealed class ProofingDictionariesDialog : DialogView
{
    /// <summary>The remove button, which the selection enables; it exists once the constructor created it.</summary>
    private readonly Button? _remove;

    public ProofingDictionariesDialog( IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = ProofingText.RibbonManageDictionaries;
        Classes.Add( StudioClasses.PresentationDialog );
        var lists = new[] { project.ToList(), personal.ToList() };
        var scope = Forms.ChoiceField( "DictionaryScope", [ new( 0, ProofingText.RibbonProjectDictionary ), new( 1, ProofingText.RibbonPersonalDictionary ) ], 0, ProofingText.ProofingDictionaryScope );
        var entries = Forms.Register( "DictionaryEntries", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, ProofingText.RibbonDictionaries );
        var language = Forms.TextField( "DictionaryLanguage", "", ControlsText.Language );
        var term = Forms.TextField( "DictionaryTerm", "", ProofingText.ProofingDictionaryTerm );
        var status = Announced( WrappedText( "" ) );
        var update = Forms.ActionButton( "DictionaryUpdate", ProofingText.ProofingDictionaryUpdate, UpdateEntry );
        _remove = Forms.ActionButton( "DictionaryRemove", ProofingText.ProofingDictionaryRemove, RemoveEntry );
        var add = Forms.ActionButton( "DictionaryNew",
            ProofingText.ProofingDictionaryNew,
            () =>
        {
            entries.SelectedItem = null;
            language.Text = "";
            term.Text = "";
            status.Text = "";
            term.Focus();
        } );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.ProofingProviderDictionariesReadOnly ) ],
            Forms.PrimaryButton( ControlsText.Apply, () => new ProofingDictionariesEdit( [ .. lists[ 0 ] ], [ .. lists[ 1 ] ] ) ),
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    scope, entries, Text( ControlsText.Language ), language,
                    Text( ProofingText.ProofingDictionaryTerm ), term, status, Row( add, update, _remove )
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
                .Select( entry => new ViewChoice<ProofingTerm>( entry, ControlsText.Format( ControlsText.TwoPartDetail, entry.Language, entry.Text ) ) )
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
            _remove?.IsEnabled = selected is not null;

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
                    status.Text = ProofingText.ProofingDictionaryDuplicate;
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
            if ( Selected() is not { } selected )
                return;
            Current().Remove( selected );
            Refresh();
        }
    }
}
