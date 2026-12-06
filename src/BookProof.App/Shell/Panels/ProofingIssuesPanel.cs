using Avalonia.Controls.Templates;
using System.Globalization;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Where a listed finding stands: still to correct, accepted (its suggestion applied) or ignored.</summary>
internal enum ProofingFindingStatus
{
    Unresolved, Accepted, Ignored
}

/// <summary>One row of the findings table.</summary>
internal sealed record ProofingFindingRow( ProofingDiagnostic Finding, ProofingFindingStatus Status );

internal sealed class ProofingIssuesPanel
{
    private readonly TextBox _search;
    private readonly ListBox _findings;
    private readonly TextBlock _count;
    private readonly TextBlock _basis;
    private readonly TextBlock _detail;
    private readonly ListBox _suggestions;
    private readonly TextBlock _suggestionsCaption = Text( UiText.ProofingSuggestionChoices, "muted" );
    private readonly SuppressionScope _refreshing = new();
    private readonly Func<ProofingDiagnostic, ProofingFindingContext?> _context;

    internal Control Content { get; }

    /// <summary>The list of findings; selecting one makes it the active proofing issue.</summary>
    internal ListBox Findings => _findings;

    /// <summary>The text that visible findings must contain; the window applies it to the queue it navigates.</summary>
    internal TextBox Search => _search;

    internal ProofingIssuesPanel( INameScope names, Control reveal, Action<ProofingDiagnostic?> select, Action<string> search,
        Func<ProofingDiagnostic, ProofingFindingContext?> context, Action<string> choose )
    {
        _context = context;
        _search = RegisterControl( names, "StudioProofingIssueSearch", new TextBox
        {
            PlaceholderText = UiText.FilterProofingIssues
        } );
        StudioControls.Describe( _search, UiText.FilterProofingIssues, UiText.FilterProofingIssuesHelp );
        // The text property changes at once; TextChanged would follow only after the next layout pass.
        _search.WhenTextChanges( () =>
        {
            if ( !_refreshing.Suppressed )
            {
                search( _search.Text ?? "" );
            }
        } );
        _findings = RegisterControl( names,
            "StudioProofingIssues",
            new ListBox
            {
                Classes = { "studio-style-usage-uses" },
                MaxHeight = StudioLayout.Number( "ProofingIssuesPanel.FindingsHeight" ),
                // A row of the shared findings table: its severity, kind and status line up as columns, and its evidence and
                // place wrap in the narrow dock.
                ItemTemplate = new FuncDataTemplate<ViewChoice<ProofingFindingRow>?>( ( row, _ ) => row is null ? new TextBlock() : FindingsTable.Row( TableRow( row.Value ), Glyph ) )
            } );
        StudioControls.Describe( _findings, UiText.RibbonProofingIssuesPanel );
        _count = Text( "", "muted" );
        _basis = RegisterControl( names, "StudioProofingIssueBasis", StudioControls.WrappedText( "" ) );
        _basis.Classes.Add( "muted" );
        _detail = RegisterControl( names, "StudioProofingIssueDetail", StudioControls.WrappedText( "" ) );
        _findings.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing.Suppressed )
            {
                select( ( _findings.SelectedItem as ViewChoice<ProofingFindingRow> )?.Value.Finding );
            }
        };
        // The replacements the selected finding offers; the chosen one is what Replace and Replace all apply.
        _suggestions = RegisterControl( names, "StudioProofingSuggestions", new ListBox
        {
            Classes = { "studio-style-usage-uses" },
            IsVisible = false
        } );
        StudioControls.Describe( _suggestions, UiText.ProofingSuggestionChoices, UiText.ProofingSuggestionChoicesHelp );
        _suggestions.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing.Suppressed && _suggestions.SelectedItem is string replacement )
            {
                choose( replacement );
            }
        };
        Content = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                _count, _basis, _search, FindingsTable.Header(), _findings, _detail, _suggestionsCaption, _suggestions, reveal
            }
        };
    }

    /// <param name="rows">The findings of the current check in queue order.</param>
    /// <param name="active">The finding that is selected, or null when none is.</param>
    /// <param name="chosen">The suggestion chosen for the selected finding, or null when none is.</param>
    /// <param name="counter">The text that counts the findings.</param>
    /// <param name="search">The filter text the queue shows.</param>
    /// <param name="scope">The checked scope's name, or null while no current check lists findings.</param>
    internal void Show( ImmutableArray<ProofingFindingRow> rows, ProofingDiagnostic? active, string? chosen, string counter, string search, string? scope )
    {
        using ( _refreshing.Enter() )
        {
            // Proofing reads the revision alone; it needs no original, PDF or other reference book.
            _basis.Text = scope is null ? UiText.ProofingQueueRequiresCheck : UiText.Format( UiText.ProofingNoReferenceBasis, scope );
            if ( _search.Text != search )
            {
                _search.Text = search;
            }
            var previous = _findings.ItemsSource as ViewChoice<ProofingFindingRow>[];
            if ( previous is null || !previous.Select( row => row.Value ).SequenceEqual( rows ) )
            {
                _findings.ItemsSource = rows.Select( Row ).ToArray();
            }
            var selected = active is null ? - 1 : rows.Select( row => row.Finding ).ToList().IndexOf( active );
            _findings.SelectedIndex = selected;
            _count.Text = counter;
            _detail.Text = selected >= 0 ? Detail( rows[ selected ], chosen ) : UiText.ProofingSuggestionsEmpty;
            ImmutableArray<string> offered = selected >= 0 && rows[ selected ].Status == ProofingFindingStatus.Unresolved ? rows[ selected ].Finding.Replacements : [];
            if ( _suggestions.ItemsSource is not string[] listed || !listed.SequenceEqual( offered ) )
            {
                _suggestions.ItemsSource = offered.ToArray();
            }
            _suggestions.SelectedIndex = chosen is null ? - 1 : offered.IndexOf( chosen );
            _suggestions.IsVisible = _suggestionsCaption.IsVisible = offered.Length > 0;
        }
    }

    /// <summary>The row names its status first, so a reader and an assistive technology hear whether it still needs a correction.</summary>
    private static ViewChoice<ProofingFindingRow> Row( ProofingFindingRow row ) =>
        new( row, UiText.Format( UiText.ProofingFindingRow, Caption( row.Status ), ProofingResultsDialog.Row( row.Finding ).Caption ) );

    /// <summary>
    /// The finding as a row of the shared findings table. Proofing never blocks export and every finding is a proposal for a
    /// person to review against dictionaries and rules, so each one has the suggestion severity.
    /// </summary>
    private static FindingsTableRow TableRow( ProofingFindingRow row ) => new( FindingLevel.Suggestion,
        ProofingResultsDialog.KindCaption( row.Finding ),
        Caption( row.Status ),
        row.Finding.Evidence,
        UiText.Format( UiText.ProofingFindingLocation, row.Finding.Path, row.Finding.Range.Offset ) );

    internal static string Caption( ProofingFindingStatus status ) => status switch
    {
        ProofingFindingStatus.Accepted => UiText.ProofingStatusAccepted,
        ProofingFindingStatus.Ignored => UiText.ProofingStatusIgnored,
        _ => UiText.RibbonUnresolved
    };

    private string Detail( ProofingFindingRow row, string? chosen )
    {
        var issue = row.Finding;
        var context = _context( issue );
        var location = context is null ? issue.Range.Offset.ToString( CultureInfo.CurrentCulture ) : UiText.Format( UiText.ProofingIssueLine, context.Line, context.Column );
        var details = Caption( row.Status ) + Environment.NewLine + UiText.Format( UiText.ProofingIssueDetails,
            issue.Path, location, issue.Language ?? UiText.NotSpecified, issue.Evidence, chosen ?? UiText.NoProofingReplacement );
        return context is null ? details : UiText.Format( UiText.ProofingIssueContext, context.Before, context.Match, context.After ) + Environment.NewLine + details;
    }
}
