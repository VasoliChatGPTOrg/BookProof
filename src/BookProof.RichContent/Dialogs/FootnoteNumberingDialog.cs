namespace Vipl.BookProof.RichContent;

/// <summary>
/// Previews renumbered note labels in reading order. Each row can be excluded to keep its label; the proposals of the remaining rows are
/// recomputed at once, and the dialog returns the excluded reference keys.
/// </summary>
public sealed class FootnoteNumberingDialog : DialogView
{
    public FootnoteNumberingDialog( Func<IReadOnlySet<string>, FootnoteNumberingPreview> preview )
    {
        Title = RichContentText.RibbonRenumberFootnotes;
        SizeToContent = SizeToContent.Height;
        Classes.Add( StudioClasses.FootnoteDialog );
        var excluded = new HashSet<string>( StringComparer.Ordinal );
        var summary = Forms.Register( "FootnoteNumberingSummary", WrappedText( string.Empty ) );
        var apply = Forms.PrimaryButton( RichContentText.RenumberFootnotesAction, () => excluded.ToImmutableHashSet( StringComparer.Ordinal ) );
        Forms.Register( "FootnoteNumberingApply", apply );
        var current = preview( excluded );
        CheckBox[] rows = [ .. current.Labels.Select( label => Forms.Register( "FootnoteLabel-" + label.Key, new CheckBox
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
            Classes = { StudioClasses.DialogForm }
        };
        fields.Children.AddRange( rows );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( RichContentText.FootnoteNumberingHelp ), summary ], apply, fields );
        return;

        void Refresh()
        {
            current = preview( excluded );
            foreach ( var ( row, label ) in rows.Zip( current.Labels ) )
            {
                row.Content = ControlsText.Format( RichContentText.FootnoteNumberingRow, label.Path, label.Current, label.Proposed, label.Backlinks );
            }

            summary.Text = ControlsText.Format( RichContentText.FootnoteNumberingSummary, current.Labels.Length, current.Changed );
            apply.IsEnabled = current.Changed > 0;
        }
    }
}
