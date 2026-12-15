using System;

namespace Jellyfin.Plugin.InternetRadio.Catalogue;

/// <summary>
/// Thrown when no Radio Browser server answered.
/// </summary>
public class CatalogueUnavailableException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogueUnavailableException"/> class.
    /// </summary>
    public CatalogueUnavailableException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogueUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public CatalogueUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogueUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public CatalogueUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
