using System.Globalization;

namespace Vipl.BookProof.Modules.Localization;

/// <summary>
/// The alphabetical order of captions in a list (#521): that of the interface language, so č follows c in Serbian and å
/// follows z in Swedish. Names that belong to a file or a standard, such as paths and CSS classes, keep their ordinal order.
/// </summary>
public static class InterfaceOrder
{
    public static StringComparer Captions => StringComparer.Create( CultureInfo.CurrentUICulture, ignoreCase: false );
}
