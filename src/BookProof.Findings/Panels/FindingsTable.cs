using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Findings;

/// <summary>
/// One row of a findings table: the columns that validation problems and proofing findings share. The category and status
/// are captions because each kind of finding has its own vocabulary for them (a rule family or a proofing kind; current or
/// stale validation, or a proofing correction state). <paramref name="Detail"/> is an optional second line, such as the rule.
/// </summary>
public sealed record FindingsTableRow( FindingLevel Severity, string Category, string Status, string Finding, string Location, string Detail = "" );

/// <summary>
/// The findings table of the Problems panel and the proofing issues panel. A header names the severity, category and status
/// columns, and each row shows those columns above its finding and location. Every column has the same width in the header
/// and in each row (Themes/FindingsLayout.axaml), so the columns line up. In a dock too narrow for the three columns side by
/// side, the header hides and each row shows its three values on one line, "Severity · Category · Status", instead; the
/// finding text wraps to the dock in both layouts.
/// </summary>
public static class FindingsTable
{
    private const string ErrorIcon = "error", WarningIcon = "warning", InformationIcon = "info";
    private const string DangerTone = "danger", WarningTone = "warning";
    private const string DescriptionSeparator = " · ";

    /// <summary>The style class of each column's cells, in column order; the layout gives each its width.</summary>
    private static readonly string[] ColumnClasses = [ StudioClasses.FindingsSeverity, StudioClasses.FindingsCategory, StudioClasses.FindingsStatus ];

    /// <summary>An unmodified Enter opens the selected finding when focus is outside its interactive details.</summary>
    public static bool OpensSelection( ListBox list, KeyEventArgs args ) =>
        list.SelectedItem is not null && args is { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: Visual source } &&
        !IsInDetails( source );

    /// <summary>A double-tap on the selected row opens it, except in its interactive details.</summary>
    public static bool OpensSelection( ListBox list, TappedEventArgs args ) =>
        list.SelectedItem is { } selected && args.Source is Visual hit &&
        !IsInDetails( hit ) &&
        hit.FindAncestorOfType<ListBoxItem>( includeSelf: true ) is { IsSelected: true } row &&
        ReferenceEquals( row.DataContext, selected );

    private static bool IsInDetails( Visual source ) => source.FindAncestorOfType<Expander>( includeSelf: true ) is not null;

    public static FindingsColumns Header() => Columns( StudioClasses.FindingsHeader,
        null,
        Text( FindingsText.FindingsColumnSeverity, StudioClasses.Strong ),
        Text( FindingsText.FindingsColumnCategory, StudioClasses.Strong ),
        Text( FindingsText.FindingsColumnStatus, StudioClasses.Strong ) );

    public static string Caption( FindingLevel severity ) => severity switch
    {
        FindingLevel.Error => FindingsText.ErrorLabel,
        FindingLevel.Warning => FindingsText.WarningLabel,
        _ => FindingsText.SuggestionLabel
    };

    /// <summary>Matches the same localized labels and text that the table presents to the reader.</summary>
    public static bool Matches( FindingsTableRow row, string search ) =>
        Caption( row.Severity ).Contains( search, StringComparison.CurrentCultureIgnoreCase ) ||
        row.Category.Contains( search, StringComparison.CurrentCultureIgnoreCase ) ||
        row.Status.Contains( search, StringComparison.CurrentCultureIgnoreCase ) ||
        // Finding evidence can distinguish typographic characters such as ﬀ and ﬃ that linguistic search treats alike.
        row.Finding.Contains( search, StringComparison.OrdinalIgnoreCase ) ||
        row.Location.Contains( search, StringComparison.CurrentCultureIgnoreCase ) ||
        row.Detail.Contains( search, StringComparison.CurrentCultureIgnoreCase );

    /// <summary>
    /// A row of the table. Its accessible name reads every column and line in order, so an assistive technology hears the
    /// severity, category and status before the finding.
    /// </summary>
    public static StackPanel Row( FindingsTableRow row, Func<string, string?, Control> glyph, params IEnumerable<Control> more )
    {
        var ( icon, tone ) = row.Severity switch
        {
            FindingLevel.Error => ( ErrorIcon, DangerTone ),
            FindingLevel.Warning => ( WarningIcon, WarningTone ),
            _ => ( InformationIcon, null )
        };
        var severity = Caption( row.Severity );
        var summary = string.Join( DescriptionSeparator, severity, row.Category, row.Status );
        var compact = Text( summary, StudioClasses.Strong );
        compact.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip( compact, summary );
        var caption = Text( severity, StudioClasses.Strong );
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        var panel = new StackPanel
        {
            Classes = { StudioClasses.FindingsRow },
            Children =
            {
                Columns( StudioClasses.Markers.FindingsColumns,
                    new TrimmingRow( compact, glyph( icon, tone ), compact ),
                    IconLabel( glyph( icon, tone ), caption ),
                    Text( row.Category ),
                    Text( row.Status ) ),
                WrappedText( row.Finding )
            }
        };
        if ( row.Detail.Length > 0 )
        {
            panel.Children.Add( WrappedText( row.Detail ) );
        }
        var location = WrappedText( row.Location );
        location.Classes.Add( StudioClasses.Muted );
        panel.Children.Add( location );
        panel.Children.AddRange( more );
        string[] parts = [ severity, row.Category, row.Status, row.Finding, row.Detail, row.Location ];
        Describe( panel, string.Join( DescriptionSeparator, parts.Where( part => part.Length > 0 ) ) );
        return panel;
    }

    /// <summary>
    /// The cells of one line of the table, with the compact line that replaces them in a narrow dock; a cell whose text the
    /// column width trims shows it whole as its tooltip.
    /// </summary>
    private static FindingsColumns Columns( string kind, Control? compact, params Control[] cells )
    {
        for ( var column = 0; column < cells.Length; column ++ )
        {
            var cell = cells[ column ];
            cell.Classes.Add( ColumnClasses[ column ] );
            ToolTip.SetTip( cell, string.Join( DescriptionSeparator, cell.GetSelfAndLogicalDescendants().OfType<TextBlock>().Select( text => text.Text ) ) );
        }
        return new( cells, compact )
        {
            Classes = { kind }
        };
    }
}
