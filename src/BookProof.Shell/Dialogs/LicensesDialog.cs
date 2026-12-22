namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>Shows each bundled licence and notice as read-only text on its own tab.</summary>
public sealed class LicensesDialog : DialogView
{
    public LicensesDialog( IEnumerable<( string Name, string Text )> notices )
    {
        CanResize = true;
        Title = ShellText.BookProofLicensesAndNotices;
        Classes.Add( StudioClasses.LicensesDialog );
        TabControl tabs = new();
        foreach ( var ( name, text ) in notices )
        {
            tabs.Items.Add( new TabItem
            {
                Header = name,
                Content = new TextBox
                {
                    Text = text,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.LicenseText }
                }
            } );
        }
        Content = tabs;
    }
}
