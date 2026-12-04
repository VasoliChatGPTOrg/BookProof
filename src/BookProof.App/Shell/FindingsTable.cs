using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Shell;

/// <summary>
/// One row of a findings table: the columns that validation problems and proofing findings share. The category and status
/// are captions because each kind of finding has its own vocabulary for them (a rule family or a proofing kind; current or
/// stale validation, or a proofing correction state). <paramref name="Detail"/> is an optional second line, such as the rule.
/// </summary>
internal sealed record FindingsTableRow( FindingLevel Severity, string Category, string Status, string Finding, string Location, string Detail = "" );

/// <summary>
/// The findings table of the Problems panel and the proofing issues panel. A header names the severity, category and status
/// columns, and each row shows those columns above its finding and location. Every column has the same width in the header
/// and in each row (Themes/StudioLayout.axaml), so the columns line up; in a dock too narrow for all three, the header and
/// the rows wrap them onto the same further lines instead of cutting them off, and the finding text wraps to the dock.
/// </summary>
internal static class FindingsTable
{
    private const string ErrorIcon = "error", WarningIcon = "warning", InformationIcon = "info";
    private const string DangerTone = "danger", WarningTone = "warning";
    private const string DescriptionSeparator = " · ";

    /// <summary>The style class of each column's cells, in column order; the layout gives each its width.</summary>
    private static readonly string[] ColumnClasses = [ "studio-findings-severity", "studio-findings-category", "studio-findings-status" ];

    internal static WrapPanel Header() => Columns( "studio-findings-header",
        Text( UiText.FindingsColumnSeverity, "strong" ),
        Text( UiText.FindingsColumnCategory, "strong" ),
        Text( UiText.FindingsColumnStatus, "strong" ) );

    internal static string Caption( FindingLevel severity ) => severity switch
    {
        FindingLevel.Error => UiText.ErrorLabel,
        FindingLevel.Warning => UiText.WarningLabel,
        _ => UiText.SuggestionLabel
    };

    /// <summary>
    /// A row of the table. Its accessible name reads every column and line in order, so an assistive technology hears the
    /// severity, category and status before the finding.
    /// </summary>
    internal static StackPanel Row( FindingsTableRow row, Func<string, string?, Control> glyph, params IEnumerable<Control> more )
    {
        var ( icon, tone ) = row.Severity switch
        {
            FindingLevel.Error => ( ErrorIcon, DangerTone ),
            FindingLevel.Warning => ( WarningIcon, WarningTone ),
            _ => ( InformationIcon, ( string? ) null )
        };
        var severity = Caption( row.Severity );
        var panel = new StackPanel
        {
            Classes = { "studio-findings-row" },
            Children =
            {
                Columns( "studio-findings-columns", StudioControls.Row( glyph( icon, tone ), Text( severity, "strong" ) ), Text( row.Category ), Text( row.Status ) ),
                WrappedText( row.Finding )
            }
        };
        if ( row.Detail.Length > 0 )
        {
            panel.Children.Add( WrappedText( row.Detail ) );
        }
        var location = WrappedText( row.Location );
        location.Classes.Add( "studio-muted" );
        panel.Children.Add( location );
        panel.Children.AddRange( more );
        string[] parts = [ severity, row.Category, row.Status, row.Finding, row.Detail, row.Location ];
        Describe( panel, string.Join( DescriptionSeparator, parts.Where( part => part.Length > 0 ) ) );
        return panel;
    }

    /// <summary>The cells of one line of the table; a cell whose text the column width trims shows it whole as its tooltip.</summary>
    private static WrapPanel Columns( string kind, params Control[] cells )
    {
        var line = new WrapPanel
        {
            Classes = { kind }
        };
        for ( var column = 0; column < cells.Length; column ++ )
        {
            var cell = cells[ column ];
            cell.Classes.Add( ColumnClasses[ column ] );
            ToolTip.SetTip( cell, string.Join( DescriptionSeparator, cell.GetSelfAndLogicalDescendants().OfType<TextBlock>().Select( text => text.Text ) ) );
            line.Children.Add( cell );
        }
        return line;
    }
}
