using System.Globalization;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Shell.Panels;

internal sealed class ProofingIssuesPanel
{
    private readonly TextBox _search;
    private readonly ListBox _findings;
    private readonly TextBlock _count;
    private readonly TextBlock _detail;
    private readonly SuppressionScope _refreshing = new();
    private readonly Func<ProofingDiagnostic, ProofingFindingContext?> _context;

    internal Control Content { get; }

    /// <summary>The list of findings; selecting one makes it the active proofing issue.</summary>
    internal ListBox Findings => _findings;

    /// <summary>The text that visible findings must contain; the window applies it to the queue it navigates.</summary>
    internal TextBox Search => _search;

    internal ProofingIssuesPanel( INameScope names, Control reveal, Action<ProofingDiagnostic?> select, Action<string> search,
        Func<ProofingDiagnostic, ProofingFindingContext?> context )
    {
        _context = context;
        _search = RegisterControl( names, "StudioProofingIssueSearch", new TextBox
        {
            PlaceholderText = UiText.FilterProofingIssues
        } );
        StudioControls.Describe( _search, UiText.FilterProofingIssues, UiText.FilterProofingIssuesHelp );
        // The text property changes at once; TextChanged would follow only after the next layout pass.
        _search.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBox.TextProperty && !_refreshing.Suppressed )
            {
                search( _search.Text ?? "" );
            }
        };
        _findings = RegisterControl( names, "StudioProofingIssues",
            new ListBox
            {
                Classes = { "studio-style-usage-uses" },
                MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
            } );
        StudioControls.Describe( _findings, UiText.RibbonProofingIssuesPanel );
        _count = Text( "", "muted" );
        _detail = RegisterControl( names, "StudioProofingIssueDetail", StudioControls.WrappedText( "" ) );
        _findings.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing.Suppressed )
            {
                select( ( _findings.SelectedItem as ViewChoice<ProofingDiagnostic> )?.Value );
            }
        };
        Content = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                _count, _search, _findings, _detail, reveal
            }
        };
    }

    internal void Show( ImmutableArray<ProofingDiagnostic> issues, ProofingDiagnostic? active, string counter, string search )
    {
        using ( _refreshing.Enter() )
        {
            if ( _search.Text != search )
            {
                _search.Text = search;
            }
            var previous = _findings.ItemsSource as ViewChoice<ProofingDiagnostic>[];
            if ( previous is null || !previous.Select( row => row.Value ).SequenceEqual( issues ) )
            {
                _findings.ItemsSource = issues.Select( issue => ProofingResultsDialog.Row( issue ) ).ToArray();
            }
            _findings.SelectedIndex = active is null ? - 1 : issues.IndexOf( active );
            _count.Text = counter;
            _detail.Text = _findings.SelectedIndex >= 0 && active is not null ? Detail( active ) : UiText.ProofingSuggestionsEmpty;
        }
    }

    private string Detail( ProofingDiagnostic issue )
    {
        var context = _context( issue );
        var location = context is null ? issue.Range.Offset.ToString( CultureInfo.CurrentCulture ) : UiText.Format( UiText.ProofingIssueLine, context.Line, context.Column );
        var details = UiText.Format( UiText.ProofingIssueDetails,
            issue.Path, location, issue.Language ?? UiText.NotSpecified, issue.Evidence, issue.Suggestion?.After ?? UiText.NoProofingReplacement );
        return context is null ? details : UiText.Format( UiText.ProofingIssueContext, context.Before, context.Match, context.After ) + Environment.NewLine + details;
    }
}
