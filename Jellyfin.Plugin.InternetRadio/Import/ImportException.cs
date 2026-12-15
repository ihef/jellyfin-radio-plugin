using System;

namespace Jellyfin.Plugin.InternetRadio.Import;

/// <summary>
/// Thrown when a file can't be read as a station file, M3U or PLS file at all. The message
/// is shown to the administrator.
/// </summary>
public sealed class ImportException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportException"/> class.
    /// </summary>
    public ImportException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportException"/> class.
    /// </summary>
    /// <param name="message">What is wrong, for the administrator.</param>
    public ImportException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportException"/> class.
    /// </summary>
    /// <param name="message">What is wrong, for the administrator.</param>
    /// <param name="innerException">The cause.</param>
    public ImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
