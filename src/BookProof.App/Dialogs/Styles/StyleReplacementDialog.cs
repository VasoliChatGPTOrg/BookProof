using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>The styles and scope of a confirmed replacement; a null path means the entire book.</summary>
internal sealed record StyleReplacementChoice( string SourceId, string TargetId, string? Path );

/// <summary>
/// Chooses the style to replace, its replacement and the scope, and previews every matched element, the elements the
/// target's tag excludes and the drafts that block the replacement. Replace is offered only for a clean, nonempty preview.
/// </summary>
internal sealed class StyleReplacementDialog : StyleCatalogDialog
{
    private StyleReplacementChoice? _choice;

    internal StyleReplacementDialog( StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview )
    {
        var styles = catalog.Styles;
        Title = FormattingText.RibbonReplaceStyle;
        Classes.Add( StudioClasses.StyleReplacementDialog );
        var options = StyleOptions( catalog );
        var source = ChoiceField( "StyleReplacementSource", options, styles.FirstOrDefault( style => style.Id == catalog.SelectedStyleId ) ?? styles[ 0 ], FormattingText.StyleReplacementSource );
        var target = ChoiceField( "StyleReplacementTarget", options, styles.FirstOrDefault( style => style.Id != ( ( DialogOption<NamedStyle> ) source.SelectedItem! ).Value.Id ) ?? styles[ 0 ], FormattingText.StyleReplacementTarget );
        DialogOption<string?>[] scopes = [ new( null, FormattingText.OptimizationEntireEpub ),
            .. activePath is null ? [] : new[]
{
    new DialogOption<string?>( activePath, UiText.Format( FormattingText.StyleReplacementDocument, activePath ) )
} ];
        var scope = ChoiceField( "StyleReplacementScope", scopes, null, FormattingText.OptimizationScope );
        var matches = Register( "StyleReplacementMatches", new ListBox(), FormattingText.StyleReplacementMatches );
        var status = Register( "StyleReplacementStatus", WrappedText( "" ) );
        var replace = PrimaryButton( FormattingText.StyleReplacementAction, () => _choice );
        Register( "StyleReplacementReplace", replace );

        foreach ( var field in new[] { source, target, scope } )
        {
            field.SelectionChanged += ( _, _ ) => Refresh();
        }

        Refresh();
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleReplacementHelp ) ],
            replace,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( FormattingText.StyleReplacementSource ), source, Text( FormattingText.StyleReplacementTarget ), target,
                    Text( FormattingText.OptimizationScope ), scope, matches, status
                }
            } );
        return;

        void Refresh()
        {
            _choice = null;
            var from = ( ( DialogOption<NamedStyle> ) source.SelectedItem! ).Value;
            var to = ( ( DialogOption<NamedStyle> ) target.SelectedItem! ).Value;
            var path = ( ( DialogOption<string?> ) scope.SelectedItem! ).Value;
            try
            {
                var result = preview( from.Id, to.Id, path );
                matches.ItemsSource = result.Matches.Select( match => UiText.Format( match.Replaced ? FormattingText.StyleReplacementRow : FormattingText.StyleReplacementSkippedRow,
                    match.Path, match.BlockIndex + 1, match.Tag, match.Excerpt ) ).ToArray();
                status.Text = PreviewStatus( result.DraftConflicts, UiText.Format( FormattingText.StyleReplacementSummary, result.Replaced, result.Matches.Length - result.Replaced ) );
                if ( result.DraftConflicts.IsEmpty && result.Replaced > 0 )
                {
                    _choice = new( from.Id, to.Id, path );
                }
            }
            catch ( BookOperationRefusedException refused )
            {
                matches.ItemsSource = Array.Empty<string>();
                status.Text = refused.Message;
            }

            replace.IsEnabled = _choice is not null;
        }
    }
}
