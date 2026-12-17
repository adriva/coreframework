using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;

namespace Adriva.Extensions.Reporting.Abstractions
{
    /// <summary>
    /// Caches values produced by the reporting services.
    /// </summary>
    internal interface IReportingCache : IDisposable
    {
        /// <summary>
        /// Returns the cached value for the given key, or creates, caches and returns it using the factory.
        /// </summary>
        /// <param name="key">The identifier of the cache item.</param>
        /// <param name="timeToLive">How long the item stays in the cache; null keeps it until the cache is cleared or the item is evicted.</param>
        /// <param name="factory">Creates the value when it isn't in the cache.</param>
        Task<T> GetOrCreateAsync<T>(string key, TimeSpan? timeToLive, Func<Task<T>> factory);

        /// <summary>
        /// Removes all items from the cache.
        /// </summary>
        void Clear();
    }

    /// <summary>
    /// An in-memory cache owned by the reporting services (not shared with the application's IMemoryCache).
    /// </summary>
    internal sealed class MemoryReportingCache : IReportingCache
    {
        private readonly MemoryCache MemoryCache = new(new MemoryCacheOptions());

        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan? timeToLive, Func<Task<T>> factory)
        {
            return this.MemoryCache.GetOrCreateAsync(key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = timeToLive;
                return factory();
            });
        }

        public void Clear() => this.MemoryCache.Clear();

        public void Dispose() => this.MemoryCache.Dispose();
    }

    /// <summary>
    /// A cache that stores nothing: every call runs the factory.
    /// </summary>
    internal sealed class NullCache : IReportingCache
    {
        public static readonly NullCache Instance = new();

        private NullCache() { }

        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan? timeToLive, Func<Task<T>> factory) => factory();

        public void Clear() { }

        public void Dispose() { }
    }
}
