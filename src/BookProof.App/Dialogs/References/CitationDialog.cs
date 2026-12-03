namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>The shared parts of the citation dialogs: the locator term and value fields.</summary>
internal abstract class CitationDialog : StudioDialog
{
    private readonly DialogOption<string?>[] _locators = [ .. CitationRecordText.Locators().Select( locator => new DialogOption<string?>( locator.Type, locator.Label ) ) ];

    /// <summary>The locator term choice and its value field, named after the dialog that owns them.</summary>
    protected ( ComboBox Type, TextBox Value ) LocatorFields( string owner ) =>
        ( ChoiceField( owner + "LocatorType", _locators, null, UiText.CitationLocatorType ), TextField( owner + "LocatorValue", "", UiText.CitationLocatorValue ) );

    protected static string? LocatorOf( ComboBox type ) => ( type.SelectedItem as DialogOption<string?> )?.Value;

    protected void ShowLocator( ComboBox type, string? locator ) => type.SelectedItem = _locators.First( option => option.Value == locator );
}
