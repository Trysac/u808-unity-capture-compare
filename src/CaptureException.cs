namespace Trysac.UnityCaptureCompare;

/// <summary>Base error of the library, with a stable machine-readable code.</summary>
public class CaptureException : Exception
{
    /// <summary>Initializes an error with the generic code.</summary>
    public CaptureException()
        : this("capture_error", "capture error")
    {
    }

    /// <summary>Initializes an error with a message.</summary>
    /// <param name="message">The message, cut to 200 characters.</param>
    public CaptureException(string message)
        : this("capture_error", message)
    {
    }

    /// <summary>Initializes an error with a message and a cause.</summary>
    /// <param name="message">The message, cut to 200 characters.</param>
    /// <param name="innerException">The cause.</param>
    public CaptureException(string message, Exception innerException)
        : base(Trim(message), innerException)
    {
        Code = "capture_error";
    }

    /// <summary>Initializes an error with a code and a message.</summary>
    /// <param name="code">The stable machine-readable code.</param>
    /// <param name="message">The message, cut to 200 characters.</param>
    public CaptureException(string code, string message)
        : base(Trim(message))
    {
        Code = code;
    }

    /// <summary>Gets the stable machine-readable code (usage, config, invalid_png, limit_exceeded, schema, invalid_image).</summary>
    public string Code { get; }

    private static string Trim(string message) => message.Length <= 200 ? message : message[..200];
}
