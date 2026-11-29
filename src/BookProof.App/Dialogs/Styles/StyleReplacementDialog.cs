namespace BookProof.App.Dialogs;

/// <summary>The styles and scope of a confirmed replacement; a null path means the entire book.</summary>
internal sealed record StyleReplacementChoice( string SourceId, string TargetId, string? Path );

/// <summary>
/// Chooses the style to replace, its replacement and the scope, and previews every matched element, the elements the
/// target's tag excludes and the drafts that block the replacement. Replace is offered only for a clean, nonempty preview.
/// </summary>
internal sealed class StyleReplacementDialog : StudioDialog
{
    internal StyleReplacementDialog( IReadOnlyList<NamedStyle> styles, string? selectedStyleId, string? activePath,
        Func<string, string, string?, StyleReplacementPreview> preview )
    {
        Title = UiText.RibbonReplaceStyle;
        Classes.Add( "studio-style-replacement-dialog" );
        DialogOption<NamedStyle>[] options = [ .. styles.Select( style => new DialogOption<NamedStyle>( style, BookStyles.DisplayName( style ) ) ) ];
        var source = ChoiceField( "StyleReplacementSource", options, styles.FirstOrDefault( style => style.Id == selectedStyleId ) ?? styles[ 0 ], UiText.StyleReplacementSource );
        var target = ChoiceField( "StyleReplacementTarget", options, styles.FirstOrDefault( style => style.Id != ( ( DialogOption<NamedStyle> ) source.SelectedItem! ).Value.Id ) ?? styles[ 0 ], UiText.StyleReplacementTarget );
        DialogOption<string?>[] scopes = [ new( null, UiText.OptimizationEntireEpub ),
            .. ( activePath is null ? [] : new[]
{
    new DialogOption<string?>( activePath, UiText.Format( UiText.StyleReplacementDocument, activePath ) )
} ) ];
        var scope = ChoiceField( "StyleReplacementScope", scopes, null, UiText.OptimizationScope );
        var matches = Register( "StyleReplacementMatches", new ListBox
        {
            Classes = { "studio-style-replacement-matches" }
        }, UiText.StyleReplacementMatches );
        var status = Register( "StyleReplacementStatus", StudioControls.WrappedText( "" ) );
        StyleReplacementChoice? choice = null;
        var replace = PrimaryButton( UiText.StyleReplacementAction, () => choice );
        Register( "StyleReplacementReplace", replace );
        void Refresh()
        {
            choice = null;
            var from = ( ( DialogOption<NamedStyle> ) source.SelectedItem! ).Value;
            var to = ( ( DialogOption<NamedStyle> ) target.SelectedItem! ).Value;
            var path = ( ( DialogOption<string?> ) scope.SelectedItem! ).Value;
            try
            {
                var result = preview( from.Id, to.Id, path );
                matches.ItemsSource = result.Matches.Select( match => UiText.Format( match.Replaced ? UiText.StyleReplacementRow : UiText.StyleReplacementSkippedRow,
                    match.Path, match.BlockIndex + 1, match.Tag, match.Excerpt ) ).ToArray();
                status.Text = !result.DraftConflicts.IsEmpty
                    ? Core.Localization.ErrorText.Format( Core.Localization.ErrorText.StyleReplacementBlockedByDrafts, string.Join( ", ", result.DraftConflicts ) )
                    : UiText.Format( UiText.StyleReplacementSummary, result.Replaced, result.Matches.Length - result.Replaced );
                if ( result.DraftConflicts.IsEmpty && result.Replaced > 0 )
                {
                    choice = new( from.Id, to.Id, path );
                }
            }
            catch ( BookOperationRefusedException refused )
            {
                matches.ItemsSource = Array.Empty<string>();
                status.Text = refused.Message;
            }

            replace.IsEnabled = choice is not null;
        }

        foreach ( var field in new[] { source, target, scope } )
        {
            field.SelectionChanged += ( _, _ ) => Refresh();
        }

        Refresh();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.StyleReplacementHelp ) ],
            replace,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    StudioControls.Text( UiText.StyleReplacementSource ), source, StudioControls.Text( UiText.StyleReplacementTarget ), target,
                    StudioControls.Text( UiText.OptimizationScope ), scope, matches, status
                }
            } );
    }
}
