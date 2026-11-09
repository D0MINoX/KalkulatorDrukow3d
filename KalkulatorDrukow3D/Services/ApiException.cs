using System.Net;

namespace KalkulatorDrukow3D.Services;

public sealed class ApiException(string message, HttpStatusCode? statusCode = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}
