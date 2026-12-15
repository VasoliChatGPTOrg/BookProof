using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Shell.Panels;

internal sealed class ProofingDictionariesPanel
{
    private sealed record DictionarySection( TextBlock Title, ListBox Entries, string Scope );

    private readonly DictionarySection _project;
    private readonly DictionarySection _personal;

    internal Control Content { get; }

    internal ProofingDictionariesPanel( INameScope names )
    {
        _project = Section( "StudioProjectDictionaryTerms", ProofingText.RibbonProjectDictionary );
        _personal = Section( "StudioPersonalDictionaryTerms", ProofingText.RibbonPersonalDictionary );
        Content = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _project.Title, _project.Entries, _personal.Title, _personal.Entries
            }
        };
        return;

        DictionarySection Section( string name, string label )
        {
            var list = RegisterControl( names, name, new ListBox
            {
                MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
            } );
            Describe( list, label );
            return new( Text( label ), list, label );
        }
    }

    internal void Show( IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Show( _project, project );
        Show( _personal, personal );
    }

    private static void Show( DictionarySection section, IReadOnlyList<ProofingTerm> terms )
    {
        if ( section.Entries.ItemsSource is not ViewChoice<ProofingTerm>[] old || old.Length != terms.Count || !old.Select( row => row.Value ).SequenceEqual( terms ) )
        {
            var selected = ( section.Entries.SelectedItem as ViewChoice<ProofingTerm> )?.Value;
            var rows = terms.Select( entry => new ViewChoice<ProofingTerm>( entry, UiText.Format( ControlsText.TwoPartDetail, entry.Language, entry.Text ) ) ).ToArray();
            section.Entries.ItemsSource = rows;
            section.Entries.SelectedItem = rows.FirstOrDefault( row => row.Value == selected );
        }
        section.Title.Text = UiText.Format( UiText.ProofingDictionaryPanelHeading, section.Scope, terms.Count );
    }
}
