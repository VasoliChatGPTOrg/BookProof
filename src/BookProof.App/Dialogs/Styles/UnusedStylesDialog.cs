using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>The styles approved for removal, and whether the user accepted that uncertain resources may still use them.</summary>
internal sealed record UnusedStyleRemoval( ImmutableArray<string> Ids, bool AcceptUncertain );

/// <summary>
/// Lists the unused styles with one check box each. When some resources' references are uncertain the dialog names them
/// and leaves every style unchecked, so the styles are preserved unless the user approves each removal.
/// </summary>
internal sealed class UnusedStylesDialog : StyleCatalogDialog
{
    /// <summary>The check boxes, once built; the primary button they enable is made first and reads them when pressed.</summary>
    private readonly CheckBox[]? _choices;

    internal UnusedStylesDialog( UnusedStyles unused )
    {
        Title = FormattingText.RibbonRemoveUnusedStyles;
        Classes.Add( StudioClasses.UnusedStylesDialog );
        var uncertain = !unused.UncertainResources.IsEmpty;
        var remove = PrimaryButton( FormattingText.RemoveUnusedStylesAction, () => new UnusedStyleRemoval( CheckedStyles( _choices ?? [] ), uncertain ) );
        Register( "UnusedStylesRemove", remove );
        _choices = StyleCheckList( unused.Styles, _ => !uncertain, "UnusedStyle-", remove );
        List<Control> heading = [ DialogTitle( Title ), WrappedText( FormattingText.UnusedStylesHelp ) ];
        if ( uncertain )
        {
            heading.Add( Register( "UnusedStylesUncertain",
                WrappedText( UiText.Format( FormattingText.UnusedStylesUncertain, string.Join( ", ", unused.UncertainResources ) ) ) ) );
        }

        Content = ScrollingForm( heading, remove, StyleCheckFields( _choices ) );
    }
}
