namespace SnapPick.Common.Exceptions;

// Thrown for business-rule violations; turned into a 400 response by the error middleware.
public class BusinessException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
