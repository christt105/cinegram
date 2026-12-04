using System.Net;

namespace Cinegram.Tmdb;

/// <summary>TMDB could not answer: a network error, a timeout, an error status other than 404 or a
/// body that is not JSON. A missing title is not an error and never throws this.</summary>
public sealed class TmdbUnavailableException(string message, Exception? inner = null, HttpStatusCode? statusCode = null)
    : HttpRequestException(message, inner, statusCode);
