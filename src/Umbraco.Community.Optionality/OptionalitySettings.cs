namespace Umbraco.Community.Optionality;

/// <summary>The <c>Optionality</c> section of the app settings.</summary>
public class OptionalitySettings
{
    /// <summary>The app settings section these are read from.</summary>
    public const string SectionName = "Optionality";

    /// <summary>
    /// Whether every Optionality property returns <c>Optional&lt;T&gt;</c>, rather than only those
    /// where <c>null</c> can't tell "not set" apart from "set to nothing". Read at startup: after
    /// changing it, restart the site and regenerate models. In the Content Delivery API, it makes every
    /// value that's set a <c>{ "hasValue": true, "value": … }</c> object.
    /// </summary>
    public bool AlwaysReturnOptional { get; set; }
}
