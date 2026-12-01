using System;
using System.Net.Http;

namespace Notion.Client
{
    /// <summary>
    /// An <see cref="IRetryPolicy"/> that also decides about requests that received no response.
    /// </summary>
    /// <remarks>
    /// Such a request failed with an <see cref="HttpRequestException"/> (a network error) or a
    /// <see cref="TimeoutException"/>, and the server may have processed it all the same.
    /// </remarks>
    public interface ITransportRetryPolicy : IRetryPolicy
    {
        /// <summary>
        /// Returns <c>true</c> if the request should be retried after the given error.
        /// </summary>
        /// <param name="error">The network error or timeout.</param>
        /// <param name="request">The request that failed.</param>
        /// <param name="attempt">Zero-based attempt index (0 = first failure).</param>
        bool ShouldRetry(Exception error, HttpRequestMessage request, int attempt);

        /// <summary>
        /// Returns how long to wait before the next attempt.
        /// Called only when <see cref="ShouldRetry"/> returned <c>true</c>.
        /// </summary>
        /// <param name="error">The network error or timeout.</param>
        /// <param name="request">The request that failed.</param>
        /// <param name="attempt">Zero-based attempt index (0 = first failure).</param>
        TimeSpan GetDelay(Exception error, HttpRequestMessage request, int attempt);
    }
}
