namespace Vipl.BookProof.Formatting;

/// <summary>
/// Lists the unused styles with one check box each. When some resources' references are uncertain the dialog names them
/// and leaves every style unchecked, so the styles are preserved unless the user approves each removal.
/// </summary>
public sealed class UnusedStylesDialog : StyleCatalogDialog
{
    /// <summary>The check boxes, once built; the primary button they enable is made first and reads them when pressed.</summary>
    private readonly CheckBox[]? _choices;

    public UnusedStylesDialog( UnusedStyles unused )
    {
        Title = FormattingText.RibbonRemoveUnusedStyles;
        Classes.Add( StudioClasses.UnusedStylesDialog );
        var uncertain = !unused.UncertainResources.IsEmpty;
        var remove = Forms.PrimaryButton( FormattingText.RemoveUnusedStylesAction, () => new UnusedStyleRemoval( CheckedStyles( _choices ?? [] ), uncertain ) );
        Forms.Register( "UnusedStylesRemove", remove );
        _choices = StyleCheckList( unused.Styles, _ => !uncertain, "UnusedStyle-", remove );
        List<Control> heading = [ DialogTitle( Title ), WrappedText( FormattingText.UnusedStylesHelp ) ];
        if ( uncertain )
        {
            heading.Add( Forms.Register( "UnusedStylesUncertain",
                WrappedText( FormattingText.Format( FormattingText.UnusedStylesUncertain, string.Join( ", ", unused.UncertainResources ) ) ) ) );
        }

        Content = Forms.ScrollingForm( heading, remove, StyleCheckFields( _choices ) );
    }
}
