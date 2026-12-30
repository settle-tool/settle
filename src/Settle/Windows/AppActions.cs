namespace Settle.Windows;

/// <summary>Which apps Windows may not recommend actions from, as its actions component keeps for the signed-in account.</summary>
internal interface IAppActions
{
    /// <summary>Whether the account turned an app's actions off.</summary>
    /// <param name="family">The app's package family.</param>
    /// <exception cref="IOException">The component's settings cannot be read, or hold something settle does not understand.</exception>
    bool IsOff(string family);

    /// <summary>Turns an app's actions off or on.</summary>
    /// <exception cref="IOException">The component's settings cannot be changed.</exception>
    void Set(string family, bool off);
}
