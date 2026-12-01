using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;

namespace Notion.Client
{
    /// <summary>
    /// The built-in retry policy with exponential backoff and jitter.
    /// <list type="bullet">
    ///   <item><description>HTTP 429 (rate limited) — retried for all HTTP methods; honours the <c>Retry-After</c> header when present.</description></item>
    ///   <item><description>HTTP 500 (internal server error) — retried only for idempotent methods (GET, DELETE).</description></item>
    ///   <item><description>HTTP 503 (service unavailable) — retried only for idempotent methods (GET, DELETE).</description></item>
    ///   <item><description>Network errors and timeouts — retried only for idempotent methods (GET, DELETE).</description></item>
    /// </list>
    /// Subclass and override <see cref="ShouldRetry"/> or <see cref="GetDelay"/> to customise individual aspects
    /// while reusing the rest of the default behaviour.
    /// </summary>
    public class DefaultRetryPolicy : ITransportRetryPolicy
    {
        private static readonly ISet<HttpMethod> IdempotentMethods = new HashSet<HttpMethod>
        {
            HttpMethod.Get,
            HttpMethod.Delete
        };

        // Random is not thread-safe, but ThreadLocal avoids locking overhead.
        private static readonly ThreadLocal<Random> Rng =
            new ThreadLocal<Random>(() => new Random());

        /// <summary>Maximum number of retry attempts. Defaults to 3.</summary>
        public int MaxRetries { get; }

        /// <summary>Delay before the first retry. Doubles on each subsequent attempt. Defaults to 1 second.</summary>
        public TimeSpan InitialDelay { get; }

        /// <summary>Upper bound on the computed delay (before jitter). Defaults to 60 seconds.</summary>
        public TimeSpan MaxDelay { get; }

        /// <param name="maxRetries">Maximum number of retry attempts (default 3).</param>
        /// <param name="initialDelay">Delay before first retry; doubles each attempt (default 1 s).</param>
        /// <param name="maxDelay">Upper bound on delay before jitter is applied (default 60 s).</param>
        public DefaultRetryPolicy(
            int maxRetries = 3,
            TimeSpan? initialDelay = null,
            TimeSpan? maxDelay = null)
        {
            MaxRetries = maxRetries;
            InitialDelay = initialDelay ?? TimeSpan.FromSeconds(1);
            MaxDelay = maxDelay ?? TimeSpan.FromSeconds(60);
        }

        /// <inheritdoc/>
        public virtual bool ShouldRetry(HttpResponseMessage response, HttpMethod method, int attempt)
        {
            if (attempt >= MaxRetries)
            {
                return false;
            }

            return (int)response.StatusCode switch
            {
                429 => true,
                500 or 503 => IdempotentMethods.Contains(method),
                _ => false
            };
        }

        /// <inheritdoc/>
        public virtual TimeSpan GetDelay(HttpResponseMessage response, int attempt)
        {
            // Honour the Retry-After header for rate-limited responses.
            if (response.StatusCode == (HttpStatusCode)429
                && response.Headers.RetryAfter?.Delta is { } serverDelay)
            {
                return serverDelay;
            }

            return GetBackoff(attempt);
        }

        /// <inheritdoc/>
        public virtual bool ShouldRetry(Exception error, HttpRequestMessage request, int attempt)
        {
            return attempt < MaxRetries && IdempotentMethods.Contains(request.Method);
        }

        /// <inheritdoc/>
        public virtual TimeSpan GetDelay(Exception error, HttpRequestMessage request, int attempt)
        {
            return GetBackoff(attempt);
        }

        /// <summary>Returns the delay after the given attempt, which doubles each time up to <see cref="MaxDelay"/>.</summary>
        /// <param name="attempt">Zero-based attempt index (0 = first failure).</param>
        protected TimeSpan GetBackoff(int attempt)
        {
            // Exponential backoff: initialDelay * 2^attempt, capped at MaxDelay, plus random jitter.
            var exponential = TimeSpan.FromMilliseconds(
                InitialDelay.TotalMilliseconds * Math.Pow(2, attempt));

            var capped = exponential > MaxDelay ? MaxDelay : exponential;

            var jitter = TimeSpan.FromMilliseconds(Rng.Value.Next(0, 1000));

            return capped + jitter;
        }
    }
}
