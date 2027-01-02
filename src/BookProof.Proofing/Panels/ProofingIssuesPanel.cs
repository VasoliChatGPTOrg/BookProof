using System.Globalization;
using Avalonia.Controls.Templates;
using Vipl.BookProof.Findings.Localization;

namespace Vipl.BookProof.Proofing;

/// <summary>One row of the findings table: a finding of the registry's proofing result, where it stands and whether its text changed since.</summary>
public sealed record ProofingFindingRow( ProofingDiagnostic Finding, FindingResolution Status, bool Stale = false );

public sealed class ProofingIssuesPanel
{
    /// <summary>What a proofing finding offers where it is listed: go to it, correct or ignore it, then the dictionaries.</summary>
    public static ImmutableArray<string?> MenuCommands { get; } =
        [ "proof-issue-reveal", "replace-proof-issue", "ignore-once", "ignore-all", null, "add-project-word", "add-personal-word" ];

    private readonly TextBlock _proofContext = ChromeText( string.Empty );
    private readonly TextBlock _proofLanguage = ChromeText( string.Empty );
    private readonly TextBlock _proofSelection = ChromeText( string.Empty );

    private readonly TextBox _search;
    private readonly TextBlock _count;
    private readonly TextBlock _basis;
    private readonly TextBlock _detail;
    private readonly ListBox _suggestions;
    private readonly TextBlock _suggestionsCaption = Text( ProofingText.ProofingSuggestionChoices, StudioClasses.Muted );
    private readonly SuppressionScope _refreshing = new();
    private readonly Func<ProofingDiagnostic, ProofingFindingContext?> _context;

    public Control Content { get; }

    /// <summary>The list of findings; selecting one makes it the active proofing issue.</summary>
    public ListBox Findings { get; }

    public ProofingIssuesPanel( INameScope names, Control reveal, Action revealSelected, Action<ProofingDiagnostic?> select, Action<string> search,
        Func<ProofingDiagnostic, ProofingFindingContext?> context, Action<string> choose )
    {
        _context = context;
        _search = RegisterControl( names, "StudioProofingIssueSearch", new TextBox
        {
            PlaceholderText = ProofingText.FilterProofingIssues
        } );
        Describe( _search, ProofingText.FilterProofingIssues, ProofingText.FilterProofingIssuesHelp );
        // The text property changes at once; TextChanged would follow only after the next layout pass.
        _search.WhenTextChanges( () =>
        {
            if ( !_refreshing.Suppressed )
            {
                search( _search.Text ?? "" );
            }
        } );
        Findings = RegisterControl( names,
            "StudioProofingIssues",
            new ListBox
            {
                MaxHeight = StudioLayout.Number( "ProofingIssuesPanel.FindingsHeight" ),
                // A row of the shared findings table: its severity, kind and status line up as columns, and its evidence and
                // place wrap in the narrow dock.
                ItemTemplate = new FuncDataTemplate<ViewChoice<ProofingFindingRow>?>( ( row, _ ) => row is null ? new TextBlock() : FindingsTable.Row( TableRow( row.Value ), Glyph ) )
            } );
        Describe( Findings, ProofingText.RibbonProofingIssuesPanel );
        _count = RegisterControl( names, "StudioProofingIssueCount", Text( "", StudioClasses.Muted ) );
        _basis = RegisterControl( names, "StudioProofingIssueBasis", WrappedText( "" ) );
        _basis.Classes.Add( StudioClasses.Muted );
        _detail = RegisterControl( names, "StudioProofingIssueDetail", WrappedText( "" ) );
        Findings.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing.Suppressed )
            {
                select( ( Findings.SelectedItem as ViewChoice<ProofingFindingRow> )?.Value.Finding );
            }
        };
        Findings.KeyDown += ( _, args ) =>
        {
            if ( !FindingsTable.OpensSelection( Findings, args ) )
                return;
            args.Handled = true;
            revealSelected();
        };
        Findings.DoubleTapped += ( _, args ) =>
        {
            if ( !FindingsTable.OpensSelection( Findings, args ) )
                return;
            args.Handled = true;
            revealSelected();
        };
        // The replacements the selected finding offers; the chosen one is what Replace and Replace all apply.
        _suggestions = RegisterControl( names, "StudioProofingSuggestions", new ListBox
        {
            IsVisible = false
        } );
        Describe( _suggestions, ProofingText.ProofingSuggestionChoices, ProofingText.ProofingSuggestionChoicesHelp );
        _suggestions.SelectionChanged += ( _, _ ) =>
        {
            if ( !_refreshing.Suppressed && _suggestions.SelectedItem is string replacement )
            {
                choose( replacement );
            }
        };
        Content = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                WrappingRow( Text( ProofingText.ToolSourceContext ), _proofContext ),
                WrappingRow( Text( ProofingText.ToolSelection ), _proofSelection ),
                WrappingRow( Text( ControlsText.Language ), _proofLanguage ),
                _count,
                _basis,
                _search,
                FindingsTable.Header(),
                Findings,
                _detail,
                _suggestionsCaption,
                _suggestions,
                reveal
            }
        };
    }

    public void ShowContext( string path, string? language, string? selection )
    {
        _proofContext.Text = path;
        _proofLanguage.Text = language ?? ControlsText.NotSpecified;
        _proofSelection.Text = selection;
    }

    /// <param name="rows">The findings of the current check in queue order.</param>
    /// <param name="active">The finding that is selected, or null when none is.</param>
    /// <param name="chosen">The suggestion chosen for the selected finding, or null when none is.</param>
    /// <param name="counter">The text that counts the findings.</param>
    /// <param name="search">The filter text the queue shows.</param>
    /// <param name="scope">The checked scope's name, or null while no current check lists findings.</param>
    /// <param name="stale">Whether the findings are from before the last edit, so that only a new check makes them usable.</param>
    public void Show( ImmutableArray<ProofingFindingRow> rows, ProofingDiagnostic? active, string? chosen, string counter, string search, string? scope, bool stale )
    {
        using ( _refreshing.Enter() )
        {
            // Proofing reads the revision alone; it needs no original, PDF or other reference book.
            _basis.Classes.Set( StudioClasses.ValidationStale, stale );
            _basis.Text = stale ? ProofingText.ProofingFindingsStale
                : scope is null ? ProofingText.ProofingQueueRequiresCheck : ControlsText.Format( ProofingText.ProofingNoReferenceBasis, scope );
            if ( _search.Text != search )
            {
                _search.Text = search;
            }
            using ListFocus findings = new( Findings );
            using ListFocus suggestions = new( _suggestions );
            if ( Findings.ItemsSource is not ViewChoice<ProofingFindingRow>[] previous || !previous.Select( row => row.Value ).SequenceEqual( rows ) )
            {
                Findings.ItemsSource = rows.Select( Row ).ToArray();
            }
            var selected = active is null ? - 1 : rows.Select( row => row.Finding ).ToList().IndexOf( active );
            Findings.SelectedIndex = selected;
            _count.Text = counter;
            _detail.Text = selected >= 0 ? Detail( rows[ selected ], chosen ) : ProofingText.ProofingSuggestionsEmpty;
            var offered = selected >= 0 && rows[ selected ] is { Status: FindingResolution.Open, Stale: false } ? rows[ selected ].Finding.Replacements : [];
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
        new( row, ControlsText.Format( ProofingText.ProofingFindingRow, Caption( row ), ProofingResultsDialog.Row( row.Finding ).Caption ) );

    public static bool Matches( ProofingFindingRow row, string search ) => search.Length == 0 ||
        FindingsTable.Matches( TableRow( row ), search ) ||
        row.Finding.MatchText?.Contains( search, StringComparison.OrdinalIgnoreCase ) == true ||
        row.Finding.Suggestion is { } suggestion && ( suggestion.After.Contains( search, StringComparison.OrdinalIgnoreCase ) ||
            row.Finding.Alternatives.Any( alternative => alternative.Contains( search, StringComparison.OrdinalIgnoreCase ) ) );

    /// <summary>
    /// The finding as a row of the shared findings table. Proofing never blocks export and every finding is a proposal for a
    /// person to review against dictionaries and rules, so each one has the suggestion severity.
    /// </summary>
    private static FindingsTableRow TableRow( ProofingFindingRow row ) => new( FindingLevel.Suggestion,
        ProofingResultsDialog.KindCaption( row.Finding ),
        Caption( row ),
        row.Finding.Evidence,
        ControlsText.Format( ProofingText.ProofingFindingLocation, row.Finding.Path, row.Finding.Range.Offset ) );

    private static string Caption( ProofingFindingRow row ) => row switch
    {
        { Status: FindingResolution.Accepted } => ProofingText.ProofingStatusAccepted,
        { Status: FindingResolution.Ignored } => ProofingText.ProofingStatusIgnored,
        { Stale: true } => FindingsText.FindingStatusStale,
        _ => ProofingText.RibbonUnresolved
    };

    private string Detail( ProofingFindingRow row, string? chosen )
    {
        var issue = row.Finding;
        var context = _context( issue );
        var location = context is null ? issue.Range.Offset.ToString( CultureInfo.CurrentCulture ) : ControlsText.Format( ProofingText.ProofingIssueLine, context.Line, context.Column );
        var details = Caption( row ) + Environment.NewLine + ControlsText.Format( ProofingText.ProofingIssueDetails,
            issue.Path, location, issue.Language ?? ControlsText.NotSpecified, issue.Evidence, chosen ?? ProofingText.NoProofingReplacement );
        return context is null ? details : ControlsText.Format( ProofingText.ProofingIssueContext, context.Before, context.Match, context.After ) + Environment.NewLine + details;
    }
}
