namespace BookProof.App.Dialogs;

/// <summary>The styles approved for removal, and whether the user accepted that uncertain resources may still use them.</summary>
internal sealed record UnusedStyleRemoval( ImmutableArray<string> Ids, bool AcceptUncertain );

/// <summary>
/// Lists the unused styles with one check box each. When some resources' references are uncertain the dialog names them
/// and leaves every style unchecked, so the styles are preserved unless the user approves each removal.
/// </summary>
internal sealed class UnusedStylesDialog : StudioDialog
{
    internal UnusedStylesDialog( UnusedStyles unused )
    {
        Title = UiText.RibbonRemoveUnusedStyles;
        Classes.Add( "studio-unused-styles-dialog" );
        var uncertain = !unused.UncertainResources.IsEmpty;
        var choices = unused.Styles.Select( style => Register( "UnusedStyle-" + style.Id,
            new CheckBox
            {
                Content = UiText.Format( UiText.UnusedStyleRow, BookStyles.DisplayName( style ), style.Selector ),
                IsChecked = !uncertain,
                Tag = style.Id
            } ) ).ToArray();
        var remove = PrimaryButton( UiText.RemoveUnusedStylesAction,
            () => new UnusedStyleRemoval(
                [ .. choices.Where( choice => choice.IsChecked == true ).Select( choice => ( string ) choice.Tag! ) ], uncertain ) );
        Register( "UnusedStylesRemove", remove );
        void Update() => remove.IsEnabled = choices.Any( choice => choice.IsChecked == true );
        foreach ( var choice in choices )
        {
            choice.IsCheckedChanged += ( _, _ ) => Update();
        }

        Update();
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        fields.Children.AddRange( choices );
        List<Control> heading = [ DialogTitle( Title ), StudioControls.WrappedText( UiText.UnusedStylesHelp ) ];
        if ( uncertain )
        {
            heading.Add( Register( "UnusedStylesUncertain",
                StudioControls.WrappedText( UiText.Format( UiText.UnusedStylesUncertain, string.Join( ", ", unused.UncertainResources ) ) ) ) );
        }

        Content = ScrollingForm( heading, remove, fields );
    }
}
