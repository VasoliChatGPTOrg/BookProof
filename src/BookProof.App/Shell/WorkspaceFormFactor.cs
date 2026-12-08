namespace Vipl.BookProof.App.Shell;

/// <summary>The kind of screen the shared workspace is laid out for. The desktop application is always <see cref="Desktop"/>.</summary>
internal enum WorkspaceFormFactor
{
    Desktop, Tablet, Phone
}

/// <summary>
/// Issue #573: chooses the touch layout of a single view and applies it as replacement layout metrics, so that tablets and
/// phones use the same StudioWindow, ribbon and dialogs with touch-sized targets instead of a separate interface.
/// </summary>
internal static class WorkspaceFormFactors
{
    /// <summary>The smallest view width of a tablet layout, Android's phone and tablet breakpoint (sw600dp).</summary>
    private const double TabletMinimumWidth = 600;

    /// <summary>
    /// A view narrower than a tablet is a phone, and so is a touch screen whose shorter side is that narrow, such as a
    /// phone held in landscape; any other touch screen is a tablet. A view without touch input keeps the desktop layout.
    /// </summary>
    internal static WorkspaceFormFactor Classify( Size view, bool touch )
    {
        if ( view.Width < TabletMinimumWidth || touch && Math.Min( view.Width, view.Height ) < TabletMinimumWidth )
            return WorkspaceFormFactor.Phone;
        return touch ? WorkspaceFormFactor.Tablet : WorkspaceFormFactor.Desktop;
    }

    /// <summary>
    /// Replaces the layout metrics in a host's resources with those of a form factor; the phone adds its own to the touch
    /// metrics. Each host receives copies, because a resource dictionary belongs to one owner.
    /// </summary>
    internal static void Apply( IResourceDictionary resources, WorkspaceFormFactor formFactor )
    {
        foreach ( var applied in resources.MergedDictionaries.OfType<FormFactorMetrics>().ToArray() )
        {
            resources.MergedDictionaries.Remove( applied );
        }

        if ( formFactor == WorkspaceFormFactor.Desktop )
            return;
        resources.MergedDictionaries.Add( Copy( "TouchMetrics" ) );
        if ( formFactor == WorkspaceFormFactor.Phone )
        {
            resources.MergedDictionaries.Add( Copy( "PhoneMetrics" ) );
        }

        return;

        static FormFactorMetrics Copy( string name )
        {
            var copy = new FormFactorMetrics();
            foreach ( var ( key, value ) in StudioLayout.Metric<ResourceDictionary>( name ) )
            {
                copy[ key ] = value;
            }
            return copy;
        }
    }

    /// <summary>Marks the dictionaries that <see cref="Apply"/> merged, so that a later form factor replaces only them.</summary>
    private sealed class FormFactorMetrics : ResourceDictionary;
}
