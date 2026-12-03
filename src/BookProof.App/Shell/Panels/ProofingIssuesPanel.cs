using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Shell.Panels;

internal sealed class ProofingIssuesPanel
{
    private readonly ListBox _findings;
    private readonly TextBlock _count;
    private readonly TextBlock _detail;
    private bool _refreshing;

    internal Control Content { get; }

    /// <summary>The list of findings; selecting one makes it the active proofing issue.</summary>
    internal ListBox Findings => _findings;

    internal ProofingIssuesPanel( INameScope names, Control reveal, Action<ProofingDiagnostic?> select )
    {
        _findings = RegisterControl( names, "StudioProofingIssues",
            new ListBox
            {
                Classes = { "studio-style-usage-uses" },
                MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
            } );
        StudioControls.Describe( _findings, UiText.RibbonProofingIssuesPanel );
        _count = Text( "", "muted" );
        _detail = StudioControls.WrappedText( "" );
        _findings.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing )
            {
                select( ( _findings.SelectedItem as ViewChoice<ProofingDiagnostic> )?.Value );
            }
        };
        Content = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children = { _count, _findings, _detail, reveal }
        };
    }

    internal void Show( ImmutableArray<ProofingDiagnostic> issues, ProofingDiagnostic? active, string counter )
    {
        _refreshing = true;
        try
        {
            var previous = _findings.ItemsSource as ViewChoice<ProofingDiagnostic>[];
            if ( previous is null || !previous.Select( row => row.Value ).SequenceEqual( issues ) )
            {
                _findings.ItemsSource = issues.Select( issue => ProofingResultsDialog.Row( issue ) ).ToArray();
            }
            _findings.SelectedIndex = active is null ? - 1 : issues.IndexOf( active );
            _count.Text = counter;
            _detail.Text = _findings.SelectedIndex >= 0 && active is not null ? Detail( active ) : UiText.ProofingSuggestionsEmpty;
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static string Detail( ProofingDiagnostic issue ) => UiText.Format( UiText.ProofingIssueDetails,
        issue.Path, issue.Range.Offset, issue.Language ?? UiText.NotSpecified, issue.Evidence, issue.Suggestion?.After ?? UiText.NoProofingReplacement );
}
