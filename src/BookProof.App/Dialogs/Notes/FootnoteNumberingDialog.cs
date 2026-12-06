namespace Vipl.BookProof.App.Dialogs.Notes;

/// <summary>
/// Previews renumbered note labels in reading order. Each row can be excluded to keep its label; the proposals of the remaining rows are
/// recomputed at once, and the dialog returns the excluded reference keys.
/// </summary>
internal sealed class FootnoteNumberingDialog : StudioDialog
{
    internal FootnoteNumberingDialog( Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview )
    {
        Title = UiText.RibbonRenumberFootnotes;
        Classes.Add( "studio-footnote-numbering-dialog" );
        var excluded = new HashSet<string>( StringComparer.Ordinal );
        var summary = Register( "FootnoteNumberingSummary", StudioControls.WrappedText( string.Empty ) );
        var apply = PrimaryButton( UiText.RenumberFootnotesAction, () => excluded.ToImmutableHashSet( StringComparer.Ordinal ) );
        Register( "FootnoteNumberingApply", apply );
        var current = preview( excluded );
        CheckBox[] rows = [ .. current.Labels.Select( label => Register( "FootnoteLabel-" + label.Key, new CheckBox
        {
            IsChecked = true,
            Tag = label.Key
        } ) ) ];

        foreach ( var row in rows )
        {
            row.IsCheckedChanged += ( _, _ ) =>
            {
                var key = ( string ) row.Tag!;
                if ( row.IsChecked == true )
                {
                    excluded.Remove( key );
                }
                else
                {
                    excluded.Add( key );
                }

                Refresh();
            };
        }

        Refresh();
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        fields.Children.AddRange( rows );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.FootnoteNumberingHelp ), summary ], apply, fields );
        return;

        void Refresh()
        {
            current = preview( excluded );
            foreach ( var ( row, label ) in rows.Zip( current.Labels ) )
            {
                row.Content = UiText.Format( UiText.FootnoteNumberingRow, label.Path, label.Current, label.Proposed, label.Backlinks );
            }

            summary.Text = UiText.Format( UiText.FootnoteNumberingSummary, current.Labels.Length, current.Changed );
            apply.IsEnabled = current.Changed > 0;
        }
    }
}
